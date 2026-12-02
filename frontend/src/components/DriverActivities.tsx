import { useEffect, useState } from "react";
import { activityKinds, dutyDate, dutyRequest } from "../driverDuty";
import type { Activity, DutyAudit } from "../driverDuty";
import DriverActivityImport from "./DriverActivityImport";
import "./DriverDuty.css";

type Upload = { id: number; status: string; message: string; uploadedAt: string; holderName: string; cardIdentity: string; dataStart: string | null; cutoff: string | null; downloadedAt: string | null; parserVersion: string; sha256: string };
type Data = { binding: { holderName: string; cardIdentity: string } | null; uploads: Upload[]; last: Upload | null; canUpload: boolean; stale: boolean };
export function DutyAuditList({ audit }: { audit: DutyAudit[] }) {
  const actions: Record<string, string> = { DDDImport: "Kart dosyası işlendi", DDDRejected: "Dosya işlenemedi", LinkCard: "İlk kart bağlantısı", Import: "Eski JSON aktarımı", Create: "Eski elle giriş", Correct: "Eski düzeltme", Invalidate: "Eski geçersiz kılma", DeclareCoverage: "Eski tamlık beyanı", SavePlan: "Eski plan", VerifyCrew: "Eski ekip doğrulaması" };
  return <ol>{audit.map(a => <li key={a.id}><strong>{actions[a.action] ?? "Geçmiş işlem"}</strong> · Kullanıcı #{a.userId} · {dutyDate(a.at)}<p>{a.reason}</p><details><summary>Kaynak değerler</summary><pre>{a.beforeJson}</pre><pre>{a.afterJson}</pre></details></li>)}</ol>;
}
export default function DriverActivities({ staffId, staffName = "Seçili şoför" }: { staffId: number; staffName?: string }) {
  const [loaded, setLoaded] = useState<{ key: string; data: Data } | null>(null);
  const [revision, setRevision] = useState(0); const [error, setError] = useState("");
  const [history, setHistory] = useState<{ activities: Activity[]; audit: DutyAudit[] } | null>(null);
  const [details, setDetails] = useState(false);
  const key = `${staffId}:${revision}`; const data = loaded?.key === key ? loaded.data : null;
  const canUpload = loaded?.key.startsWith(`${staffId}:`) && loaded.data.canUpload;
  useEffect(() => {
    const abort = new AbortController();
    void dutyRequest(`/api/company/staff/${staffId}/tachograph`, { signal: abort.signal }).then(body => {
      if (!Array.isArray(body?.uploads)) throw new Error("Dosya bilgileri alınamadı.");
      if (!abort.signal.aborted) { setLoaded({ key, data: body }); setError(""); }
    }).catch(cause => { if (!abort.signal.aborted) setError(cause.message); });
    return () => abort.abort();
  }, [staffId, key]);
  useEffect(() => {
    if (!details) return;
    const abort = new AbortController();
    void dutyRequest(`/api/company/staff/${staffId}/activities`, { signal: abort.signal }).then(body => {
      if (!abort.signal.aborted) setHistory(body);
    }).catch(cause => { if (!abort.signal.aborted) setError(cause.message); });
    return () => abort.abort();
  }, [details, staffId, revision]);
  const refresh = () => { setHistory(null); setRevision(r => r + 1); };
  return <section className="staff-profile-section driver-duty" aria-label="Şoför faaliyet geçmişi">
    <h3>Sürüş ve dinlenme takibi</h3>
    {error && <p role="alert">{error} <button type="button" onClick={refresh}>Yeniden yükle</button></p>}
    {canUpload && <DriverActivityImport key={staffId} staffId={staffId} staffName={staffName} onImported={refresh} />}
    {!data ? !error && <p role="status">Dosya bilgileri yükleniyor…</p> : <>
      <p>{data.binding ? `Kart bağlantısı: ${staffName} · ${data.binding.cardIdentity}` : "Henüz kart bağlantısı yok. İlk dosyada kart sahibini kontrol ederek bağlantıyı onaylayın."}</p>
      {data.last ? <><p>Dosyanın kapsadığı dönem: {dutyDate(data.last.dataStart)} → {dutyDate(data.last.cutoff)}</p>
        <p>Son faaliyet zamanı: {dutyDate(data.last.cutoff)} (Türkiye)</p><p>Dosya işlendi. Dijital imza doğrulanmadı.</p>
        {data.stale && <p className="duty-notice">Son kayıtlar değerlendirme için yeterince güncel değil. Daha güncel dosya yükleyin.</p>}</>
        : <p>İşlenmiş kart dosyası yok. Şoför kartı .DDD dosyasını yükleyin.</p>}
      <details open={details} onToggle={event => { if (event.target === event.currentTarget) setDetails(event.currentTarget.open); }}><summary>Ayrıntıları gör</summary>
        <p>Birinci nesil şoför kartı dosyaları desteklenir. Mola ve dinlenme dosyada ortak kaydedilir. Kart takılı olmayan ve dosya sonrasındaki süreler dinlenme sayılmaz. Zamanlar Türkiye saatidir.</p>
        {data.uploads.map(upload => <article key={upload.id}><p>{upload.message} · {dutyDate(upload.uploadedAt)}</p><p>Kart sahibi: {upload.holderName} · Kart: {upload.cardIdentity}</p>
          <p>Karttaki son indirme zamanı: {dutyDate(upload.downloadedAt)} (bu aktarımın zamanı olmayabilir)</p><p>Okuyucu: {upload.parserVersion}<br />Dosya özeti: {upload.sha256}</p></article>)}
        <h4>Faaliyetler ve eski geçmiş</h4><p>Elle veya JSON ile oluşturulmuş eski kayıtlar korunur ve dosyaya dayalı değerlendirmede kullanılmaz.</p>
        {!history ? <p>Geçmiş yükleniyor…</p> : <><ol className="duty-timeline">{history.activities.map(activity => <li key={activity.id}><strong>{activityKinds[activity.kind] ?? activity.kind}</strong> · {activity.source === "DDD" ? "Kart dosyası · imza doğrulanmadı" : "Eski kayıt · değerlendirmeye alınmaz"}<p>{dutyDate(activity.start)} → {dutyDate(activity.end)}</p>{activity.invalidated && <p>Geçersiz kılınmış eski kayıt</p>}</li>)}</ol><DutyAuditList audit={history.audit} /></>}
      </details>
    </>}
  </section>;
}
