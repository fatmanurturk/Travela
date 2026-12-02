using System.Diagnostics;
using System.Text.Json;

namespace Travela.Api.DriverDuty;

public record CardInterval(DateTime Start, DateTime End, string Kind, bool Inserted, bool Crew, int Raw);
public record ParsedCard(string ParserVersion, string CardIdentity, string HolderName, DateTime? DownloadedAt,
    DateTime Cutoff, string SignatureStatus, List<CardInterval> Intervals);
public sealed class CardParseException(string reason) : Exception(reason);

public sealed class TachographParser(IConfiguration configuration, IWebHostEnvironment environment)
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public const string Version = "way-platform/95ca68093ad6+travela-g1-v1";
    public async Task<ParsedCard> Parse(byte[] bytes, DateTime now, CancellationToken ct)
    {
        if (bytes.Length < 5 || bytes.Length > MaxBytes) throw new CardParseException("Unreadable");
        if (bytes[0] == 0x76) throw new CardParseException("VehicleUnit");
        if (bytes[0] != 0 || bytes[1] != 2) throw new CardParseException("Unreadable");
        var path = configuration["DriverDuty:ParserPath"] ?? Path.Combine(environment.ContentRootPath, "tools", OperatingSystem.IsWindows() ? "tachograph-bridge.exe" : "tachograph-bridge");
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) throw new CardParseException("ParserUnavailable");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var process = new Process { StartInfo = new(path) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        var started = false;
        try {
            process.Start();
            started = true;
            // Drain both pipes concurrently with bounded output; input never appears in shell arguments/files.
            var stdout = ReadBounded(process.StandardOutput, 24 * 1024 * 1024, timeout.Token);
            var stderr = ReadBounded(process.StandardError, 4096, timeout.Token);
            await process.StandardInput.BaseStream.WriteAsync(bytes, timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            var output = await stdout; var error = (await stderr).Trim();
            if (process.ExitCode != 0) throw new CardParseException(error is "VehicleUnit" or "UnsupportedCard" or "UnsupportedGeneration" or "NoActivities" ? error : "Unreadable");
            var parsed = JsonSerializer.Deserialize<ParsedCard>(output, DriverDutyService.Json);
            if (parsed == null || parsed.ParserVersion != Version || parsed.SignatureStatus != "NotVerified" ||
                string.IsNullOrWhiteSpace(parsed.CardIdentity) || parsed.CardIdentity.Length > 80 || parsed.HolderName == null || parsed.HolderName.Length > 160 ||
                parsed.Intervals == null || parsed.Intervals.Count is < 1 or > 100000 || parsed.Cutoff > now || parsed.DownloadedAt > now ||
                parsed.Intervals.Any(i => i.End <= i.Start || i.End > parsed.Cutoff || i.Kind is not ("Driving" or "OtherWork" or "Availability" or "BreakRest" or "Unknown") || !i.Inserted && i.Kind != "Unknown"))
                throw new CardParseException("Unreadable");
            var sorted = parsed.Intervals.OrderBy(i => i.Start).ToList();
            if (sorted.Zip(sorted.Skip(1)).Any(p => p.First.End > p.Second.Start)) throw new CardParseException("Unreadable");
            return parsed with { Intervals = sorted };
        } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new CardParseException("Unreadable"); }
        catch (System.ComponentModel.Win32Exception) { throw new CardParseException("ParserUnavailable"); }
        catch (JsonException) { throw new CardParseException("Unreadable"); }
        catch (IOException) { throw new CardParseException("Unreadable"); }
        finally { if (started && !process.HasExited) process.Kill(entireProcessTree: true); }
    }
    private static async Task<string> ReadBounded(StreamReader reader, int limit, CancellationToken ct)
    {
        var builder = new System.Text.StringBuilder(); var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0) {
            if (builder.Length + read > limit) throw new CardParseException("Unreadable");
            builder.Append(buffer, 0, read);
        }
        return builder.ToString();
    }
}

public static class CardImport
{
    // Preserve old records. Deduplicate equal evidence even when interval boundaries differ.
    // A conflict rejects the entire incoming file; original source rows are never overwritten.
    public static List<CardInterval>? NewIntervals(IEnumerable<CardInterval> incoming, IEnumerable<Travela.Models.DriverActivity> existing)
    {
        var old = existing.ToList(); var result = new List<CardInterval>();
        foreach (var item in incoming) {
            var overlap = old.Where(a => DriverDutyEngine.Overlaps(a.Start, a.End, item.Start, item.End)).OrderBy(a => a.Start).ToList();
            if (overlap.Any(a => a.Kind != item.Kind || a.CardInserted != item.Inserted || a.CrewMode != item.Crew)) return null;
            var cursor = item.Start;
            foreach (var a in overlap) {
                if (a.Start > cursor) result.Add(item with { Start = cursor, End = a.Start });
                if (a.End > cursor) cursor = a.End;
            }
            if (cursor < item.End) result.Add(item with { Start = cursor });
        }
        return result;
    }
}
