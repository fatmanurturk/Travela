namespace Travela.Api.DriverDuty;

public record DutyPrecheckFinding(string Message, string? FullName, DateTime Start, DateTime End, string Category = "Data");
public record DutyPrecheckAction(string Message, int? StaffId = null);
public record DutyPrecheckResult(string Status, string Title, DateTime EvaluatedAt,
    List<DutyPrecheckFinding> Findings, DutyPrecheckAction? NextAction, string[] Checked, string Notice);

public static class DriverDutyPrecheck
{
    public static DutyPrecheckResult From(DutyResult result, DateTime departure, bool hasPlan = false)
    {
        var issues = result.Issues.Concat(result.Drivers.SelectMany(d => d.Issues))
            .OrderBy(i => i.Status == "NotSuitable" ? 0 : i.Code is "NoFile" or "FileProblem" ? 1 : i.Code == "Stale" ? 2 :
                i.Code is "AfterFile" or "DataGap" or "FileCoverage" ? 3 : Category(i.Code) == "DrivingRest" ? 4 : i.Code == "Signature" ? 5 : 6)
            .ThenBy(i => i.Start).ToList();
        var status = issues.Any(i => i.Status == "NotSuitable") ? "Blocked" : issues.Count > 0 ? "Missing" : "Clear";
        var title = status switch { "Blocked" => "Atama engeli bulundu", "Missing" => "Değerlendirme sınırlı", _ => "Kayıtlı bilgilerde engel bulunmadı" };
        var first = issues.FirstOrDefault();
        var action = first == null ? null : new DutyPrecheckAction(first.Suggestion,
            first.Code is "NoFile" or "FileProblem" or "Stale" or "DataGap" or "AfterFile" or "FileCoverage" ? first.StaffId : null);
        return new(status, title, result.EvaluatedAt,
            issues.Select(i => new DutyPrecheckFinding(i.Message, result.Drivers.FirstOrDefault(d => d.StaffId == i.StaffId)?.FullName,
                i.Start, i.End, Category(i.Code))).ToList(), action,
            ["Personelin firma, aktiflik ve görev bilgileri", "Diğer seferlerdeki atama çakışmaları", "İşlenmiş .DDD dosyalarının kapsamı, boşlukları ve güncelliği", "Kayıtlı sürüş/dinlenme bulguları ve ilgili sayaçlara etkileri"],
            "Kart dosyası geçmişi gösterir; sefer içi sürüş, mola ve dinlenme dağılımı değerlendirilmedi. Kalkış–varış süresi sürüş sayılmaz, süre bölüştürülmez ve dosya sonrası bilinmeyen süre dinlenme kabul edilmez. Kesin yasal uygunluk veya ekip onayı değildir. " + result.Notice);
    }
    private static string Category(string code) => code switch {
        "NoFile" or "FileProblem" or "Signature" => "File",
        "CrewConflict" or "Inactive" or "UnknownDriver" or "NoDriver" => "Assignment",
        "ContinuousDriving" or "DailyDriving" or "TwoWeekDriving" or "DailyRest" or "WeeklyRest" or "DailyRestAnchor" or "WeeklyRestAnchor" => "DrivingRest",
        "LegalCurrency" or "FutureScope" or "MultiDriver" or "CrewMode" or "RuleDate" => "Scope",
        _ => "Data"
    };
}
