namespace PriceMonitor.Models;

public class CollectionLogEntry
{
    public int Id { get; set; }
    public int CollectionRunId { get; set; }
    public CollectionRun CollectionRun { get; set; } = null!;
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public int? StoreId { get; set; }
    public Store? Store { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string StoreName { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Status { get; set; } = "OK";
    public decimal? Price { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CheckedAt { get; set; }
    public int DurationMs { get; set; }
}
