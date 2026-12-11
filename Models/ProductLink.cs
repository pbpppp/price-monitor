namespace PriceMonitor.Models;

public class ProductLink
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public string Url { get; set; } = string.Empty;
}
