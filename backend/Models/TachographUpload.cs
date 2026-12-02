using System.Text.Json.Serialization;

namespace Travela.Models;

public class DriverCardBinding
{
    public int StaffId { get; set; }
    public int CompanyId { get; set; }
    public string CardIdentity { get; set; } = "";
    public string HolderName { get; set; } = "";
    public int LinkedBy { get; set; }
    public DateTime LinkedAt { get; set; }
}

// Private, append-only evidence. Never include the binary or parsed identity in public trip DTOs.
public class TachographUpload
{
    public long Id { get; set; }
    public int CompanyId { get; set; }
    public int StaffId { get; set; }
    public int UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; }
    public string Sha256 { get; set; } = "";
    public string? CardIdentity { get; set; }
    public string? HolderName { get; set; }
    public string ParserVersion { get; set; } = "";
    public string SignatureStatus { get; set; } = "NotVerified";
    public string Status { get; set; } = "Rejected";
    public string Message { get; set; } = "";
    public DateTime? DownloadedAt { get; set; }
    public DateTime? DataStart { get; set; }
    public DateTime? Cutoff { get; set; }
    public int Imported { get; set; }
    [JsonIgnore] public byte[] Original { get; set; } = [];
    [JsonIgnore] public string? ParsedJson { get; set; }
}
