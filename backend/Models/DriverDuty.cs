namespace Travela.Models;

public class DriverActivity
{
    public long Id { get; set; }
    public int CompanyId { get; set; }
    public int StaffId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public string Kind { get; set; } = "Driving";
    public string Source { get; set; } = "Manual";
    public long? TachographUploadId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public TachographUpload? TachographUpload { get; set; }
    public bool? CardInserted { get; set; }
    public bool? CrewMode { get; set; }
    public int? TripId { get; set; }
    public int? BusId { get; set; }
    public string? Notes { get; set; }
    public bool Invalidated { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int Version { get; set; }
}

public class DriverCoverage
{
    public int StaffId { get; set; }
    public int CompanyId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public DateTime DeclaredAt { get; set; }
    public int DeclaredBy { get; set; }
    public int Version { get; set; }
}

// Append only snapshots: no endpoint accepts an audit or evaluation entity from the client.
public class DriverDutyAudit
{
    public long Id { get; set; }
    public int CompanyId { get; set; }
    public int? StaffId { get; set; }
    public int? TripId { get; set; }
    public long? ActivityId { get; set; }
    public int UserId { get; set; }
    public DateTime At { get; set; }
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
}

public class TripDutyPlan
{
    public int TripId { get; set; }
    public int CompanyId { get; set; }
    public string Scope { get; set; } = "Unknown";
    public bool UsesException { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class PlannedDriverActivity
{
    public long Id { get; set; }
    public int TripId { get; set; }
    public int CompanyId { get; set; }
    public int StaffId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public string Kind { get; set; } = "Driving";
}

public class TripVehicleMotion
{
    public long Id { get; set; }
    public int TripId { get; set; }
    public int CompanyId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool Moving { get; set; }
}

public class DriverDutyEvaluation
{
    public long Id { get; set; }
    public int CompanyId { get; set; }
    public int TripId { get; set; }
    public DateTime At { get; set; }
    public string RuleVersion { get; set; } = "";
    public string RulesJson { get; set; } = "";
    public string InputHash { get; set; } = "";
    public string ResultJson { get; set; } = "";
}

public class TripDutyState
{
    public int TripId { get; set; }
    public int CompanyId { get; set; }
    public long? EvaluationId { get; set; }
    public string Status { get; set; } = "Unable";
    public DateTime? VerifiedAt { get; set; }
    public int? VerifiedBy { get; set; }
    public string? Warning { get; set; }
    public DateTime UpdatedAt { get; set; }
}
