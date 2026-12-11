namespace PriceMonitor.Models;

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ImagePath { get; set; }
    public string? ImageSourceUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<ProductLink> Links { get; set; } = new List<ProductLink>();
    public ICollection<PriceRecord> PriceRecords { get; set; } = new List<PriceRecord>();
}
