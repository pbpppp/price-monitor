namespace PriceMonitor.Models;

public class Store
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    public ICollection<ProductLink> ProductLinks { get; set; } = new List<ProductLink>();
}
