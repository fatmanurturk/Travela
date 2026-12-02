import { useRef, useState } from "react";
import { dutyRequest } from "../driverDuty";

type UploadResult = { status: string; message: string; cardIdentity?: string; holderName?: string; cutoff?: string; previousMessage?: string };
export default function DriverActivityImport({ staffId, staffName, onImported }: { staffId: number; staffName: string; onImported: () => void }) {
  const input = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<UploadResult | null>(null);
  const [error, setError] = useState("");
  async function upload(selected: File, confirmCard?: string) {
    setError(""); setBusy(true); setResult(null);
    try {
      if (!/\.ddd$/i.test(selected.name) || selected.size < 5 || selected.size > 4 * 1024 * 1024) throw new Error("En fazla 4 MB büyüklüğünde bir şoför kartı .DDD dosyası seçin.");
      const body = new FormData(); body.append("file", selected);
      if (confirmCard) body.append("confirmCard", confirmCard);
      const response: UploadResult = await dutyRequest(`/api/company/staff/${staffId}/tachograph`, { method: "POST", body });
      setResult(response);
      if (response.status !== "NeedsLink") { setFile(null); onImported(); window.dispatchEvent(new Event("travela-tachograph-updated")); }
    } catch (cause) { setError(cause instanceof Error ? cause.message : "Dosya işlenemedi. Yeniden deneyin."); }
    finally { setBusy(false); if (input.current) input.current.value = ""; }
  }
  return <div className="tachograph-upload">
    <input ref={input} type="file" accept=".ddd,.DDD" hidden aria-label="Şoför kartı dosyası" disabled={busy} onChange={event => {
      const selected = event.target.files?.[0]; if (selected) { setFile(selected); void upload(selected); }
    }} />
    <button type="button" className="primary-button" disabled={busy} onClick={() => input.current?.click()}>Takograf dosyası yükle</button>
    {busy && <p role="status">Dosya okunuyor…</p>}
    {error && <p role="alert">{error}</p>}
    {result && <div role="status"><p>{result.message}</p>{result.previousMessage && <p>Önceki işlem: {result.previousMessage}</p>}
      {result.status === "NeedsLink" && file && <div className="duty-notice">
        <p>Seçili şoför: <strong>{staffName}</strong><br />Kart sahibi: <strong>{result.holderName}</strong><br />Kart kimliği: {result.cardIdentity}</p>
        <p>Ad benzerliğiyle otomatik eşleştirme yapılmaz. Kartı veya personel belgesini kontrol edin. İlk bağlantı yalnızca bu karta yapılır.</p>
        <button type="button" disabled={busy} onClick={() => void upload(file, result.cardIdentity)}>Bu kartı {staffName} ile bağla ve dosyayı işle</button>
        <button type="button" disabled={busy} onClick={() => { setResult(null); setFile(null); }}>Vazgeç</button>
      </div>}
    </div>}
  </div>;
}
