using System.ComponentModel.DataAnnotations;

namespace Travela.DTOs;

public class DutyPrecheckInput
{
    public int? TripId { get; set; }
    public DateTimeOffset DepartureTime { get; set; }
    public DateTimeOffset ArrivalTime { get; set; }
    [Required, MaxLength(60)] public int[] Drivers { get; set; } = [];
}
