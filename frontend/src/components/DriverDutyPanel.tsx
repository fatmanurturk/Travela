import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { dutyDate, dutyMinutes, dutyRequest, dutyStatuses } from "../driverDuty";
import type { DutyIssue, DutyResult } from "../driverDuty";
import type { DutyAudit } from "../driverDuty";
import { DutyAuditList } from "./DriverActivities";
import { DriverDutySummary } from "./DriverDutyPrecheck";
import type { PrecheckResult } from "./DriverDutyPrecheck";
import "./DriverDuty.css";

export function DutyStatus({ status }: { status: string }) { return <span>{dutyStatuses[status] ?? "Değerlendirme sınırlı"}</span>; }
function Issues({ issues }: { issues: DutyIssue[] }) {
  return <ul>{issues.map((issue, index) => <li key={index}><strong>{issue.message}</strong><p>{dutyDate(issue.start)} → {dutyDate(issue.end)}</p>{issue.calculatedMinutes != null && <p>Hesaplanan: {dutyMinutes(issue.calculatedMinutes)} · Sınır: {dutyMinutes(issue.limitMinutes ?? 0)}</p>}<p>{issue.suggestion}</p></li>)}</ul>;
}
export default function DriverDutyPanel({ tripId, revision: parentRevision, departureTime, arrivalTime }: { tripId: number; revision: number; departureTime?: string; arrivalTime?: string }) {
  const [revision, setRevision] = useState(0);
  const [loaded, setLoaded] = useState<{ key: string; result: DutyResult; precheck: PrecheckResult } | null>(null);
  const [error, setError] = useState("");
  const [history, setHistory] = useState<{ evaluations: { id: number; at: string; ruleVersion: string; resultJson: string }[]; audit: DutyAudit[] } | null>(null);
  const key = `${tripId}:${parentRevision}:${departureTime}:${arrivalTime}:${revision}`;
  const data = loaded?.key === key ? loaded : null;
  useEffect(() => {
    const abort = new AbortController();
    void dutyRequest(`/api/trips/${tripId}/driver-duty`, { signal: abort.signal }).then(body => {
      if (!body?.result?.drivers || !body?.precheck?.findings) throw new Error("Ön kontrol alınamadı.");
      if (!abort.signal.aborted) { setLoaded({ ...body, key }); setError(""); }
    }).catch(cause => { if (!abort.signal.aborted) setError(cause.message); });
    return () => abort.abort();
  }, [tripId, key]);
  useEffect(() => {
    const refresh = () => setRevision(v => v + 1);
    window.addEventListener("focus", refresh); window.addEventListener("travela-tachograph-updated", refresh);
    return () => { window.removeEventListener("focus", refresh); window.removeEventListener("travela-tachograph-updated", refresh); };
  }, []);
  return <section className="driver-duty" aria-label="Sefer sürüş uygunluğu"><h4>Sürüş ve dinlenme ön kontrolü</h4>
    {error && <p role="alert">{error}</p>}
    <button type="button" onClick={() => setRevision(v => v + 1)}>Yeniden kontrol et</button>
    {!data ? !error && <p role="status">Kayıtlı bilgiler kontrol ediliyor…</p> : <>
      <DriverDutySummary result={data.precheck} />
      <details><summary>Ayrıntıları gör</summary><p>{data.result.notice}</p>
        {data.result.drivers.map(driver => <article key={driver.staffId}><h4><Link to={`/company/staff?detail=${driver.staffId}`}>{driver.fullName}</Link></h4>
          <p>Son kayıt: {dutyDate(driver.lastActivityEnd)}</p><Issues issues={driver.issues} />
          <details><summary>Geçmiş sürüş/dinlenme bulguları</summary><p>Geçmiş bulgular silinmez; mevcut atamaya etkileri ilgili zaman pencereleri ve sonraki kayıtlı dinlenmeler üzerinden incelenir.</p><Issues issues={driver.historicalIssues ?? []} /></details>
        </article>)}
        <p>Kural sürümü: {data.result.rules.version}</p><a href={data.result.rules.source} target="_blank" rel="noreferrer">Resmî kural kaynağı</a>
        <details><summary>Önceki değerlendirmeler ve denetim geçmişi</summary>
          <button type="button" onClick={() => { void dutyRequest(`/api/trips/${tripId}/driver-duty/history`).then(setHistory).catch(cause => setError(cause.message)); }}>Geçmişi yükle</button>
          {history && <><ol>{history.evaluations.map(evaluation => <li key={evaluation.id}>{dutyDate(evaluation.at)} · {evaluation.ruleVersion}<details><summary>Kaydedildiği tarihteki hesap gerekçeleri</summary><p>Geçmiş sonuçtur; yeni dosyaya dayalı ön kontrolün yerine geçmez.</p><pre>{evaluation.resultJson}</pre></details></li>)}</ol><DutyAuditList audit={history.audit} /></>}
        </details>
      </details>
    </>}
  </section>;
}
