using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Travela.Api.DriverDuty;
using Travela.Api.Models;
using Travela.Data;
using Travela.Models;

internal static class DriverDutyChecks
{
    public static void Unit()
    {
        var count = 0;
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); count++; }
        var t = new DateTime(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);
        var rules = DriverDutyRules.DddV2;
        DutyInterval I(double start, double duration, string kind = "Driving") => new(t.AddMinutes(start), t.AddMinutes(start + duration), kind);
        List<DutyIssue> Issues(params DutyInterval[] list) => DriverDutyEngine.Check(1, list, t.AddDays(-21), list.Max(i => i.End), rules);
        bool Has(string code, params DutyInterval[] list) => Issues(list).Any(i => i.Code == code);
        foreach (var duration in new[] { 269.999, 270, 270.001 }) Check(Has("ContinuousDriving", I(0, duration)) == (duration > 270), "Kesintisiz sürüş sınırı");
        foreach (var duration in new[] { 539.999, 540, 540.001 }) Check(Has("DailyDriving", I(0, duration / 2), I(duration/2, 45, "BreakRest"), I(duration/2+45, duration/2)) == (duration > 540), "Kayan günlük sınır");
        Check(Has("ContinuousDriving", I(0, 270), I(270, 60, "Availability"), I(330, 1)), "Hazır bekleme mola değildir");
        Check(Has("ContinuousDriving", I(0, 270), I(270, 60, "OtherWork"), I(330, 1)), "Diğer çalışma mola değildir");
        Check(!Has("ContinuousDriving", I(0, 270), I(270, 45, "BreakRest"), I(315, 1)), "Ortak mola/dinlenme işareti sürüş sayacını sıfırlar");
        Check(!Has("DailyRestAnchor", I(0, 300, "BreakRest"), I(300, 360, "BreakRest")), "Dosya sınırında bitişik dinlenme birleşir");
        Check(Has("DailyRestAnchor", I(0, 300, "BreakRest"), I(300, 1, "Unknown"), I(301, 360, "BreakRest")), "Bilinmeyen dönem dinlenmeyi keser");
        Check(!Has("ContinuousDriving", I(0, 270), I(270, 1, "Unknown"), I(271, 60)), "Bilinmeyen dönem üzerinden kesintisiz ihlal kanıtlanmaz");
        Check(Has("DailyDriving", I(0, 3*1440)), "Uzun süreli faaliyet kayan pencereyi aşar");
        Check(DriverDutyEngine.Gaps([I(0, 10), I(20, 10)], t, t.AddMinutes(40)).Count == 2, "Kapsam ve boşluk ayrı bulunur");
        var violation = Issues(I(0, 271));
        var later = new[] { I(0, 271), I(271, 660, "BreakRest"), I(931, 30) };
        Check(!DriverDutyEngine.CurrentEffects(violation, later, t.AddMinutes(961), rules).Any(i => i.Code == "ContinuousDriving"), "Geçmiş ihlal sonraki dinlenmeden sonra atamayı sürekli engellemez");
        Check(violation.Any(i => i.Code == "ContinuousDriving"), "Geçmiş ihlal silinmez");
        Check(!DriverDutyEngine.CurrentEffects(violation, [I(0,271), I(271,15,"BreakRest"), I(286,30), I(316,30,"BreakRest")], t.AddMinutes(346), rules).Any(i => i.Code == "ContinuousDriving"), "Sonraki 15+30 mola eski sayacı sıfırlar");
        Check(DriverDutyEngine.CurrentEffects(violation, [I(0, 271)], t.AddMinutes(272), rules).Any(i => i.Code == "ContinuousDriving" && i.Status == "Unable"), "Çözümsüz geçmiş sayaç etkisi kesin gelecek ihlali gibi sunulmaz");
        var daily = Issues(I(0, 600));
        Check(!DriverDutyEngine.CurrentEffects(daily, [I(0, 600)], t.AddDays(3), rules).Any(i => i.Code == "DailyDriving"), "Eski günlük ihlal ilgili zaman penceresi dışında engellemez");
        Check(!rules.CurrentConsolidationConfirmed && rules.Version != DriverDutyRules.V1.Version, "Yeni sürüm güncellik engelini ayarla kaldırmaz");
        Console.WriteLine($"Driver duty: {count} checks passed.");
    }

    public static async Task Run(TravelaDbContext db, HttpClient http, Action<bool, string> check, User owner, User foreign, User passenger, Trip trip)
    {
        Unit(); await DriverImportChecks.Run(); DriverPrecheckChecks.Unit();
        async Task<HttpResponseMessage> Send(string method, string path, string? token, object? body = null) {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null) request.Content = JsonContent.Create(body);
            return await http.SendAsync(request);
        }
        async Task<JsonElement> Json(HttpResponseMessage response) { if (!response.IsSuccessStatusCode) throw new Exception(await response.Content.ReadAsStringAsync()); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
        async Task<string> Login(User u) => (await Json(await Send("POST", "/api/auth/login", null, new { u.Email, password = "TestPass123!" }))).GetProperty("token").GetString()!;
        var token = await Login(owner); var other = await Login(foreign); var passengerToken = await Login(passenger);
        var staff = (await Json(await Send("POST", "/api/company/staff", token, new { fullName = "DDD Test Şoförü", duty = "Driver", isActive = true }))).GetProperty("id").GetInt32();
        var path = $"/api/company/staff/{staff}";
        var old = new DriverActivity { CompanyId = owner.CompanyId!.Value, StaffId = staff, Start = DateTime.UtcNow.AddDays(-2), End = DateTime.UtcNow.AddDays(-1), Kind = "Rest", Source = "Manual", UpdatedAt = DateTime.UtcNow, Version = 1 };
        db.DriverActivities.Add(old); await db.SaveChangesAsync();
        var bytes = File.ReadAllBytes("tools/tachograph-bridge/testdata/spec-g1.ddd");
        async Task<HttpResponseMessage> Upload(byte[] data, string? auth, string? confirm = null, int? target = null) {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/company/staff/{target ?? staff}/tachograph");
            if (auth != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth);
            using var form = new MultipartFormDataContent(); form.Add(new ByteArrayContent(data), "file", "card.DDD");
            if (confirm != null) form.Add(new StringContent(confirm), "confirmCard"); request.Content = form;
            return await http.SendAsync(request);
        }
        check((await Upload(bytes, other)).StatusCode == HttpStatusCode.NotFound && (await Upload(bytes, passengerToken)).StatusCode == HttpStatusCode.Forbidden && (await Upload(bytes, null)).StatusCode == HttpStatusCode.Unauthorized, "Dosyada firma/rol/oturum sınırları");
        var preview = await Json(await Upload(bytes, token));
        check(preview.GetProperty("status").GetString() == "NeedsLink" && !await db.DriverCardBindings.AnyAsync(b => b.StaffId == staff), "İlk dosya ad benzerliğiyle bağlanmaz veya kaydedilmez");
        var card = preview.GetProperty("cardIdentity").GetString()!;
        var processed = await Json(await Upload(bytes, token, card));
        check(processed.GetProperty("status").GetString() == "Processed", "İkili dosya açık kart onayıyla işlenir");
        var imported = await db.DriverActivities.CountAsync(a => a.StaffId == staff && a.Source == "DDD");
        check((await Json(await Upload(bytes, token))).GetProperty("status").GetString() == "Duplicate" && imported == await db.DriverActivities.CountAsync(a => a.StaffId == staff && a.Source == "DDD"), "Aynı dosya çoğaltılmaz");
        var overlapping = bytes.Concat(new byte[] { 0x05,0x0e,0,0,4,0x69,0x0a,0x00,0x00 }).ToArray();
        var repeatedContent = await Json(await Upload(overlapping, token));
        check(repeatedContent.GetProperty("status").GetString() == "Processed" && repeatedContent.GetProperty("imported").GetInt32() == 0 &&
            imported == await db.DriverActivities.CountAsync(a => a.StaffId == staff && a.Source == "DDD"), "Farklı dosyalarda örtüşen aynı faaliyetler çoğaltılmaz; iki özgün dosya da korunur");
        var conflicting = bytes.ToArray();
        for (var p=0;p<conflicting.Length;) { var tag=(conflicting[p]<<8)|conflicting[p+1]; var n=(conflicting[p+3]<<8)|conflicting[p+4]; if(tag==0x0504) { conflicting[p+5+4+12]=0x18; break; } p+=5+n; }
        check((await Json(await Upload(conflicting, token))).GetProperty("status").GetString() == "Conflict" && imported == await db.DriverActivities.CountAsync(a => a.StaffId == staff && a.Source == "DDD"), "Çelişen dosya ayrı sonuçla saklanır, kayıtların üzerine yazılmaz");
        var upload = await db.TachographUploads.AsNoTracking().Where(u => u.StaffId == staff).OrderBy(u => u.Id).FirstAsync();
        check(upload.Original.SequenceEqual(bytes) && upload.UploadedBy == owner.Id && upload.Sha256.Length == 64 && upload.SignatureStatus == "NotVerified", "Özgün dosya, özet, kullanıcı ve imza durumu özel depoda korunur");
        byte[] ChangeIdentity() { var changed = bytes.ToArray(); for (var p=0;p<changed.Length;) { var tag = (changed[p]<<8)|changed[p+1]; var n = (changed[p+3]<<8)|changed[p+4]; if (tag==0x0520) { changed[p+6]=(byte)'X'; break; } p+=5+n; } return changed; }
        check((await Json(await Upload(ChangeIdentity(), token))).GetProperty("status").GetString() == "CardMismatch", "Aynı adla farklı kart seçili şoföre yazılmaz");
        var second = (await Json(await Send("POST", "/api/company/staff", token, new { fullName = "İkinci Şoför", duty = "Driver", isActive = true }))).GetProperty("id").GetInt32();
        check((await Json(await Upload(bytes, token, card, second))).GetProperty("status").GetString() == "CardMismatch", "Bağlı kart başka personele bağlanmaz");
        foreach (var data in new[] { new byte[] { 0x76,1,0,0,0 }, bytes[..20], "{\"activities\":[]}"u8.ToArray() })
            check((await Json(await Upload(data, token))).GetProperty("status").GetString() == "Rejected", "Araç ünitesi, bozuk ve uzantısı değiştirilmiş JSON reddedilir");
        foreach (var (method, endpoint) in new[] { ("POST", path+"/activities"), ("PUT", path+$"/activities/{old.Id}"), ("POST", path+$"/activities/{old.Id}/invalidate"), ("PUT", path+"/activity-coverage"), ("POST", path+"/activities/import"), ("PUT", $"/api/trips/{trip.Id}/driver-duty/plan"), ("POST", $"/api/trips/{trip.Id}/driver-duty/verify") })
            check((await Send(method, endpoint, token, new {})).StatusCode == HttpStatusCode.Gone, "Elle yazma/plan/onay uçları kapalı: " + endpoint);
        check(await db.DriverActivities.AnyAsync(a => a.Id == old.Id && a.Source == "Manual") && await db.DriverDutyAudits.AnyAsync(a => a.StaffId == staff && a.Action == "DDDImport"), "Eski kayıtlar ve yeni yükleme denetim izi korunur");
        var version = (await Json(await Send("GET", $"/api/trips/{trip.Id}/crew", token))).GetProperty("changeVersion").GetInt32();
        await Json(await Send("PUT", $"/api/trips/{trip.Id}/crew", token, new { expectedVersion = version, crew = new { drivers = new[] { staff }, attendants = Array.Empty<int>() } }));
        await DriverPrecheckChecks.Run(db, http, check, token, other, passengerToken, trip, staff);
        var duty = await Json(await Send("GET", $"/api/trips/{trip.Id}/driver-duty", token));
        check(duty.GetProperty("result").GetProperty("status").GetString() == "Unable" && !duty.ToString().Contains("Declaration"), "Eski elle dinlenme ve beyan dosya geçmişi sayılmaz");
        var fixedCutoff = (await db.TachographUploads.AsNoTracking().SingleAsync(u => u.Id == upload.Id)).Cutoff;
        _ = await Json(await Send("GET", $"/api/trips/{trip.Id}/driver-duty", token));
        check((await db.TachographUploads.AsNoTracking().SingleAsync(u => u.Id == upload.Id)).Cutoff == fixedCutoff, "Hareketli saat dosyanın sabit kapsamını anında eskitmez");
        var stored = await db.TachographUploads.SingleAsync(u => u.Id == upload.Id); stored.Message = "changed";
        var blocked = false; try { await db.SaveChangesAsync(); } catch (InvalidOperationException) { blocked = true; }
        check(blocked, "Dosya kanıtı sonradan değiştirilemez"); db.Entry(stored).State = EntityState.Unchanged;
        var permission = await db.RolePermissions.Include(p => p.Permission).Include(p => p.Role).SingleAsync(p => p.Role.Name == "Company" && p.Permission.Name == "trip.update");
        db.RolePermissions.Remove(permission); await db.SaveChangesAsync();
        check((await Send("GET", path+"/tachograph", token)).IsSuccessStatusCode && (await Upload(bytes, token)).StatusCode == HttpStatusCode.Forbidden, "Salt okuma dosya yükleyemez");
        db.RolePermissions.Add(new RolePermission { RoleId = permission.RoleId, PermissionId = permission.PermissionId }); await db.SaveChangesAsync();
    }
}
