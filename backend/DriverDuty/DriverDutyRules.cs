namespace Travela.Api.DriverDuty;

public sealed record DutyRuleSet(string Version, DateTime EffectiveFrom, string Scope, string Source,
    DateTime ReviewedAt, bool CurrentConsolidationConfirmed,
    double ContinuousDrivingMinutes = 270, double BreakMinutes = 45, double SplitBreakMinimumMinutes = 15,
    double DailyDrivingMinutes = 540, double DailyRestMinutes = 660, double WeeklyRestMinutes = 1440,
    double TwoWeekDrivingMinutes = 5400, int HistoryDays = 21, int FreshnessMinutes = 60);

public static class DriverDutyRules
{
    // Immutable release catalogue. Company settings never override legal thresholds or this release gate.
    public static readonly DutyRuleSet V1 = new("TR-KTY98-MANUAL-2026.11-v1", new(2004, 9, 2, 0, 0, 0, DateTimeKind.Utc),
        "Türkiye içi ticari otobüs; normal dinlenme, istisnasız kullanım",
        "https://www.kgm.gov.tr/sitecollectiondocuments/kgmdocuments/trafik/kanunyonetmelik/trafikyonetmelik.pdf",
        new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), false);
    public static readonly DutyRuleSet DddV2 = V1 with { Version = "TR-KTY98-DDD-2026.12-v2", ReviewedAt = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc),
        Scope = "Türkiye içi ticari otobüs kayıtlarının sınırlı ön kontrolü; istisnalar ve seferin tamamı kapsam dışı" };
    private static readonly IReadOnlyList<DutyRuleSet> Releases = Array.AsReadOnly(new[] { DddV2 });
    // Before the first release, the evaluator emits RuleDate and cannot return Suitable.
    public static DutyRuleSet For(DateTime at) => Releases.Where(r => r.EffectiveFrom <= at).OrderByDescending(r => r.EffectiveFrom).FirstOrDefault() ?? Releases[0];
    public const string Notice = "Yalnızca işlenmiş şoför kartı .DDD kayıtları ve mevcut sefer atamaları kullanılır. Dosyanın okunması imza doğrulaması değildir. Bilinmeyen süreler dinlenme sayılmaz. Sonuç kesin yasal uygunluk veya seferin tamamına verilmiş onay değildir.";
}

public record DutyInterval(DateTime Start, DateTime End, string Kind);
public record DutyIssue(string Code, string Status, int? StaffId, string Message, DateTime Start, DateTime End,
    double? CalculatedMinutes, double? LimitMinutes, string Suggestion);
public record DriverDutyResult(int StaffId, string FullName, string Status, DateTime? DataStart, DateTime? LastActivityEnd,
    DateTime? LastUpdatedAt, DateTime? DeclaredStart, DateTime? DeclaredEnd, List<DutyIssue> Issues)
{
    public List<DutyIssue> HistoricalIssues { get; init; } = [];
}
public record DutyResult(int TripId, string Status, DateTime EvaluatedAt, DutyRuleSet Rules, string Notice,
    List<DutyIssue> Issues, List<DriverDutyResult> Drivers)
{
    public string Summary => Status switch {
        "Suitable" => "Kayıtlı bilgilerde, yalnızca kontrol edilen koşullar için engel bulunmadı.",
        "NotSuitable" => "Mevcut atamada çakışma veya personel sorunu var.",
        _ => "Dosya, veri veya kural kapsamı nedeniyle seferin tamamı değerlendirilemiyor."
    };
}

public static class DriverDutyEngine
{
    public static bool Overlaps(DateTime a, DateTime b, DateTime c, DateTime d) => a < d && c < b;
    public static string Status(IEnumerable<DutyIssue> issues) {
        var values = issues.Select(x => x.Status).ToArray();
        return values.Contains("NotSuitable") ? "NotSuitable" : values.Contains("PlanChange") ? "PlanChange" : values.Contains("Unable") ? "Unable" : "Suitable";
    }
    public static List<(DateTime Start, DateTime End)> Gaps(IEnumerable<DutyInterval> source, DateTime start, DateTime end)
    {
        var result = new List<(DateTime, DateTime)>(); var cursor = start;
        foreach (var item in source.Where(x => x.End > start && x.Start < end).OrderBy(x => x.Start)) {
            if (item.Start > cursor) result.Add((cursor, item.Start < end ? item.Start : end));
            if (item.End > cursor) cursor = item.End;
        }
        if (cursor < end) result.Add((cursor, end));
        return result;
    }
    public static List<DutyInterval> MergeAdjacent(IEnumerable<DutyInterval> source)
    {
        var result = new List<DutyInterval>();
        foreach (var item in source.OrderBy(x => x.Start).ThenBy(x => x.End)) {
            if (result.LastOrDefault() is { } last && last.End == item.Start && last.Kind == item.Kind)
                result[^1] = last with { End = item.End };
            else result.Add(item);
        }
        return result;
    }
    public static List<DutyIssue> Check(int staffId, IEnumerable<DutyInterval> source, DateTime from, DateTime until, DutyRuleSet rules)
    {
        var issues = new List<DutyIssue>();
        var list = MergeAdjacent(source.Where(x => x.Kind != "Unknown" && x.End > from && x.Start < until)
            .Select(x => x with { Start = x.Start < from ? from : x.Start, End = x.End > until ? until : x.End }));
        void Add(string code, DutyInterval item, string message, double value, double limit, string suggestion, bool limitation = false)
            => issues.Add(new(code, limitation ? "Unable" : "NotSuitable", staffId, message, item.Start, item.End, value, limit, suggestion));
        double driving = 0, breaks = 0; DateTime? previous = null;
        foreach (var item in list) {
            if (previous != null && previous != item.Start) { driving = 0; breaks = 0; } // Unknown time cannot prove a continuous-driving violation.
            var minutes = (item.End - item.Start).TotalMinutes;
            if (item.Kind == "Driving") {
                driving += minutes;
                if (driving > rules.ContinuousDrivingMinutes)
                    Add("ContinuousDriving", item, "Yeterli mola olmadan sürüş sınırı aşılıyor.", driving, rules.ContinuousDrivingMinutes, "Sürüşü bölün; yeterli mola veya şoför değişimi planlayın.");
            } else if (item.Kind is "Break" or "Rest" or "BreakRest") {
                if (minutes >= rules.BreakMinutes) { driving = 0; breaks = 0; }
                else if (minutes >= rules.SplitBreakMinimumMinutes) {
                    breaks += minutes;
                    if (breaks >= rules.BreakMinutes) { driving = 0; breaks = 0; }
                }
            }
            // OtherWork and Availability never reset driving or count as a break.
            previous = item.End;
        }
        var drive = list.Where(x => x.Kind == "Driving").ToList();
        // Extrema of a sliding integral occur at interval endpoints or endpoints shifted by the window.
        foreach (var hours in new[] { 24, 14 * 24 }) {
            var window = TimeSpan.FromHours(hours); var limit = hours == 24 ? rules.DailyDrivingMinutes : rules.TwoWeekDrivingMinutes;
            var points = drive.SelectMany(x => new[] { x.Start, x.End, x.Start + window, x.End + window }).Where(x => x <= until && x > from).Distinct();
            foreach (var end in points) {
                var start = end - window;
                var relevant = drive.Where(x => Overlaps(x.Start, x.End, start, end)).ToList();
                var minutes = relevant.Sum(x => ((x.End < end ? x.End : end) - (x.Start > start ? x.Start : start)).TotalMinutes);
                if (minutes <= limit) continue;
                var item = new DutyInterval(start, end, "Driving");
                Add(hours == 24 ? "DailyDriving" : "TwoWeekDriving", item,
                    hours == 24 ? "Kayan 24 saatte toplam sürüş sınırı aşılıyor." : "Kayan 14 günde sürüş 90 saati aşıyor; birleşik hafta yorumu incelenmeli.",
                    minutes, limit, "Sürüşü başka şoföre verin veya sefer planını değiştirin.", hours != 24);
                break; // One maximal-window reason per rule, retaining all other rules.
            }
        }
        // Rest cycles are anchored to explicit uninterrupted rest, never midnight or missing time.
        foreach (var (restMinutes, cycleHours, code) in new[] { (rules.DailyRestMinutes, 24, "DailyRest"), (rules.WeeklyRestMinutes, 7 * 24, "WeeklyRest") }) {
            DateTime? anchor = null;
            foreach (var item in list) {
                if (item.Kind is "Rest" or "BreakRest" && (item.End - item.Start).TotalMinutes >= restMinutes) {
                    if (anchor != null && item.Start > anchor.Value.AddHours(cycleHours).AddMinutes(-restMinutes))
                        Add(code, item, "Normal dinlenme döngüsü zamanında tamamlanamıyor; istisna/telafi hesabı desteklenmiyor.", (item.Start - anchor.Value).TotalMinutes, cycleHours * 60 - restMinutes, "Azaltma, bölme, telafi veya çok şoför istisnası için ayrı inceleme gerekir.", true);
                    anchor = item.End;
                } else if (anchor != null && (item.Kind is "Driving" or "OtherWork" or "Availability") && item.End > anchor.Value.AddHours(cycleHours).AddMinutes(-restMinutes)) {
                    // A gap prevents proving a missed rest, but is separately reported as insufficient data.
                    if (Gaps(list, anchor.Value, item.End).Count == 0) {
                        Add(code, item, "Normal günlük/haftalık dinlenme için kalan süre yetersiz; istisna hesabı yapılamıyor.", (item.End - anchor.Value).TotalMinutes, cycleHours * 60 - restMinutes, "Desteklenmeyen istisnalar için ayrı inceleme gerekir.", true);
                        anchor = null;
                    }
                }
            }
            if (!list.Any(x => x.Kind is "Rest" or "BreakRest" && (x.End - x.Start).TotalMinutes >= restMinutes))
                issues.Add(new(code + "Anchor", "Unable", staffId, "Gerekli kesintisiz mola/dinlenme kaydı bulunamadı.", from, until, 0, restMinutes, "Daha geniş geçmiş içeren kart dosyasını yükleyin; boş zaman dinlenme değildir."));
        }
        return issues;
    }

    // Historical findings remain visible. Only a demonstrably unresolved counter is
    // carried to an assignment, as a limitation: no future driving is assumed.
    public static List<DutyIssue> CurrentEffects(IEnumerable<DutyIssue> findings, IEnumerable<DutyInterval> source, DateTime departure, DutyRuleSet rules)
    {
        var timeline = MergeAdjacent(source);
        var result = new List<DutyIssue>();
        foreach (var finding in findings) {
            if (finding.Code.EndsWith("Anchor")) { result.Add(finding); continue; }
            var resetMinutes = finding.Code switch { "ContinuousDriving" => rules.BreakMinutes, "DailyRest" => rules.DailyRestMinutes, "WeeklyRest" => rules.WeeklyRestMinutes, _ => 0 };
            if (resetMinutes > 0 && timeline.Any(i => (finding.Code == "ContinuousDriving" ? i.Start >= finding.End : i.End >= finding.End) && i.End <= departure &&
                i.Kind is "BreakRest" or "Rest" or "Break" && (i.End-i.Start).TotalMinutes >= resetMinutes && (finding.Code == "ContinuousDriving" || i.Kind != "Break"))) continue;
            if (finding.Code == "ContinuousDriving" && timeline.Where(i => i.Start >= finding.End && i.End <= departure && i.Kind is "BreakRest" or "Rest" or "Break")
                .Where(i => (i.End-i.Start).TotalMinutes >= rules.SplitBreakMinimumMinutes).Sum(i => (i.End-i.Start).TotalMinutes) >= rules.BreakMinutes) continue;
            if (finding.Code == "DailyDriving" || finding.Code == "TwoWeekDriving") {
                var start = departure.AddDays(finding.Code == "DailyDriving" ? -1 : -14);
                var minutes = timeline.Where(i => i.Kind == "Driving" && Overlaps(i.Start, i.End, start, departure))
                    .Sum(i => ((i.End < departure ? i.End : departure) - (i.Start > start ? i.Start : start)).TotalMinutes);
                if (minutes <= (finding.Code == "DailyDriving" ? rules.DailyDrivingMinutes : rules.TwoWeekDrivingMinutes)) continue;
            }
            result.Add(finding with { Status = "Unable", Message = "Geçmiş bulgunun ilgili sürüş/dinlenme sayacına etkisi eldeki kayıtlarda henüz giderilmiş görünmüyor. " + finding.Message,
                Suggestion = "Güncel kart dosyasını yükleyin; seferin tamamının uygunluğu bu geçmişten kesinleştirilemez." });
        }
        return result.DistinctBy(i => i.Code).ToList();
    }
}
