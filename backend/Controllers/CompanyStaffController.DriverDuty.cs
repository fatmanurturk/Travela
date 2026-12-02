using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Travela.Api.DriverDuty;
using Travela.DTOs;
using Travela.Models;

namespace Travela.Api.Controllers;

public partial class CompanyStaffController
{
    [HttpGet("{id:int}/activities")]
    public async Task<IActionResult> Activities(int id, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? until, CancellationToken ct)
    {
        var company = await CompanyId(ct); if (company == null) return Forbid();
        if (!await db.CompanyStaff.AnyAsync(s => s.Id == id && s.CompanyId == company && s.Duty == "Driver", ct)) return NotFound();
        var start = from?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime.AddDays(-21); var end = until?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime;
        if (end <= start || end - start > TimeSpan.FromDays(366)) return BadRequest(new { message = "En fazla 366 günlük geçerli bir tarih aralığı seçin." });
        var activities = await db.DriverActivities.AsNoTracking().Where(a => a.CompanyId == company && a.StaffId == id && a.Start < end && a.End > start).OrderBy(a => a.Start).ToListAsync(ct);
        var coverage = await db.DriverCoverages.AsNoTracking().SingleOrDefaultAsync(c => c.StaffId == id && c.CompanyId == company, ct);
        var audit = await db.DriverDutyAudits.AsNoTracking().Where(a => a.CompanyId == company && a.StaffId == id && a.At >= start && a.At <= end).OrderByDescending(a => a.At).ThenByDescending(a => a.Id).ToListAsync(ct);
        // Audit is filtered by operation date; activity-specific history remains accessible below even for old records corrected today.
        var valid = activities.Where(a => !a.Invalidated).ToList();
        var gaps = DriverDutyEngine.Gaps(valid.Select(a => new DutyInterval(a.Start, a.End, a.Kind)), start, end).Select(g => new { start = DriverDutyService.Utc(g.Start), end = DriverDutyService.Utc(g.End) });
        return Ok(new { activities, coverage, audit, gaps, canEdit = false, notice = DriverDutyRules.Notice,
            dataStart = await db.DriverActivities.Where(a => a.CompanyId == company && a.StaffId == id && !a.Invalidated).MinAsync(a => (DateTime?)a.Start, ct),
            summary = valid.GroupBy(a => a.Kind).Select(g => new { kind = g.Key, minutes = g.Sum(a => ((a.End < end ? a.End : end) - (a.Start > start ? a.Start : start)).TotalMinutes) }) });
    }

    [HttpGet("{id:int}/activities/{activityId:long}/history")]
    public async Task<IActionResult> ActivityHistory(int id, long activityId, CancellationToken ct)
    {
        var company = await CompanyId(ct); if (company == null) return Forbid();
        if (!await db.DriverActivities.AnyAsync(a => a.Id == activityId && a.StaffId == id && a.CompanyId == company, ct)) return NotFound();
        return Ok(await db.DriverDutyAudits.AsNoTracking().Where(a => a.CompanyId == company && a.StaffId == id && a.ActivityId == activityId).OrderBy(a => a.Id).ToListAsync(ct));
    }


    [HttpPost("{id:int}/activities"), Authorize(Policy = "trip.update")]
    public IActionResult CreateActivity(int id) => ManualClosed();
    [HttpPut("{id:int}/activities/{activityId:long}"), Authorize(Policy = "trip.update")]
    public IActionResult CorrectActivity(int id, long activityId) => ManualClosed();
    [HttpPost("{id:int}/activities/{activityId:long}/invalidate"), Authorize(Policy = "trip.update")]
    public IActionResult InvalidateActivity(int id, long activityId) => ManualClosed();
    [HttpPut("{id:int}/activity-coverage"), Authorize(Policy = "trip.update")]
    public IActionResult DeclareCoverage(int id) => ManualClosed();
    private IActionResult ManualClosed() => StatusCode(410, new { message = "Elle faaliyet ve tamlık beyanı kapatıldı. Şoför kartı .DDD dosyası yükleyin." });
}
