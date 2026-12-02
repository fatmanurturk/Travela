using Microsoft.EntityFrameworkCore;
using Travela.Data;

namespace Travela.Api.DriverDuty;

// Freshness can change while the file's own coverage/cutoff remains immutable.
public sealed class DriverDutyWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DriverDutyWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken)) {
            try {
                using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<TravelaDbContext>();
                var now = clock.GetUtcNow().UtcDateTime;
                var companies = await db.Trips.AsNoTracking().Where(t => t.ArrivalTime > now && (t.Status == "Scheduled" || t.Status == "InProgress"))
                    .Select(t => t.CompanyId).Distinct().OrderBy(x => x).ToListAsync(stoppingToken);
                foreach (var company in companies) {
                    await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, stoppingToken);
                    await DriverDutyService.LockCompany(db, company, stoppingToken);
                    await new DriverDutyService(db, clock).RefreshCompany(company, stoppingToken);
                    await db.SaveChangesAsync(stoppingToken); await tx.CommitAsync(stoppingToken); db.ChangeTracker.Clear();
                }
            } catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error) { log.LogError(error, "Şoför faaliyet güncelliği yeniden değerlendirilemedi; doğrulamada yeniden kontrol zorunludur."); }
        }
    }
}
