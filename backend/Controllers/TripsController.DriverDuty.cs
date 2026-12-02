using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Travela.Api.DriverDuty;
using Travela.Api.Models;
using Travela.DTOs;
using Travela.Models;

namespace Travela.Api.Controllers;

public partial class TripsController
{
    [HttpPost("driver-duty/precheck"), Authorize(Roles = "Company")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PrecheckDriverDuty(DutyPrecheckInput dto, CancellationToken ct)
    {
        var authorization = HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();
        var allowed = await authorization.AuthorizeAsync(User, null, dto.TripId.HasValue ? "trip.view" : "trip.create");
        if (!allowed.Succeeded) return Forbid();
        var user = await GetCurrentUserAsync(); if (user?.CompanyId == null) return Forbid();
        if (dto.DepartureTime == default || dto.ArrivalTime <= dto.DepartureTime ||
            dto.DepartureTime.UtcDateTime < DateTime.MinValue.AddDays(22) || dto.ArrivalTime.UtcDateTime > DateTime.MaxValue.AddDays(-15) ||
            dto.Drivers.Any(id => id <= 0) || dto.Drivers.Distinct().Count() != dto.Drivers.Length)
            return BadRequest(new { message = "Geçerli kalkış–varış saatleri ve tekrarsız şoför seçimi gereklidir." });
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await DriverDutyService.LockCompany(_context, user.CompanyId.Value, ct);
        var saved = dto.TripId.HasValue ? await _context.Trips.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == dto.TripId && t.CompanyId == user.CompanyId, ct) : null;
        if (dto.TripId.HasValue && saved == null) return NotFound();
        // Detached proposal: persisted trip times, crew, plans and evaluation history stay intact.
        var proposed = new Trip { Id = saved?.Id ?? 0, CompanyId = user.CompanyId.Value, BusId = saved?.BusId ?? 0,
            DepartureTime = dto.DepartureTime.UtcDateTime, ArrivalTime = dto.ArrivalTime.UtcDateTime, Status = saved?.Status ?? "Scheduled" };
        var (result, _) = await new DriverDutyService(_context, _clock).Assess(proposed, ct, dto.Drivers);
        var precheck = DriverDutyPrecheck.From(result, proposed.DepartureTime, false);
        await tx.CommitAsync(ct);
        return Ok(precheck);
    }

    [HttpGet("{id:int}/driver-duty"), Authorize(Roles = "Company", Policy = "trip.view")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetDriverDuty(int id, CancellationToken ct)
    {
        var user = await GetCurrentUserAsync(); if (user?.CompanyId == null) return Forbid();
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await DriverDutyService.LockCompany(_context, user.CompanyId.Value, ct);
        var trip = await _context.Trips.SingleOrDefaultAsync(t => t.Id == id && t.CompanyId == user.CompanyId, ct);
        if (trip == null) return NotFound();
        var service = new DriverDutyService(_context, _clock);
        var (evaluation, result, state) = await service.Evaluate(trip, ct);
        await _context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { evaluationId = evaluation.Id, result, precheck = DriverDutyPrecheck.From(result, trip.DepartureTime, false), state, trip.ChangeVersion,
            departureTime = DriverDutyService.Utc(trip.DepartureTime), arrivalTime = DriverDutyService.Utc(trip.ArrivalTime), canEdit = false });
    }

    [HttpGet("{id:int}/driver-duty/history"), Authorize(Roles = "Company", Policy = "trip.view")]
    public async Task<IActionResult> DutyHistory(int id, CancellationToken ct)
    {
        var user = await GetCurrentUserAsync(); if (user?.CompanyId == null) return Forbid();
        if (!await _context.Trips.AnyAsync(t => t.Id == id && t.CompanyId == user.CompanyId, ct)) return NotFound();
        return Ok(new {
            evaluations = await _context.DriverDutyEvaluations.AsNoTracking().Where(e => e.TripId == id && e.CompanyId == user.CompanyId).OrderByDescending(e => e.Id).ToListAsync(ct),
            audit = await _context.DriverDutyAudits.AsNoTracking().Where(e => e.TripId == id && e.CompanyId == user.CompanyId).OrderByDescending(e => e.Id).ToListAsync(ct) });
    }


    [HttpPut("{id:int}/driver-duty/plan"), Authorize(Roles = "Company", Policy = "trip.update")]
    public IActionResult SaveDutyPlan(int id) => StatusCode(410, new { message = "Elle faaliyet planlama kapatıldı. Kayıtlı .DDD dosyaları otomatik kullanılır." });
    [HttpPost("{id:int}/driver-duty/verify"), Authorize(Roles = "Company", Policy = "trip.update")]
    public IActionResult VerifyDuty(int id) => StatusCode(410, new { message = "Dosyaya dayalı ön kontrol seferin tamamını veya ekibi onaylamaz." });
}
