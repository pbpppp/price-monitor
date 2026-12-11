namespace PriceMonitor.Models;

public class PriceRecord
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public int CollectionRunId { get; set; }
    public CollectionRun CollectionRun { get; set; } = null!;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "RUB";
    public DateTime CollectedAt { get; set; }
}
