import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { dutyDate, dutyRequest } from "../driverDuty";
import "./DriverDuty.css";

export type PrecheckResult = {
  status: "Blocked" | "Missing" | "Clear";
  title: string;
  evaluatedAt: string;
  findings: { message: string; fullName: string | null; start: string; end: string; category?: string }[];
  nextAction: { message: string; staffId: number | null } | null;
  checked: string[];
  notice: string;
};

export function DriverDutySummary({ result }: { result: PrecheckResult }) {
  const finding = (item: PrecheckResult["findings"][number], index: number) => <li key={index}>
    <small>{({ File: "Dosya", Data: "Veri eksikliği", Assignment: "Atama", DrivingRest: "Sürüş / dinlenme", Scope: "Kontrol kapsamı" } as Record<string, string>)[item.category ?? "Data"]}</small>
    {item.fullName && <strong>{item.fullName}: </strong>}{item.message}
    <small>{dutyDate(item.start)} → {dutyDate(item.end)} (Türkiye)</small>
  </li>;
  return <div className="duty-precheck-result" role="status">
    <strong className={`duty-status duty-status-${result.status === "Blocked" ? "NotSuitable" : result.status === "Missing" ? "Unable" : "Suitable"}`}>{result.title}</strong>
    {result.findings.length > 0 && <ul className="duty-precheck-findings">{result.findings.slice(0, 2).map(finding)}</ul>}
    {result.nextAction && <p>Sonraki işlem: {result.nextAction.staffId
      ? <Link to={`/company/staff?detail=${result.nextAction.staffId}`} target="_blank" rel="noopener noreferrer">{result.nextAction.message}</Link>
      : result.nextAction.message}</p>}
    <details><summary>Kontrol kapsamı{result.findings.length > 2 ? " ve diğer bulgular" : ""}</summary>
      {result.findings.length > 2 && <ul className="duty-precheck-findings">{result.findings.slice(2).map(finding)}</ul>}
      <ul>{result.checked.map(item => <li key={item}>{item}</li>)}</ul>
      <p>{result.notice}</p>
      <p>Kontrol zamanı: {dutyDate(result.evaluatedAt)} (Türkiye)</p>
    </details>
    <p className="duty-notice">Yalnızca kayıtlı bilgiler ve kontrol kapsamı için geçerlidir. Kesin sürüş/dinlenme uygunluğu veya ekip doğrulaması değildir.</p>
  </div>;
}

export default function DriverDutyPrecheck({ tripId, drivers, departureTime = "", arrivalTime = "" }: {
  tripId?: number; drivers: number[]; departureTime?: string; arrivalTime?: string;
}) {
  const [revision, setRevision] = useState(0);
  const [loaded, setLoaded] = useState<{ key: string; result?: PrecheckResult; error?: string } | null>(null);
  const validTimes = Number.isFinite(Date.parse(departureTime)) && Date.parse(arrivalTime) > Date.parse(departureTime);
  const payload = JSON.stringify({ tripId, drivers, departureTime, arrivalTime });
  const key = `${payload}:${revision}`;
  const current = loaded?.key === key ? loaded : null;
  useEffect(() => {
    if (!validTimes) return;
    const abort = new AbortController();
    const timer = window.setTimeout(() => {
      void dutyRequest("/api/trips/driver-duty/precheck", { method: "POST", body: payload, signal: abort.signal })
        .then(result => {
          if (!result?.findings || !result?.title) throw new Error("Ön kontrol alınamadı. Yeniden deneyin.");
          if (!abort.signal.aborted) setLoaded({ key, result });
        }).catch(() => {
          if (!abort.signal.aborted) setLoaded({ key, error: "Ön kontrol alınamadı. Oturumunuzu ve bağlantınızı kontrol edip yeniden deneyin." });
        });
    }, 300);
    return () => { window.clearTimeout(timer); abort.abort(); };
  }, [payload, key, validTimes]);
  useEffect(() => {
    const refresh = () => setRevision(value => value + 1);
    window.addEventListener("focus", refresh);
    window.addEventListener("travela-tachograph-updated", refresh);
    return () => { window.removeEventListener("focus", refresh); window.removeEventListener("travela-tachograph-updated", refresh); };
  }, []);
  return <section className="driver-duty duty-precheck" aria-label="Sürüş ve dinlenme ön kontrolü">
    <h4>Sürüş ve dinlenme ön kontrolü</h4>
    {!validTimes ? <p>Kalkış ve varış saatlerini girin; kontrol için seferi kaydetmeniz gerekmez.</p>
      : current?.result ? <DriverDutySummary result={current.result} />
        : current?.error ? <p role="alert">{current.error}</p> : <p role="status">Kayıtlı bilgiler sunucuda kontrol ediliyor…</p>}
    <button type="button" disabled={!validTimes || !current} onClick={() => setRevision(value => value + 1)}>Yeniden kontrol et</button>
  </section>;
}
