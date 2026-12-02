using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Travela.Api.DriverDuty;
using Travela.Api.Models;
using Travela.Data;
using Travela.Models;

internal static class DriverPrecheckChecks
{
    public static void Unit()
    {
        var count = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); count++; }
        var at = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var departure = at.AddDays(2);
        DutyIssue Issue(string code, string status = "Unable", DateTime? start = null, DateTime? end = null) =>
            new(code, status, 1, code + " açıklaması", start ?? departure, end ?? departure.AddHours(6), null, null, "Sonraki işlem");
        DutyResult Result(params DutyIssue[] issues) => new(0, DriverDutyEngine.Status(issues), at, DriverDutyRules.V1, "", [],
            [new(1, "Test Şoför", "Unable", null, null, null, null, null, issues.ToList())]);
        DutyPrecheckResult Summary(bool plan, params DutyIssue[] issues) => DriverDutyPrecheck.From(Result(issues), departure, plan);

        var limited = Summary(false, Issue("FutureScope"));
        Check(limited.Status == "Missing", "Gelecek seferin tamamı bilinmiyorsa açık sınırlama gösterilir");
        Check(limited.Notice.Contains("dağılımı değerlendirilmedi") && limited.Notice.Contains("süre bölüştürülmez"), "Çok şoför ve sefer süresi varsayımları yasaktır");
        var missing = Summary(false, Issue("DataGap", start: at.AddDays(-5), end: at), Issue("NoFile"));
        Check(missing.Status == "Missing" && missing.NextAction?.StaffId == 1, "Eksik veride tek dosya yükleme işlemi sunulur");
        Check(Summary(false, Issue("LegalCurrency")).Status == "Missing", "Kural güncelliği engeli korunur");
        Check(Summary(false, Issue("NoFile"), Issue("CrewConflict", "NotSuitable")).Status == "Blocked", "Atama çakışması eksikler içinde gizlenmez");
        Check(Summary(false, Issue("DailyDriving")).Status == "Missing", "Geçmiş sayaç sınırlaması gelecekte kesin ihlal sayılmaz");
        Check(Summary(false, Issue("NoDriver")).Status == "Missing", "Şoförsüz sefer uygun sayılmaz");
        Check(Summary(false, Issue("Signature")).Findings[0].Category == "File", "İmza dosya sorunu olarak ayrılır");
        Check(Summary(false, Issue("CrewConflict", "NotSuitable")).Findings[0].Category == "Assignment", "Atama sorunu ayrılır");
        Check(Summary(false, Issue("DailyRest")).Findings[0].Category == "DrivingRest", "Sürüş ve dinlenme bulgusu ayrılır");
        Console.WriteLine($"Driver precheck: {count} unit checks passed.");
    }

    public static async Task Run(TravelaDbContext db, HttpClient http, Action<bool, string> check,
        string token, string otherToken, string passengerToken, Trip trip, int staff)
    {
        Unit();
        async Task<HttpResponseMessage> Send(string? auth, object body) {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/trips/driver-duty/precheck");
            if (auth != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth);
            request.Content = JsonContent.Create(body); return await http.SendAsync(request);
        }
        object Input(int[] ids, int? id = null, DateTime? departure = null, DateTime? arrival = null) =>
            new { tripId = id, drivers = ids, departureTime = departure ?? trip.DepartureTime, arrivalTime = arrival ?? trip.ArrivalTime };
        async Task<JsonElement> Preview(object body) {
            var response = await Send(token, body);
            if (!response.IsSuccessStatusCode) throw new Exception(await response.Content.ReadAsStringAsync());
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
        async Task<object> Counts() => new {
            trips = await db.Trips.CountAsync(), crew = await db.TripCrews.CountAsync(), activities = await db.DriverActivities.CountAsync(),
            plans = await db.TripDutyPlans.CountAsync(), rows = await db.PlannedDriverActivities.CountAsync(), motions = await db.TripVehicleMotions.CountAsync(),
            evaluations = await db.DriverDutyEvaluations.CountAsync(), audits = await db.DriverDutyAudits.CountAsync(), coverages = await db.DriverCoverages.CountAsync(),
            states = await db.TripDutyStates.AsNoTracking().OrderBy(s => s.TripId).ToListAsync()
        };
        var inactive = new CompanyStaff { CompanyId = trip.CompanyId, FullName = "Pasif Şoför", IsActive = false };
        var attendant = new CompanyStaff { CompanyId = trip.CompanyId, FullName = "Muavin", Duty = "Attendant" };
        var foreign = new CompanyStaff { CompanyId = await db.Companies.Where(c => c.Id != trip.CompanyId).Select(c => c.Id).FirstAsync(), FullName = "Gizli Diğer Firma Personeli" };
        db.AddRange(inactive, attendant, foreign); await db.SaveChangesAsync();
        var before = DriverDutyService.Serialize(await Counts());
        var conflict = await Preview(Input([staff]));
        check(conflict.GetProperty("status").GetString() == "Blocked" && conflict.GetProperty("findings").EnumerateArray().Any(f => f.GetProperty("message").GetString()!.Contains("çakışan")), "Kaydedilmemiş seferde kayıtlı başka atama otomatik bulunur");
        var existing = await Preview(Input([staff], trip.Id));
        check(existing.GetProperty("status").GetString() == "Missing" && !existing.GetProperty("findings").EnumerateArray().Any(f => f.GetProperty("message").GetString()!.Contains("çakışan görevi")), "Düzenlemede kendi seferi çakışma sayılmaz; eksik geçmiş tarihle belirtilir");
        check(existing.GetProperty("findings").EnumerateArray().All(f => f.TryGetProperty("start", out _) && f.TryGetProperty("end", out _)) &&
            !existing.ToString().Contains("tamamını sürüş veya duruş"), "Ön kontrol eksik tarihi açıklar; zorunlu plan formu istemez");
        check((await Preview(Input([]))).GetProperty("status").GetString() == "Missing", "Şoförsüz taslakta bilgi eksik gösterilir");
        check((await Preview(Input([int.MaxValue]))).GetProperty("status").GetString() == "Blocked", "Kayıtsız veya yabancı şoför uygun sayılmaz");
        var foreignResult = await Preview(Input([foreign.Id]));
        check(foreignResult.GetProperty("status").GetString() == "Blocked" && !foreignResult.ToString().Contains(foreign.FullName), "Başka firmanın personeli hakkında bilgi sızmaz");
        check((await Preview(Input([inactive.Id]))).GetProperty("status").GetString() == "Blocked" &&
            (await Preview(Input([attendant.Id]))).GetProperty("status").GetString() == "Blocked", "Aktiflik ve görev kontrolleri ön kontrolde korunur");
        check((await Send(otherToken, Input([staff], trip.Id))).StatusCode == HttpStatusCode.NotFound &&
            (await Send(passengerToken, Input([staff]))).StatusCode == HttpStatusCode.Forbidden &&
            (await Send(null, Input([staff]))).StatusCode == HttpStatusCode.Unauthorized, "Ön kontrolde firma, rol ve oturum sınırları korunur");
        check((await Send(token, Input([staff, staff]))).StatusCode == HttpStatusCode.BadRequest &&
            (await Send(token, Input([staff], departure: trip.ArrivalTime))).StatusCode == HttpStatusCode.BadRequest, "Tekrarlı seçim ve geçersiz saatler sunucuda reddedilir");
        var moved = await Preview(Input([staff], arrival: trip.DepartureTime, departure: trip.DepartureTime.AddHours(-6)));
        check(moved.GetProperty("status").GetString() == "Missing", "Sefer saati değişince eski çakışma yeniden kullanılamaz; bitişik atama geçerlidir");
        check(before == DriverDutyService.Serialize(await Counts()), "Ön kontrol faaliyet, plan, ekip ataması/onayı, tamlık beyanı veya geçmiş değerlendirme üretmez/değiştirmez");
    }
}
