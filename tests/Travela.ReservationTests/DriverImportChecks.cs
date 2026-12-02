using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Travela.Api.DriverDuty;
using Travela.Models;

internal static class DriverImportChecks
{
    public static async Task Run()
    {
        var count = 0;
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); count++; }
        var t = new DateTime(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);
        CardInterval I(int start, int end, string kind = "BreakRest") => new(t.AddMinutes(start), t.AddMinutes(end), kind, true, false, 0);
        DriverActivity A(int start, int end, string kind = "BreakRest") => new() { Start = t.AddMinutes(start), End = t.AddMinutes(end), Kind = kind, Source = "DDD", CardInserted = true, CrewMode = false };
        Check(CardImport.NewIntervals([I(0, 60)], [A(0, 60)])!.Count == 0, "Tam tekrar çoğaltılmaz");
        Check(CardImport.NewIntervals([I(0, 120)], [A(0, 60)])!.Single().Start == t.AddMinutes(60), "Örtüşmede yalnız yeni kısım eklenir");
        Check(CardImport.NewIntervals([I(0, 120)], [A(30, 90)])!.Count == 2, "İç örtüşme iki kalan parçaya ayrılır");
        Check(CardImport.NewIntervals([I(0, 120)], [A(0, 60), A(60, 120)])!.Count == 0, "Farklı kayıt sınırları aynı süreyi çoğaltmaz");
        Check(CardImport.NewIntervals([I(60, 120)], [A(0, 60)])!.Count == 1, "Bitişik süre eklenir");
        Check(CardImport.NewIntervals([I(0, 60, "Driving")], [A(0, 60)]) == null, "Çelişen faaliyet tüm aktarımı reddeder");
        Check(CardImport.NewIntervals([I(0, 60) with { Crew = true }], [A(0, 60)]) == null, "Çok şoför işareti çelişkisi gizlenmez");
        var parser = new TachographParser(new ConfigurationBuilder().Build(), new TestEnvironment());
        var bytes = File.ReadAllBytes("tools/tachograph-bridge/testdata/spec-g1.ddd");
        var parsed = await parser.Parse(bytes, t.AddDays(5), default);
        Check(parsed.Intervals.Count > 100 && parsed.SignatureStatus == "NotVerified", "Gerçek ikili ayrıştırıcı süreç sınırından çalışır; bu örnek sentetiktir");
        Check(parsed.Intervals.Any(i => i.Raw == 0 && i.Kind == "BreakRest"), "00 00 gece yarısı kaydı korunur");
        Check(parsed.Intervals.All(i => i.End <= parsed.Cutoff), "Açık son faaliyet bitmiş gibi uzatılmaz");
        Check(parsed.Cutoff.Kind == DateTimeKind.Utc, "UTC sınırı korunur");
        foreach (var input in new[] { bytes[..20], "{\"activities\":[]}"u8.ToArray(), new byte[] { 0x76, 1, 0, 0, 0 } }) {
            var rejected = false; try { await parser.Parse(input, t.AddDays(5), default); } catch (CardParseException) { rejected = true; }
            Check(rejected, "Kesilmiş, JSON veya araç ünitesi reddedilir");
        }
        var unsupported = bytes.ToArray(); unsupported[2] = 2;
        try { await parser.Parse(unsupported, t.AddDays(5), default); throw new Exception("Yeni nesil kabul edildi"); }
        catch (CardParseException) { count++; }
        var real = Environment.GetEnvironmentVariable("TRAVELA_REAL_DRIVER_DDD");
        if (!string.IsNullOrWhiteSpace(real)) {
            _ = await parser.Parse(await File.ReadAllBytesAsync(real), DateTime.UtcNow, default);
            Console.WriteLine("External real driver card: parsed successfully (no personal data logged).");
        } else Console.WriteLine("NOT VERIFIED: original hardware driver-card acceptance; set TRAVELA_REAL_DRIVER_DDD. Binary spec fixtures do not replace this check.");
        Console.WriteLine($"DDD import: {count} checks passed.");
    }
    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = Path.GetFullPath("backend");
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
