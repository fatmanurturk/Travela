import { test, expect } from "@playwright/test";
import fs from "node:fs";

const bytes = fs.readFileSync("../tools/tachograph-bridge/testdata/spec-g1.ddd");
const people = [1, 2].map(id => ({ id, fullName: id === 1 ? "Ali Şoför" : "Ayşe Şoför", duty: "Driver", isActive: true, documents: [], languages: [], licenseClasses: [], vehicleTypes: [] }));
const trip = { id: 12, companyId: 1, companyName: "Test Firma", busId: 4, busPlateNumber: "34 TEST 01", busCapacity: 20, busIsActive: true, companyIsActive: true, routeId: 3, departureCity: "İstanbul", arrivalCity: "Ankara", departureTime: "2099-01-05T07:00:00Z", arrivalTime: "2099-01-05T13:00:00Z", price: 550, availableSeats: 20, status: "Scheduled", createdAt: "2026-11-01T07:00:00Z", changeVersion: 1 };
const summary = (blocked = false) => ({ status: blocked ? "Blocked" : "Missing", title: blocked ? "Atama engeli bulundu" : "Değerlendirme sınırlı", evaluatedAt: "2026-12-02T07:00:00Z",
  findings: [{ category: blocked ? "Assignment" : "Data", message: blocked ? "Şoförün başka seferde çakışan görevi var." : "Son kayıtlar değerlendirme için yeterince güncel değil.", fullName: "Ali Şoför", start: "2026-11-30T15:45:00Z", end: "2026-12-02T07:00:00Z" }],
  nextAction: { message: blocked ? "Çakışan ekip atamasını değiştirin." : "Daha güncel dosya yükleyin.", staffId: blocked ? null : 1 }, checked: ["Atama çakışmaları", "İşlenmiş .DDD dosyaları"], notice: "Sefer içi dağılım değerlendirilmedi; bilinmeyen süreler dinlenme sayılmaz. Kesin yasal uygunluk veya ekip onayı değildir." });

async function setup(page, { canUpload = true } = {}) {
  const state = { uploads: [], binding: null, calls: [], prechecks: [], blocked: false, uploadStatus: "Processed" };
  await page.addInitScript(() => { sessionStorage.setItem("travela_token", "driver-ui"); sessionStorage.setItem("travela_user", JSON.stringify({ role: "Company", name: "Yetkili" })); });
  await page.route("**/api/**", async route => {
    const request = route.request(), url = new URL(request.url()), path = url.pathname, method = request.method();
    state.calls.push({ path, method });
    if (path === "/api/trips/driver-duty/precheck") { state.prechecks.push(request.postDataJSON()); return route.fulfill({ json: summary(state.blocked) }); }
    if (path === "/api/company/profile") return route.fulfill({ json: { name: "Test Firma" } });
    if (path === "/api/company/staff") return route.fulfill({ json: people });
    if (path === "/api/company/staff/1") return route.fulfill({ json: people[0] });
    if (path === "/api/company/staff/1/tachograph") {
      if (method === "GET") return route.fulfill({ json: { binding: state.binding, uploads: state.uploads, last: state.uploads.find(u => u.status === "Processed") ?? null, canUpload, stale: true } });
      if (!state.binding && !request.postDataBuffer()?.includes(Buffer.from('name="confirmCard"'))) return route.fulfill({ json: { status: "NeedsLink", message: "Kartın seçili şoföre ait olduğunu kontrol ederek ilk kart bağlantısını onaylayın.", cardIdentity: "18:TESTCARD00000000", holderName: "Ali Kart Sahibi" } });
      if (state.uploadStatus !== "Processed") return route.fulfill({ json: { status: state.uploadStatus, message: state.uploadStatus === "Duplicate" ? "Bu dosya daha önce yüklenmiş." : "Dosya önceki dosyalarla çelişiyor. Kayıtlar değiştirilmedi." } });
      state.binding = { cardIdentity: "18:TESTCARD00000000", holderName: "Ali Kart Sahibi" };
      state.uploads = [{ id: 1, status: "Processed", message: "Dosya işlendi. Dijital imza doğrulanmadı.", holderName: "Ali Kart Sahibi", cardIdentity: state.binding.cardIdentity, dataStart: "2026-11-01T00:00:00Z", cutoff: "2026-11-30T15:45:00Z", uploadedAt: "2026-12-02T07:00:00Z", downloadedAt: null, parserVersion: "test-parser", sha256: "abc" }];
      return route.fulfill({ json: { status: "Processed", message: "Dosya işlendi. Dijital imza doğrulanmadı." } });
    }
    if (path === "/api/company/staff/1/activities") return route.fulfill({ json: { activities: [{ id: 99, start: "2026-11-29T20:00:00Z", end: "2026-11-29T22:00:00Z", kind: "Rest", source: "Manual" }], audit: [] } });
    if (path === "/api/trips/summary") return route.fulfill({ json: { totalTrips: 1, scheduledTrips: 1, inProgressTrips: 0, completedTrips: 0, cancelledTrips: 0 } });
    if (path === "/api/trips") return route.fulfill({ json: { items: [trip], totalCount: 1, totalPages: 1 } });
    if (path === "/api/trips/12") return route.fulfill({ json: trip });
    if (path === "/api/trips/12/crew") return route.fulfill({ json: { crew: people, changeVersion: 1 } });
    if (path === "/api/trips/12/stops") return route.fulfill({ json: { stops: [], fares: [], missingFares: [], changeVersion: 1 } });
    if (path === "/api/trips/12/changes") return route.fulfill({ json: { changes: [], changeVersion: 1 } });
    if (path === "/api/trips/12/driver-duty") return route.fulfill({ json: { precheck: summary(), result: { drivers: [{ staffId: 1, fullName: "Ali Şoför", lastActivityEnd: null, issues: [], historicalIssues: [] }], notice: "İmza doğrulanmadı.", rules: { version: "test-v2", source: "https://www.kgm.gov.tr" } } } });
    if (path === "/api/buses") return route.fulfill({ json: { items: [] } });
    return route.fulfill({ json: [] });
  });
  return state;
}

for (const width of [390, 1440]) test(`Kart dosyası, ilk bağlantı, tekrar ve geçmiş ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 1000 }); const state = await setup(page); await page.goto("/company/staff?detail=1");
  const section = page.getByRole("region", { name: "Şoför faaliyet geçmişi" });
  await expect(section.getByRole("button", { name: "Takograf dosyası yükle", exact: true })).toBeVisible();
  await section.getByLabel("Şoför kartı dosyası").setInputFiles({ name: "driver.DDD", mimeType: "application/octet-stream", buffer: bytes });
  await expect(section).toContainText("Ali Kart Sahibi"); expect(state.binding).toBeNull();
  await section.getByRole("button", { name: "Bu kartı Ali Şoför ile bağla ve dosyayı işle", exact: true }).click();
  await expect(section).toContainText("Son faaliyet zamanı: 30.11.2026 18:45");
  await expect(section).toContainText("Dijital imza doğrulanmadı");
  await expect(section).toContainText("Daha güncel dosya yükleyin");
  state.uploadStatus = "Duplicate";
  await section.getByLabel("Şoför kartı dosyası").setInputFiles({ name: "again.ddd", mimeType: "application/octet-stream", buffer: bytes });
  await expect(section).toContainText("Bu dosya daha önce yüklenmiş");
  await section.getByText("Ayrıntıları gör", { exact: true }).click();
  await expect(section).toContainText("Eski kayıt · değerlendirmeye alınmaz");
  for (const label of ["Faaliyet ekle", "Düzelt", "Geçersiz kıl", "Tamlık beyanını kaydet"]) await expect(section.getByRole("button", { name: label, exact: true })).toHaveCount(0);
  expect(state.calls.filter(c => c.method !== "GET").every(c => c.path.endsWith("/tachograph"))).toBe(true);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width + 1);
  await section.screenshot({ path: `../tmp/driver-duty/ddd-profile-${width}.png` });
});

test("Salt okuma ve desteklenmeyen uzantı", async ({ page }) => {
  await setup(page, { canUpload: false }); await page.goto("/company/staff?detail=1");
  await expect(page.getByRole("button", { name: "Takograf dosyası yükle", exact: true })).toHaveCount(0);
});
test("JSON dosyası arayüzde reddedilir", async ({ page }) => {
  const state = await setup(page); await page.goto("/company/staff?detail=1");
  await page.getByLabel("Şoför kartı dosyası").setInputFiles({ name: "fake.json", mimeType: "application/json", buffer: Buffer.from("{\"activities\":[]}") });
  await expect(page.getByRole("alert")).toContainText("şoför kartı .DDD dosyası");
  expect(state.calls.filter(c => c.method === "POST")).toHaveLength(0);
});

for (const width of [390, 1440]) test(`Sefer detayı yalnız ön kontrol gösterir ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 1000 }); const state = await setup(page); await page.goto("/company/trips?detail=12");
  const section = page.getByRole("region", { name: "Sefer sürüş uygunluğu" });
  await expect(section).toContainText("Değerlendirme sınırlı");
  await section.getByText("Ayrıntıları gör", { exact: true }).click();
  await expect(section).toContainText("Geçmiş sürüş/dinlenme bulguları");
  await expect(section.getByRole("button", { name: /plan|doğrula|bölüm/i })).toHaveCount(0);
  expect(state.calls.filter(c => c.method !== "GET")).toHaveLength(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width + 1);
  await section.screenshot({ path: `../tmp/driver-duty/ddd-trip-${width}.png` });
});

test("Kaydetmeden ön kontrol şoför ve saat değişince yenilenir", async ({ page }) => {
  const state = await setup(page); await page.goto("/company/trips"); await page.getByRole("button", { name: "+ Yeni Sefer Ekle" }).click();
  const section = page.getByRole("region", { name: "Sürüş ve dinlenme ön kontrolü", exact: true });
  await page.getByLabel("Kalkış tarihi ve saati").fill("2099-01-05T10:00"); await page.getByLabel("Varış tarihi ve saati").fill("2099-01-05T16:00");
  await page.getByRole("checkbox", { name: "Ali Şoför" }).check();
  await expect(section).toContainText("Değerlendirme sınırlı"); expect(state.prechecks.at(-1).drivers).toEqual([1]);
  await page.getByRole("checkbox", { name: "Ayşe Şoför" }).check();
  await expect.poll(() => state.prechecks.at(-1).drivers).toEqual([1, 2]);
  state.blocked = true;
  await page.getByLabel("Kalkış tarihi ve saati").fill("2099-01-05T11:00");
  await expect(section).not.toContainText("Değerlendirme sınırlı");
  await expect(section).toContainText("Atama engeli bulundu");
  expect(state.prechecks.at(-1).departureTime).toBe("2099-01-05T11:00+03:00");
  expect(state.calls.filter(c => c.method !== "GET").every(c => c.path.endsWith("/precheck"))).toBe(true);
});
