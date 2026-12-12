using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Models;
using PriceMonitor.Services;
using PriceMonitor.ViewModels;

namespace PriceMonitor.Controllers;

public class ProductsController : Controller
{
    private readonly AppDbContext _db;

    public ProductsController(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var stores = await _db.Stores.OrderBy(s => s.SortOrder).ToListAsync();
        var products = await _db.Products
            .Include(p => p.Links)
            .OrderBy(p => p.Name)
            .ToListAsync();

        var latest = await LoadLatestAsync(products.Select(p => p.Id).ToList());
        var comparisons = products
            .Select(p => BuildComparison(p, stores, latest.LatestPrices, latest.LatestChecks))
            .ToList();

        var lastRun = await _db.CollectionRuns
            .OrderByDescending(r => r.StartedAt)
            .ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync();

        var activeRun = await _db.CollectionRuns
            .Where(r => r.Status == CollectionStatuses.Queued || r.Status == CollectionStatuses.Running)
            .OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync();

        var model = new DashboardViewModel
        {
            Products = comparisons,
            Stores = stores,
            Schedule = DbSeeder.GetScheduleSettings(_db),
            LastRun = lastRun,
            ActiveRun = activeRun,
            TotalRuns = await _db.CollectionRuns.CountAsync(),
            TotalPriceRecords = await _db.PriceRecords.CountAsync(),
            HasOnlyDemoData = lastRun is not null && !await _db.CollectionRuns.AnyAsync(r => r.Trigger != CollectionTriggers.Demo)
        };

        return View(model);
    }

    public async Task<IActionResult> Details(int id)
    {
        var product = await _db.Products
            .Include(p => p.Links)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        var stores = await _db.Stores.OrderBy(s => s.SortOrder).ToListAsync();
        var latest = await LoadLatestAsync(new List<int> { product.Id });
        var comparison = BuildComparison(product, stores, latest.LatestPrices, latest.LatestChecks);

        var history = await _db.PriceRecords
            .Include(r => r.Store)
            .Include(r => r.CollectionRun)
            .Where(r => r.ProductId == id)
            .OrderByDescending(r => r.CollectedAt)
            .ThenByDescending(r => r.Id)
            .ToListAsync();

        var series = stores.Select(store => new StoreHistorySeries
        {
            Store = store,
            Points = history
                .Where(r => r.StoreId == store.Id)
                .OrderBy(r => r.CollectedAt)
                .ThenBy(r => r.Id)
                .Select(r => new PriceHistoryPoint { At = r.CollectedAt, Price = r.Price })
                .ToList()
        }).ToList();

        var overallMinimum = history
            .OrderBy(r => r.Price)
            .ThenByDescending(r => r.CollectedAt)
            .FirstOrDefault();

        var overallMinimumStores = overallMinimum is null
            ? new List<string>()
            : history
                .Where(r => r.Price == overallMinimum.Price)
                .Select(r => r.Store.Name)
                .Distinct()
                .OrderBy(n => n)
                .ToList();

        var latestChecks = stores.Select(store =>
        {
            latest.LatestChecks.TryGetValue((product.Id, store.Id), out var entry);
            return new LatestCheckViewModel
            {
                StoreName = store.Name,
                StoreCode = store.Code,
                Status = entry?.Status ?? "Нет данных",
                ErrorMessage = entry?.ErrorMessage,
                CheckedAt = entry?.CheckedAt
            };
        }).ToList();

        var model = new ProductDetailsViewModel
        {
            Comparison = comparison,
            History = history,
            Series = series,
            OverallMinimum = overallMinimum,
            OverallMinimumStores = overallMinimumStores,
            LatestChecks = latestChecks
        };

        return View(model);
    }

    public async Task<IActionResult> Create()
    {
        var stores = await _db.Stores.OrderBy(s => s.SortOrder).ToListAsync();
        return View("Create", BuildForm(null, stores, null));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ProductFormViewModel form)
    {
        var stores = await _db.Stores.OrderBy(s => s.SortOrder).ToListAsync();
        NormalizeLinks(form, stores);
        ModelState.Clear();
        if (!TryValidateModel(form))
        {
            return View("Create", form);
        }

        var now = DateTime.Now;
        var product = new Product
        {
            Name = form.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(form.Description) ? null : form.Description.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var link in form.Links)
        {
            product.Links.Add(new ProductLink
            {
                StoreId = link.StoreId,
                Url = link.Url!.Trim()
            });
        }

        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        TempData["Success"] = "Товар добавлен. Теперь можно запустить сбор цен.";
        return RedirectToAction(nameof(Details), new { id = product.Id });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var product = await _db.Products
            .Include(p => p.Links)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        var stores = await _db.Stores.OrderBy(s => s.SortOrder).ToListAsync();
        return View("Edit", BuildForm(product, stores, product.Links.ToDictionary(l => l.StoreId, l => l.Url)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ProductFormViewModel form)
    {
        var product = await _db.Products
            .Include(p => p.Links)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        var stores = await _db.Stores.OrderBy(s => s.SortOrder).ToListAsync();
        form.Id = id;
        NormalizeLinks(form, stores);
        ModelState.Clear();
        if (!TryValidateModel(form))
        {
            return View("Edit", form);
        }

        product.Name = form.Name.Trim();
        product.Description = string.IsNullOrWhiteSpace(form.Description) ? null : form.Description.Trim();
        product.UpdatedAt = DateTime.Now;

        foreach (var input in form.Links)
        {
            var link = product.Links.FirstOrDefault(l => l.StoreId == input.StoreId);
            if (link is null)
            {
                product.Links.Add(new ProductLink { StoreId = input.StoreId, Url = input.Url!.Trim() });
            }
            else
            {
                link.Url = input.Url!.Trim();
            }
        }

        await _db.SaveChangesAsync();
        TempData["Success"] = "Изменения сохранены.";
        return RedirectToAction(nameof(Details), new { id = product.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        var name = product.Name;
        _db.Products.Remove(product);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Товар «{name}» удалён из списка.";
        return RedirectToAction(nameof(Index));
    }

    private static ProductFormViewModel BuildForm(
        Product? product,
        List<Store> stores,
        Dictionary<int, string>? urls)
    {
        return new ProductFormViewModel
        {
            Id = product?.Id,
            Name = product?.Name ?? string.Empty,
            Description = product?.Description,
            Links = stores.Select(store => new StoreLinkInput
            {
                StoreId = store.Id,
                StoreName = store.Name,
                StoreCode = store.Code,
                ExampleUrl = StoreUrlRules.ExampleUrl(store.Code),
                AllowedHosts = StoreUrlRules.AllowedHostsText(store.Code),
                Url = urls is not null && urls.TryGetValue(store.Id, out var url) ? url : string.Empty
            }).ToList()
        };
    }

    private void NormalizeLinks(ProductFormViewModel form, List<Store> stores)
    {
        var posted = form.Links ?? new List<StoreLinkInput>();
        var duplicated = posted
            .Where(l => stores.Any(s => s.Id == l.StoreId))
            .GroupBy(l => l.StoreId)
            .Where(g => g.Count() > 1)
            .Select(g => stores.First(s => s.Id == g.Key).Name)
            .ToList();

        foreach (var storeName in duplicated)
        {
            ModelState.AddModelError(nameof(form.Links), $"Для магазина «{storeName}» указано несколько ссылок.");
        }

        var unknown = posted.Any(l => stores.All(s => s.Id != l.StoreId));
        if (unknown)
        {
            ModelState.AddModelError(nameof(form.Links), "В форме указан неизвестный магазин.");
        }

        var urls = posted
            .Where(l => stores.Any(s => s.Id == l.StoreId))
            .GroupBy(l => l.StoreId)
            .ToDictionary(g => g.Key, g => g.First().Url);

        form.Links = stores.Select(store => new StoreLinkInput
        {
            StoreId = store.Id,
            StoreName = store.Name,
            StoreCode = store.Code,
            ExampleUrl = StoreUrlRules.ExampleUrl(store.Code),
            AllowedHosts = StoreUrlRules.AllowedHostsText(store.Code),
            Url = urls.TryGetValue(store.Id, out var url) ? url : null
        }).ToList();
    }

    private async Task<LatestData> LoadLatestAsync(List<int> productIds)
    {
        var prices = new Dictionary<(int, int), PriceRecord>();
        var checks = new Dictionary<(int, int), CollectionLogEntry>();

        if (productIds.Count == 0)
        {
            return new LatestData(prices, checks);
        }

        var priceRecords = await _db.PriceRecords
            .Where(r => productIds.Contains(r.ProductId))
            .OrderBy(r => r.CollectedAt)
            .ThenBy(r => r.Id)
            .ToListAsync();
        foreach (var record in priceRecords)
        {
            prices[(record.ProductId, record.StoreId)] = record;
        }

        var logEntries = await _db.CollectionLogEntries
            .Where(e => e.ProductId != null && productIds.Contains(e.ProductId.Value))
            .OrderBy(e => e.CheckedAt)
            .ThenBy(e => e.Id)
            .ToListAsync();
        foreach (var entry in logEntries)
        {
            if (entry.ProductId.HasValue && entry.StoreId.HasValue)
            {
                checks[(entry.ProductId.Value, entry.StoreId.Value)] = entry;
            }
        }

        return new LatestData(prices, checks);
    }

    private static ProductComparisonViewModel BuildComparison(
        Product product,
        List<Store> stores,
        Dictionary<(int, int), PriceRecord> latestPrices,
        Dictionary<(int, int), CollectionLogEntry> latestChecks)
    {
        var cells = stores.Select(store =>
        {
            latestPrices.TryGetValue((product.Id, store.Id), out var price);
            latestChecks.TryGetValue((product.Id, store.Id), out var check);
            var hasError = check is not null && check.Status == "ERROR" &&
                           (price is null || check.CheckedAt >= price.CollectedAt);
            return new StorePriceCell
            {
                Store = store,
                Price = price?.Price,
                CollectedAt = price?.CollectedAt,
                HasError = hasError,
                ErrorMessage = hasError ? check?.ErrorMessage : null
            };
        }).ToList();

        var minPrice = cells.Where(c => c.Price.HasValue).Select(c => c.Price).Min();
        var minNames = new List<string>();
        if (minPrice.HasValue)
        {
            foreach (var cell in cells)
            {
                cell.IsMinimum = cell.Price.HasValue && cell.Price.Value == minPrice.Value;
                if (cell.IsMinimum)
                {
                    minNames.Add(cell.Store.Name);
                }
            }
        }

        return new ProductComparisonViewModel
        {
            Product = product,
            Cells = cells,
            MinPrice = minPrice,
            MinStoreNames = minNames,
            LastCollectedAt = cells.Where(c => c.CollectedAt.HasValue).Select(c => c.CollectedAt).Max()
        };
    }

    private sealed record LatestData(
        Dictionary<(int, int), PriceRecord> LatestPrices,
        Dictionary<(int, int), CollectionLogEntry> LatestChecks);
}
