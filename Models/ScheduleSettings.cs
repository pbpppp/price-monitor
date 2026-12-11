namespace PriceMonitor.Models;

public class ScheduleSettings
{
    public int Id { get; set; } = 1;
    public bool Enabled { get; set; }
    public int IntervalMinutes { get; set; } = 360;
    public DateTime? NextRunAt { get; set; }
    public DateTime? LastScheduledRunAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
