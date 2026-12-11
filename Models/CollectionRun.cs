namespace PriceMonitor.Models;

public static class CollectionTriggers
{
    public const string Manual = "Manual";
    public const string Schedule = "Schedule";
    public const string Demo = "Demo";
}

public static class CollectionStatuses
{
    public const string Queued = "Queued";
    public const string Running = "Running";
    public const string Success = "Success";
    public const string CompletedWithErrors = "CompletedWithErrors";
    public const string Failed = "Failed";
}

public class CollectionRun
{
    public int Id { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string Trigger { get; set; } = CollectionTriggers.Manual;
    public string Status { get; set; } = CollectionStatuses.Running;
    public int TotalCount { get; set; }
    public int SuccessCount { get; set; }
    public int ErrorCount { get; set; }

    public ICollection<CollectionLogEntry> Entries { get; set; } = new List<CollectionLogEntry>();
    public ICollection<PriceRecord> PriceRecords { get; set; } = new List<PriceRecord>();
}
