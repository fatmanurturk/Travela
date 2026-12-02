import { apiUrl } from "./api";

export const activityKinds: Record<string, string> = { Driving: "Sürüş", OtherWork: "Diğer çalışma", Availability: "Hazır bekleme", Break: "Mola (eski kayıt)", Rest: "Dinlenme (eski kayıt)", BreakRest: "Mola / dinlenme", Unknown: "Bilinmeyen / kart takılı değil" };
export const dutyStatuses: Record<string, string> = { Suitable: "Uygun", PlanChange: "Plan değişikliği gerekli", NotSuitable: "Uygun değil", Unable: "Değerlendirilemiyor" };
export type Activity = { id: number; start: string; end: string; kind: string; source: string; tripId: number | null; busId: number | null; notes: string | null; invalidated: boolean; updatedAt: string; version: number };
export type Coverage = { start: string; end: string; declaredAt: string; declaredBy: number; version: number };
export type DutyAudit = { id: number; action: string; userId: number; at: string; reason: string; beforeJson: string | null; afterJson: string | null };
export type DutyIssue = { code: string; status: string; staffId: number | null; message: string; start: string; end: string; calculatedMinutes: number | null; limitMinutes: number | null; suggestion: string };
export type DutyDriver = { staffId: number; fullName: string; status: string; dataStart: string | null; lastActivityEnd: string | null; lastUpdatedAt: string | null; declaredStart: string | null; declaredEnd: string | null; issues: DutyIssue[]; historicalIssues: DutyIssue[] };
export type DutyResult = { tripId: number; status: string; summary: string; evaluatedAt: string; notice: string; rules: { version: string; source: string; scope: string; effectiveFrom: string; reviewedAt: string; currentConsolidationConfirmed: boolean }; issues: DutyIssue[]; drivers: DutyDriver[] };
export const dutyDate = (value?: string | null) => value ? new Intl.DateTimeFormat("tr-TR", { timeZone: "Europe/Istanbul", dateStyle: "short", timeStyle: "short" }).format(new Date(value.endsWith("Z") || /[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`)) : "Kayıt yok";
export function turkeyInput(value: string) {
  const date = new Date(value.endsWith("Z") || /[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`);
  return new Date(date.getTime() + 3 * 3600000).toISOString().slice(0, 16);
}
export const dutyUtc = (value: string) => new Date(`${value}:00+03:00`).toISOString();
export const dutyMinutes = (minutes: number) => `${Math.round(minutes * 100) / 100} dk`;
export async function dutyRequest(path: string, options: RequestInit = {}) {
  const response = await fetch(apiUrl(path), { ...options, headers: { Authorization: `Bearer ${sessionStorage.getItem("travela_token")}`, ...(options.body instanceof FormData ? {} : { "Content-Type": "application/json" }), ...options.headers }, cache: "no-store" });
  const body = await response.json().catch(() => null);
  if (!response.ok) throw new Error(body?.message ?? (body?.errors ? Object.values(body.errors).flat().join(" ") : "Sürüş takibi alınamadı. Oturumunuzu ve yetkinizi kontrol edin."));
  return body;
}
