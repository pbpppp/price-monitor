using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Models;
using PriceMonitor.Services;
using PriceMonitor.ViewModels;

namespace PriceMonitor.Controllers;

public class CollectionController : Controller
{
    private readonly AppDbContext _db;
    private readonly CollectionQueue _queue;
    private readonly CollectionFileLogger _fileLogger;

    public CollectionController(
        AppDbContext db,
        CollectionQueue queue,
        CollectionFileLogger fileLogger)
    {
        _db = db;
        _queue = queue;
        _fileLogger = fileLogger;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunNow()
    {
        var linksCount = await _db.ProductLinks.CountAsync();
        if (linksCount == 0)
        {
            TempData["Info"] = "Сначала добавьте хотя бы один товар со ссылками на магазины.";
            return RedirectToAction("Index", "Products");
        }

        var activeRun = await _db.CollectionRuns
            .Where(r => r.Status == CollectionStatuses.Queued || r.Status == CollectionStatuses.Running)
            .OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync();

        if (activeRun is not null)
        {
            TempData["Info"] = "Сбор цен уже выполняется. Откройте страницу запуска, чтобы следить за ходом.";
            return RedirectToAction(nameof(Details), new { id = activeRun.Id });
        }

        try
        {
            var run = new CollectionRun
            {
                StartedAt = DateTime.Now,
                Trigger = CollectionTriggers.Manual,
                Status = CollectionStatuses.Queued,
                TotalCount = linksCount
            };
            _db.CollectionRuns.Add(run);
            await _db.SaveChangesAsync();
            await _queue.EnqueueAsync(run.Id);
            return RedirectToAction(nameof(Details), new { id = run.Id });
        }
        catch (Exception ex)
        {
            _fileLogger.Error($"Не удалось поставить сбор цен в очередь: {ex.Message}");
            TempData["Error"] = "Не удалось запустить сбор цен. Подробности записаны в журнал.";
            return RedirectToAction("Index", "Products");
        }
    }

    public async Task<IActionResult> Runs()
    {
        var runs = await _db.CollectionRuns
            .OrderByDescending(r => r.StartedAt)
            .ThenByDescending(r => r.Id)
            .ToListAsync();
        return View(new RunsPageViewModel { Runs = runs });
    }

    public async Task<IActionResult> Details(int id)
    {
        var run = await _db.CollectionRuns.FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }

        var entries = await _db.CollectionLogEntries
            .Include(e => e.Store)
            .Include(e => e.Product)
            .Where(e => e.CollectionRunId == id)
            .OrderBy(e => e.Id)
            .ToListAsync();

        return View(new RunDetailsViewModel { Run = run, Entries = entries });
    }
}
