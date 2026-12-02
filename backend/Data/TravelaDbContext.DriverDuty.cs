using Microsoft.EntityFrameworkCore;
using Travela.Api.Models;
using Travela.Api.DriverDuty;
using Travela.Models;

namespace Travela.Data;

public partial class TravelaDbContext
{
    public DbSet<DriverActivity> DriverActivities => Set<DriverActivity>();
    public DbSet<DriverCoverage> DriverCoverages => Set<DriverCoverage>();
    public DbSet<DriverDutyAudit> DriverDutyAudits => Set<DriverDutyAudit>();
    public DbSet<TripDutyPlan> TripDutyPlans => Set<TripDutyPlan>();
    public DbSet<PlannedDriverActivity> PlannedDriverActivities => Set<PlannedDriverActivity>();
    public DbSet<TripVehicleMotion> TripVehicleMotions => Set<TripVehicleMotion>();
    public DbSet<DriverDutyEvaluation> DriverDutyEvaluations => Set<DriverDutyEvaluation>();
    public DbSet<TripDutyState> TripDutyStates => Set<TripDutyState>();
    public DbSet<DriverCardBinding> DriverCardBindings => Set<DriverCardBinding>();
    public DbSet<TachographUpload> TachographUploads => Set<TachographUpload>();

    private static void ConfigureDriverDuty(ModelBuilder model)
    {
        model.Entity<DriverActivity>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.Kind).HasMaxLength(20); e.Property(x => x.Source).HasMaxLength(16);
            e.Property(x => x.Notes).HasMaxLength(2000); e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.CompanyId, x.StaffId, x.Start, x.End });
            e.HasOne<CompanyStaff>().WithMany().HasForeignKey(x => new { x.StaffId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Bus>().WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.TachographUpload).WithMany().HasForeignKey(x => new { x.TachographUploadId, x.CompanyId, x.StaffId })
                .HasPrincipalKey(x => new { x.Id, x.CompanyId, x.StaffId }).OnDelete(DeleteBehavior.NoAction);
            e.ToTable(t => { t.HasCheckConstraint("CK_DriverActivities_Time", "[End] > [Start]");
                t.HasCheckConstraint("CK_DriverActivities_Kind", "([Source] IN ('Manual','FileImport') AND [Kind] IN ('Driving','OtherWork','Availability','Break','Rest') AND [TachographUploadId] IS NULL) OR ([Source]='DDD' AND [Kind] IN ('Driving','OtherWork','Availability','BreakRest','Unknown') AND [TachographUploadId] IS NOT NULL)"); });
        });
        model.Entity<DriverCardBinding>(e => {
            e.HasKey(x => x.StaffId); e.Property(x => x.CardIdentity).HasMaxLength(80); e.Property(x => x.HolderName).HasMaxLength(160);
            e.HasIndex(x => new { x.CompanyId, x.CardIdentity }).IsUnique();
            e.HasOne<CompanyStaff>().WithOne().HasForeignKey<DriverCardBinding>(x => new { x.StaffId, x.CompanyId })
                .HasPrincipalKey<CompanyStaff>(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.LinkedBy).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<TachographUpload>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.Sha256).HasMaxLength(64); e.Property(x => x.CardIdentity).HasMaxLength(80);
            e.Property(x => x.HolderName).HasMaxLength(160); e.Property(x => x.ParserVersion).HasMaxLength(80);
            e.Property(x => x.SignatureStatus).HasMaxLength(24); e.Property(x => x.Status).HasMaxLength(24); e.Property(x => x.Message).HasMaxLength(1000);
            e.HasIndex(x => new { x.CompanyId, x.StaffId, x.Sha256 }).IsUnique();
            e.HasOne<CompanyStaff>().WithMany().HasForeignKey(x => new { x.StaffId, x.CompanyId })
                .HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UploadedBy).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<DriverCoverage>(e => {
            e.HasKey(x => x.StaffId); e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<CompanyStaff>().WithOne().HasForeignKey<DriverCoverage>(x => new { x.StaffId, x.CompanyId }).HasPrincipalKey<CompanyStaff>(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.NoAction);
            e.ToTable(t => t.HasCheckConstraint("CK_DriverCoverages_Time", "[End] > [Start]"));
        });
        model.Entity<DriverDutyAudit>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.Action).HasMaxLength(40); e.Property(x => x.Reason).HasMaxLength(1000);
            e.HasIndex(x => new { x.CompanyId, x.StaffId, x.At }); e.HasIndex(x => new { x.TripId, x.At });
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<TripDutyPlan>(e => {
            e.HasKey(x => x.TripId); e.Property(x => x.Scope).HasMaxLength(24);
            e.HasOne<Trip>().WithOne().HasForeignKey<TripDutyPlan>(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<PlannedDriverActivity>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.Kind).HasMaxLength(20);
            e.HasIndex(x => new { x.CompanyId, x.StaffId, x.Start, x.End }); e.HasIndex(x => x.TripId);
            e.HasOne<TripDutyPlan>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<CompanyStaff>().WithMany().HasForeignKey(x => new { x.StaffId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.NoAction);
            e.ToTable(t => t.HasCheckConstraint("CK_PlannedDriverActivities_Value", "[End] > [Start] AND [Kind] IN ('Driving','OtherWork','Availability','Break','Rest')"));
        });
        model.Entity<TripVehicleMotion>(e => {
            e.HasKey(x => x.Id); e.HasIndex(x => new { x.TripId, x.Start });
            e.HasOne<TripDutyPlan>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
            e.ToTable(t => t.HasCheckConstraint("CK_TripVehicleMotions_Time", "[End] > [Start]"));
        });
        model.Entity<DriverDutyEvaluation>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.RuleVersion).HasMaxLength(80); e.Property(x => x.InputHash).HasMaxLength(64);
            e.HasIndex(x => new { x.CompanyId, x.TripId, x.At });
            e.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<TripDutyState>(e => {
            e.HasKey(x => x.TripId); e.Property(x => x.Status).HasMaxLength(24); e.Property(x => x.Warning).HasMaxLength(1000);
            e.HasIndex(x => new { x.CompanyId, x.Status });
            e.HasOne<Trip>().WithOne().HasForeignKey<TripDutyState>(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<DriverDutyEvaluation>().WithMany().HasForeignKey(x => x.EvaluationId).OnDelete(DeleteBehavior.NoAction);
        });
        var types = new[] { typeof(DriverActivity), typeof(DriverCoverage), typeof(DriverDutyAudit), typeof(TripDutyPlan), typeof(PlannedDriverActivity), typeof(TripVehicleMotion), typeof(DriverDutyEvaluation), typeof(TripDutyState), typeof(DriverCardBinding), typeof(TachographUpload) };
        foreach (var entity in model.Model.GetEntityTypes().Where(e => types.Contains(e.ClrType)))
            foreach (var property in entity.GetProperties().Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)))
                property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
    }

    private bool savingDuty;
    private List<object> DutyChangedEntities()
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries().Where(e => e.Entity is DriverDutyAudit or DriverDutyEvaluation or TachographUpload or DriverCardBinding ||
            e.Entity is DriverActivity activity && (activity.Source == "DDD" || e.State is EntityState.Modified or EntityState.Deleted && e.OriginalValues.GetValue<string>("Source") == "DDD")))
            if (entry.State is EntityState.Modified or EntityState.Deleted) throw new InvalidOperationException("Değişiklik ve değerlendirme geçmişi değiştirilemez.");
        return ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => e.Entity is DriverActivity or TachographUpload or DriverCardBinding or DriverCoverage or PlannedDriverActivity or TripVehicleMotion or TripDutyPlan or TripCrew or Travela.Models.CompanyStaff ||
                e.Entity is Trip && (e.State == EntityState.Added || new[] { "CompanyId", "DepartureTime", "ArrivalTime", "BusId", "Status" }.Any(p => e.Property(p).IsModified)))
            .Select(e => e.Entity).ToList();
    }

    private async Task<int> SaveWithDriverDuty(bool accept, CancellationToken ct)
    {
        if (savingDuty) return await base.SaveChangesAsync(accept, ct);
        var changed = DutyChangedEntities();
        if (changed.Count == 0) return await base.SaveChangesAsync(accept, ct);
        int[] Companies() => changed.Select(e => (int)Entry(e).Property("CompanyId").CurrentValue!).Where(id => id > 0).Distinct().Order().ToArray();
        // The company lock covers both input writes and verification; snapshots cannot race a write.
        await using var own = Database.CurrentTransaction == null ? await Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        savingDuty = true;
        try {
            foreach (var company in Companies()) await DriverDutyService.LockCompany(this, company, ct);
            var count = await base.SaveChangesAsync(true, ct);
            foreach (var company in Companies()) {
                await DriverDutyService.LockCompany(this, company, ct);
                await new DriverDutyService(this, TimeProvider.System).RefreshCompany(company, ct);
            }
            await base.SaveChangesAsync(accept, ct);
            if (own != null) await own.CommitAsync(ct);
            return count;
        } finally { savingDuty = false; }
    }
}
