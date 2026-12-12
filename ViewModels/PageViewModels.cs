using PriceMonitor.Models;

namespace PriceMonitor.ViewModels;

public class StorePriceCell
{
    public Store Store { get; set; } = null!;
    public decimal? Price { get; set; }
    public DateTime? CollectedAt { get; set; }
    public bool IsMinimum { get; set; }
    public bool HasError { get; set; }
    public string? ErrorMessage { get; set; }
}

public class ProductComparisonViewModel
{
    public Product Product { get; set; } = null!;
    public List<StorePriceCell> Cells { get; set; } = new();
    public decimal? MinPrice { get; set; }
    public List<string> MinStoreNames { get; set; } = new();
    public DateTime? LastCollectedAt { get; set; }
    public bool HasPrices => MinPrice.HasValue;
}

public class DashboardViewModel
{
    public List<ProductComparisonViewModel> Products { get; set; } = new();
    public List<Store> Stores { get; set; } = new();
    public ScheduleSettings Schedule { get; set; } = new();
    public CollectionRun? LastRun { get; set; }
    public CollectionRun? ActiveRun { get; set; }
    public int TotalRuns { get; set; }
    public int TotalPriceRecords { get; set; }
    public bool HasOnlyDemoData { get; set; }
}

public class PriceHistoryPoint
{
    public DateTime At { get; set; }
    public decimal Price { get; set; }
}

public class StoreHistorySeries
{
    public Store Store { get; set; } = null!;
    public List<PriceHistoryPoint> Points { get; set; } = new();
}

public class LatestCheckViewModel
{
    public string StoreName { get; set; } = string.Empty;
    public string StoreCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public DateTime? CheckedAt { get; set; }
}

public class ProductDetailsViewModel
{
    public ProductComparisonViewModel Comparison { get; set; } = null!;
    public List<PriceRecord> History { get; set; } = new();
    public List<StoreHistorySeries> Series { get; set; } = new();
    public PriceRecord? OverallMinimum { get; set; }
    public List<string> OverallMinimumStores { get; set; } = new();
    public List<LatestCheckViewModel> LatestChecks { get; set; } = new();
}

public class SchedulePageViewModel
{
    public ScheduleSettings Settings { get; set; } = new();
    public List<CollectionRun> RecentScheduledRuns { get; set; } = new();
    public CollectionRun? LastRun { get; set; }
}

public class RunsPageViewModel
{
    public List<CollectionRun> Runs { get; set; } = new();
}

public class RunDetailsViewModel
{
    public CollectionRun Run { get; set; } = null!;
    public List<CollectionLogEntry> Entries { get; set; } = new();
}
