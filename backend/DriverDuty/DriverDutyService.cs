using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Travela.Api.Models;
using Travela.Data;
using Travela.Models;

namespace Travela.Api.DriverDuty;

public sealed class DriverDutyService(TravelaDbContext db, TimeProvider clock)
{
    private sealed record Member(int StaffId, string FullName, bool IsActive, string Duty);
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Serialize(object? value) => JsonSerializer.Serialize(value, Json);
    public static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    public static async Task LockCompany(TravelaDbContext context, int company, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction == null) throw new InvalidOperationException("Sürüş işlemi bir transaction gerektirir.");
        _ = await context.Companies.FromSqlInterpolated($"SELECT * FROM Companies WITH (UPDLOCK,HOLDLOCK) WHERE Id={company}").AsNoTracking().SingleAsync(ct);
    }

    public async Task RefreshCompany(int company, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var trips = await db.Trips.Where(t => t.CompanyId == company && t.ArrivalTime > now &&
            t.Status != "Cancelled" && t.Status != "İptal Edildi" && t.Status != "Completed" && t.Status != "Tamamlandı").OrderBy(t => t.Id).ToListAsync(ct);
        foreach (var trip in trips) await Evaluate(trip, ct);
        foreach (var state in await db.TripDutyStates.Where(s => s.CompanyId == company && s.VerifiedAt != null).ToListAsync(ct)) {
            state.VerifiedAt = null; state.VerifiedBy = null; state.Warning = "Dosyaya dayalı ön kontrol ekip onayı değildir; eski doğrulama geçmişte korundu.";
        }
    }

    // Single assessment for saved trips and detached proposals; no future activity is synthesized.
    public async Task<(DutyResult Result, string InputHash)> Assess(Trip trip, CancellationToken ct, int[]? selectedDrivers = null)
    {
        var now = clock.GetUtcNow().UtcDateTime; var rules = DriverDutyRules.For(trip.DepartureTime);
        var departure = Utc(trip.DepartureTime); var until = Utc(trip.ArrivalTime);
        var assessmentEnd = departure < now ? departure : now;
        var from = assessmentEnd.AddDays(-rules.HistoryDays);
        var crew = selectedDrivers == null
            ? await db.TripCrews.AsNoTracking().Where(c => c.TripId == trip.Id && c.CompanyId == trip.CompanyId && c.Duty == "Driver")
                .OrderBy(c => c.StaffId).Select(c => new Member(c.StaffId, c.Staff.FullName, c.Staff.IsActive, c.Staff.Duty)).ToListAsync(ct)
            : await db.CompanyStaff.AsNoTracking().Where(s => s.CompanyId == trip.CompanyId && selectedDrivers.Contains(s.Id))
                .OrderBy(s => s.Id).Select(s => new Member(s.Id, s.FullName, s.IsActive, s.Duty)).ToListAsync(ct);
        var ids = crew.Select(c => c.StaffId).ToArray();
        var actual = await db.DriverActivities.AsNoTracking().Where(a => a.CompanyId == trip.CompanyId && ids.Contains(a.StaffId) &&
            a.Source == "DDD" && a.TachographUploadId != null && !a.Invalidated && a.TachographUpload!.Status == "Processed" &&
            a.End > from && a.Start < assessmentEnd).OrderBy(a => a.Start).ToListAsync(ct);
        var files = await db.TachographUploads.AsNoTracking().Where(u => u.CompanyId == trip.CompanyId && ids.Contains(u.StaffId) && u.Status == "Processed")
            .Select(u => new { u.Id, u.StaffId, u.DataStart, u.Cutoff, u.UploadedAt, u.SignatureStatus, u.Sha256, u.ParserVersion }).ToListAsync(ct);
        var latestAttempts = await db.TachographUploads.AsNoTracking().Where(u => u.CompanyId == trip.CompanyId && ids.Contains(u.StaffId))
            .Select(u => new { u.Id, u.StaffId, u.Status, u.UploadedAt }).ToListAsync(ct);
        var assigned = await db.TripCrews.AsNoTracking().Where(c => c.CompanyId == trip.CompanyId && ids.Contains(c.StaffId) && c.Duty == "Driver" &&
            c.TripId != trip.Id && c.Trip.DepartureTime < until && c.Trip.ArrivalTime > departure &&
            (c.Trip.Status == "Scheduled" || c.Trip.Status == "Planlandı" || c.Trip.Status == "Planlandi" || c.Trip.Status == "InProgress" || c.Trip.Status == "In Progress" || c.Trip.Status == "Devam Ediyor"))
            .Select(c => new { c.StaffId, c.TripId, c.Trip.DepartureTime, c.Trip.ArrivalTime }).OrderBy(c => c.TripId).ThenBy(c => c.StaffId).ToListAsync(ct);
        var global = new List<DutyIssue>();
        void Global(string code, string message, string suggestion) => global.Add(new(code, "Unable", null, message, departure, until, null, null, suggestion));
        if (selectedDrivers != null && selectedDrivers.Any(id => !ids.Contains(id)))
            global.Add(new("UnknownDriver", "NotSuitable", null, "Seçilen personel bulunamadı veya firmanıza ait değil.", departure, until, null, null, "Firmanızın kayıtlı şoförlerinden birini seçin."));
        if (!rules.CurrentConsolidationConfirmed) Global("LegalCurrency", "Güncel konsolide resmî kural metni kesinleştirilemedi; kesin uygunluk verilemiyor.", "Bu ön kontrolün kapsam sınırlarını dikkate alın.");
        if (departure < rules.EffectiveFrom) Global("RuleDate", "Bu tarihe uygulanabilir bir kural sürümü yok.", "Bu tarih için ayrı inceleme gerekir.");
        if (crew.Count == 0) Global("NoDriver", "Seferde atanmış şoför bulunmuyor.", "Mevcut personelden şoför seçin.");
        if (crew.Count > 1) Global("MultiDriver", "Çok şoförlü çalışmanın dinlenme istisnaları desteklenmiyor; süreler şoförlere bölüştürülmedi.", "Çok şoförlü çalışma için ayrı inceleme gerekir.");
        Global("FutureScope", "Kart dosyası gelecekteki seferin sürüş, mola ve dinlenme dağılımını kanıtlamaz; seferin tamamı değerlendirilemiyor.", "Kalkış öncesinde güncel kart dosyasını kontrol edin.");
        var driversResult = new List<DriverDutyResult>();
        foreach (var member in crew) {
            var issues = new List<DutyIssue>();
            void Issue(string code, string message, DateTime a, DateTime b, string suggestion, string status = "Unable") => issues.Add(new(code, status, member.StaffId, message, Utc(a), Utc(b), null, null, suggestion));
            if (!member.IsActive || member.Duty != "Driver") Issue("Inactive", "Atanan personel aktif şoför değil.", departure, until, "Aktif şoför seçin.", "NotSuitable");
            foreach (var other in assigned.Where(c => c.StaffId == member.StaffId))
                Issue("CrewConflict", $"Şoförün #{other.TripId} seferinde çakışan görevi var.", other.DepartureTime, other.ArrivalTime, "Çakışan ekip atamasını değiştirin.", "NotSuitable");
            var sourceFiles = files.Where(f => f.StaffId == member.StaffId).ToList();
            var file = sourceFiles.OrderByDescending(f => f.Cutoff).FirstOrDefault();
            var lastAttempt = latestAttempts.Where(f => f.StaffId == member.StaffId).OrderByDescending(f => f.Id).FirstOrDefault();
            if (lastAttempt != null && lastAttempt.Status != "Processed")
                Issue("FileProblem", "Son dosya işlenemedi veya önceki dosyalarla eşleşmedi; mevcut kabul edilmiş kayıtlar korundu.", assessmentEnd, assessmentEnd, "Şoföre ait güncel kart dosyasını yeniden yükleyin.");
            var history = actual.Where(a => a.StaffId == member.StaffId).ToList();
            if (file?.Cutoff == null) Issue("NoFile", "Şoföre bağlı işlenmiş .DDD dosyası bulunmuyor. Eski elle/JSON kayıtları değerlendirmeye alınmadı.", from, assessmentEnd, "Şoför kartı .DDD dosyasını yükleyin.");
            else {
                // Fixed file cutoff, not upload time or the moving wall clock, defines coverage.
                var cutoff = file.Cutoff.Value < assessmentEnd ? file.Cutoff.Value : assessmentEnd;
                var dataStart = sourceFiles.Min(f => f.DataStart);
                if (dataStart > from) Issue("FileCoverage", "Dosyalar gerekli geçmiş dönemin tamamını kapsamıyor.", from, dataStart.Value < assessmentEnd ? dataStart.Value : assessmentEnd, "Daha geniş geçmiş içeren kart dosyasını yükleyin.");
                var known = history.Where(a => a.Kind != "Unknown").Select(a => new DutyInterval(a.Start, a.End, a.Kind)).ToList();
                foreach (var gap in DriverDutyEngine.Gaps(known, from, cutoff))
                    Issue("DataGap", "Dosya kapsamındaki bu dönemde faaliyet bilinmiyor; kartın takılı olmadığı süre dinlenme sayılmadı.", gap.Start, gap.End, "Daha kapsamlı kart dosyası varsa yükleyin; bu boşluk eldeki verilerle değerlendirilemiyor.");
                if (cutoff < assessmentEnd) Issue("AfterFile", "Dosyanın son kaydından sonraki faaliyet bilinmiyor; dinlenme kabul edilmedi.", cutoff, assessmentEnd, "Daha güncel kart dosyasını yükleyin.");
                if (file.Cutoff < assessmentEnd.AddMinutes(-rules.FreshnessMinutes)) Issue("Stale", "Son kayıtlar değerlendirme için yeterince güncel değil.", file.Cutoff.Value, assessmentEnd, "Daha güncel dosya yükleyin.");
                if (sourceFiles.Any(f => f.SignatureStatus != "Verified")) Issue("Signature", "Dosyalar okunabildi; dijital imzaları doğrulanmadı. İçerik doğrulanmış takograf kanıtı olarak sunulamaz.", file.DataStart ?? from, cutoff, "Bu sonucun imza doğrulaması içermediğini dikkate alın.");
            }
            var timeline = DriverDutyEngine.MergeAdjacent(history.Select(a => new DutyInterval(a.Start, a.End, a.Kind)));
            var historical = DriverDutyEngine.Check(member.StaffId, timeline, from, assessmentEnd, rules);
            issues.AddRange(DriverDutyEngine.CurrentEffects(historical, timeline, departure, rules));
            if (history.Any(a => a.CrewMode == true)) Issue("CrewMode", "Kart kayıtlarında çok şoförlü çalışma işareti var; ilgili dinlenme istisnası hesaplanmadı.", from, assessmentEnd, "Çok şoförlü çalışma için ayrı inceleme gerekir.");
            driversResult.Add(new(member.StaffId, member.FullName, DriverDutyEngine.Status(issues.Concat(global)),
                sourceFiles.Min(f => f.DataStart), history.Count == 0 ? null : Utc(history.Max(a => a.End)),
                sourceFiles.Max(f => (DateTime?)f.UploadedAt), null, null, issues) { HistoricalIssues = historical });
        }
        var result = new DutyResult(trip.Id, DriverDutyEngine.Status(global.Concat(driversResult.SelectMany(d => d.Issues))), now, rules, DriverDutyRules.Notice, global, driversResult);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(new { trip.Id, trip.CompanyId, trip.BusId, trip.DepartureTime, trip.ArrivalTime, trip.Status, crew, actual, files, latestAttempts, assigned, rules }))));
        return (result, hash);
    }

    public async Task<(DriverDutyEvaluation Evaluation, DutyResult Result, TripDutyState State)> Evaluate(Trip trip, CancellationToken ct)
    {
        var (result, hash) = await Assess(trip, ct);
        var evaluation = new DriverDutyEvaluation { CompanyId = trip.CompanyId, TripId = trip.Id, At = result.EvaluatedAt, RuleVersion = result.Rules.Version, RulesJson = Serialize(result.Rules), InputHash = hash, ResultJson = Serialize(result) };
        db.DriverDutyEvaluations.Add(evaluation); await db.SaveChangesAsync(ct);
        var state = await db.TripDutyStates.SingleOrDefaultAsync(s => s.TripId == trip.Id, ct);
        if (state == null) { state = new TripDutyState { TripId = trip.Id, CompanyId = trip.CompanyId }; db.TripDutyStates.Add(state); }
        if (state.VerifiedAt != null) { state.VerifiedAt = null; state.VerifiedBy = null; state.Warning = "Dosyaya dayalı ön kontrol ekip onayı değildir; eski doğrulama geçmişte korundu."; }
        state.EvaluationId = evaluation.Id; state.Status = result.Status; state.UpdatedAt = result.EvaluatedAt;
        return (evaluation, result, state);
    }
}
