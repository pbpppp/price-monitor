using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Models;
using PriceMonitor.Services;
using PriceMonitor.ViewModels;

namespace PriceMonitor.Controllers;

public class ScheduleController : Controller
{
    private readonly AppDbContext _db;

    public ScheduleController(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        return View(await BuildPageAsync());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(bool enabled, int? intervalMinutes)
    {
        var settings = DbSeeder.GetScheduleSettings(_db);
        var interval = intervalMinutes ?? settings.IntervalMinutes;

        if (!ScheduleCalculator.IsValidInterval(interval))
        {
            ModelState.AddModelError(
                "IntervalMinutes",
                $"Интервал должен быть целым числом от {ScheduleCalculator.MinIntervalMinutes} до {ScheduleCalculator.MaxIntervalMinutes} минут (до 7 дней).");
        }

        if (!ModelState.IsValid)
        {
            ViewData["FormEnabled"] = enabled;
            ViewData["FormIntervalMinutes"] = interval;
            return View("Index", await BuildPageAsync());
        }

        ScheduleCalculator.ApplySettings(settings, enabled, interval, DateTime.Now);
        await _db.SaveChangesAsync();

        TempData["Success"] = enabled
            ? $"Расписание сохранено: автосбор каждые {DisplayFormat.Interval(interval)}."
            : "Автоматический сбор по расписанию выключен.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<SchedulePageViewModel> BuildPageAsync()
    {
        return new SchedulePageViewModel
        {
            Settings = DbSeeder.GetScheduleSettings(_db),
            RecentScheduledRuns = await _db.CollectionRuns
                .Where(r => r.Trigger == CollectionTriggers.Schedule)
                .OrderByDescending(r => r.StartedAt)
                .ThenByDescending(r => r.Id)
                .Take(5)
                .ToListAsync(),
            LastRun = await _db.CollectionRuns
                .OrderByDescending(r => r.StartedAt)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync()
        };
    }
}
