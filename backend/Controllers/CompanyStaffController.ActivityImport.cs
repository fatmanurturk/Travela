using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Travela.Api.DriverDuty;
using Travela.Models;

namespace Travela.Api.Controllers;

public partial class CompanyStaffController
{
    [HttpPost("{id:int}/activities/import"), Authorize(Policy = "trip.update")]
    public IActionResult ImportActivities(int id) => StatusCode(410, new { message = "JSON aktarımı kapatıldı. Şoför kartı .DDD dosyası yükleyin." });

    [HttpGet("{id:int}/tachograph")]
    public async Task<IActionResult> Tachograph(int id, CancellationToken ct)
    {
        var company = await CompanyId(ct); if (company == null) return Forbid();
        if (!await db.CompanyStaff.AnyAsync(s => s.Id == id && s.CompanyId == company && s.Duty == "Driver", ct)) return NotFound();
        var binding = await db.DriverCardBindings.AsNoTracking().SingleOrDefaultAsync(b => b.StaffId == id && b.CompanyId == company, ct);
        var uploads = await db.TachographUploads.AsNoTracking().Where(u => u.StaffId == id && u.CompanyId == company)
            .OrderByDescending(u => u.UploadedAt).ThenByDescending(u => u.Id).Select(u => new {
                u.Id, u.UploadedAt, u.Status, u.Message, u.CardIdentity, u.HolderName, u.DataStart, u.Cutoff,
                u.DownloadedAt, u.SignatureStatus, u.ParserVersion, u.Sha256, u.Imported }).Take(30).ToListAsync(ct);
        var last = await db.TachographUploads.AsNoTracking().Where(u => u.StaffId == id && u.CompanyId == company && u.Status == "Processed")
            .OrderByDescending(u => u.Cutoff).Select(u => new { u.Id, u.CardIdentity, u.HolderName, u.DataStart, u.Cutoff, u.SignatureStatus }).FirstOrDefaultAsync(ct);
        var canUpload = (await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>().AuthorizeAsync(User, null, "trip.update")).Succeeded;
        return Ok(new { binding, uploads, canUpload, last,
            stale = last?.Cutoff == null || last.Cutoff < clock.GetUtcNow().UtcDateTime.AddMinutes(-DriverDutyRules.V1.FreshnessMinutes) });
    }

    [HttpPost("{id:int}/tachograph"), Authorize(Policy = "trip.update"), RequestSizeLimit(TachographParser.MaxBytes + 65536), RequestFormLimits(MultipartBodyLengthLimit = TachographParser.MaxBytes + 65536)]
    public async Task<IActionResult> UploadTachograph(int id, IFormFile file, [FromForm] string? confirmCard,
        [FromServices] TachographParser parser, CancellationToken ct)
    {
        var company = await CompanyId(ct); if (company == null) return Forbid();
        if (!await db.CompanyStaff.AnyAsync(s => s.Id == id && s.CompanyId == company && s.Duty == "Driver", ct)) return NotFound();
        if (file.Length is < 5 or > TachographParser.MaxBytes || !string.Equals(Path.GetExtension(file.FileName), ".ddd", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "En fazla 4 MB büyüklüğünde bir şoför kartı .DDD dosyası seçin." });
        using var memory = new MemoryStream();
        await using (var stream = file.OpenReadStream()) {
            var buffer = new byte[16384]; int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0) {
                if (memory.Length + read > TachographParser.MaxBytes) return BadRequest(new { message = "Dosya 4 MB sınırını aşıyor." });
                memory.Write(buffer, 0, read);
            }
        }
        var bytes = memory.ToArray(); var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var now = clock.GetUtcNow().UtcDateTime;
        ParsedCard? parsed = null; string? parseFailure = null;
        try { parsed = await parser.Parse(bytes, now, ct); }
        catch (CardParseException error) {
            if (error.Message == "ParserUnavailable") return StatusCode(503, new { message = "Dosya okuyucu henüz kurulmamış. Sistem yöneticisi .DDD okuyucu kurulumunu tamamlamalı." });
            parseFailure = error.Message;
        }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await DriverDutyService.LockCompany(db, company.Value, ct);
        if (!await db.CompanyStaff.AnyAsync(s => s.Id == id && s.CompanyId == company && s.Duty == "Driver", ct)) return NotFound();
        var prior = await db.TachographUploads.AsNoTracking().Where(u => u.CompanyId == company && u.StaffId == id && u.Sha256 == hash)
            .Select(u => new { u.Id, u.Status, u.Message }).SingleOrDefaultAsync(ct);
        if (prior != null) return Ok(new { status = "Duplicate", message = "Bu dosya daha önce yüklenmiş.", previousStatus = prior.Status, previousMessage = prior.Message });
        var user = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var upload = new TachographUpload { CompanyId = company.Value, StaffId = id, UploadedBy = user, UploadedAt = now,
            Sha256 = hash, Original = bytes, ParserVersion = TachographParser.Version };
        async Task<IActionResult> Rejected(string message, string status = "Rejected") {
            upload.Status = status; upload.Message = message; db.TachographUploads.Add(upload);
            db.DriverDutyAudits.Add(new DriverDutyAudit { CompanyId = company.Value, StaffId = id, UserId = user, At = now,
                Action = "DDDRejected", Reason = message, AfterJson = DriverDutyService.Serialize(new { hash, status }) });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Ok(new { status, message });
        }
        if (parsed == null) return await Rejected(parseFailure switch {
            "VehicleUnit" => "Bu dosya araç ünitesine ait. Şoför kartından alınan .DDD dosyasını yükleyin.",
            "UnsupportedGeneration" => "Bu kart nesli desteklenmiyor. Bu sürüm yalnızca birinci nesil şoför kartı dosyalarını okuyabilir.",
            "UnsupportedCard" => "Bu dosya desteklenen bir şoför kartına ait değil.",
            _ => "Dosya okunamadı. Karttan yeniden alınan dosyayı yükleyin." });
        upload.CardIdentity = parsed.CardIdentity; upload.HolderName = parsed.HolderName; upload.DownloadedAt = parsed.DownloadedAt;
        upload.DataStart = parsed.Intervals.Min(i => i.Start); upload.Cutoff = parsed.Cutoff;
        upload.ParsedJson = DriverDutyService.Serialize(parsed);
        var binding = await db.DriverCardBindings.SingleOrDefaultAsync(b => b.StaffId == id && b.CompanyId == company, ct);
        if (binding != null && binding.CardIdentity != parsed.CardIdentity ||
            await db.DriverCardBindings.AnyAsync(b => b.CompanyId == company && b.StaffId != id && b.CardIdentity == parsed.CardIdentity, ct))
            return await Rejected("Bu dosya başka bir şoföre ait.", "CardMismatch");
        if (binding == null && confirmCard != parsed.CardIdentity)
            return Ok(new { status = "NeedsLink", message = "Kartın seçili şoföre ait olduğunu belge üzerinden kontrol edip ilk kart bağlantısını onaylayın.",
                cardIdentity = parsed.CardIdentity, holderName = parsed.HolderName, sha256 = hash });
        var first = upload.DataStart.Value;
        var existing = await db.DriverActivities.AsNoTracking().Where(a => a.CompanyId == company && a.StaffId == id && a.Source == "DDD" && !a.Invalidated &&
            a.Start < parsed.Cutoff && a.End > first).ToListAsync(ct);
        var additions = CardImport.NewIntervals(parsed.Intervals, existing);
        if (additions == null) return await Rejected("Dosya önceki dosyalardaki faaliyetlerle çelişiyor. Kayıtlar değiştirilmedi; karttan yeniden dosya alın.", "Conflict");
        if (binding == null) {
            db.DriverCardBindings.Add(new DriverCardBinding { CompanyId = company.Value, StaffId = id, CardIdentity = parsed.CardIdentity,
                HolderName = parsed.HolderName, LinkedAt = now, LinkedBy = user });
            db.DriverDutyAudits.Add(new DriverDutyAudit { CompanyId = company.Value, StaffId = id, UserId = user, At = now,
                Action = "LinkCard", Reason = "Yönetici, dosyadan okunan kartın seçili şoföre ait olduğunu açıkça onayladı.", AfterJson = DriverDutyService.Serialize(new { parsed.CardIdentity, hash }) });
        }
        upload.Status = "Processed"; upload.Imported = additions.Count; upload.Message = "Dosya işlendi. Dijital imza doğrulanmadı.";
        db.TachographUploads.Add(upload);
        db.DriverActivities.AddRange(additions.Select(i => new DriverActivity { CompanyId = company.Value, StaffId = id,
            Start = i.Start, End = i.End, Kind = i.Kind, Source = "DDD", TachographUpload = upload,
            CardInserted = i.Inserted, CrewMode = i.Crew, Version = 1, UpdatedAt = now }));
        db.DriverDutyAudits.Add(new DriverDutyAudit { CompanyId = company.Value, StaffId = id, UserId = user, At = now,
            Action = "DDDImport", Reason = upload.Message, AfterJson = DriverDutyService.Serialize(new { hash, parsed.ParserVersion, parsed.Cutoff, imported = additions.Count }) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Ok(new { status = upload.Status, message = upload.Message, upload.DataStart, upload.Cutoff, upload.Imported });
    }
}
