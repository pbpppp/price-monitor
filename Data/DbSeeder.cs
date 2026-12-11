using Microsoft.EntityFrameworkCore;
using PriceMonitor.Models;

namespace PriceMonitor.Data;

public static class DbSeeder
{
    public const string UralInteriorCode = "uralint";
    public const string FirstStroyCenterCode = "first-sc";
    public const string TskGroupCode = "etsk";

    public static readonly StoreSeed[] DefaultStores =
    {
        new(UralInteriorCode, "УралИнтерьер", "https://uralint.ru", 1),
        new(FirstStroyCenterCode, "Первый Стройцентр", "https://1-sc.ru", 2),
        new(TskGroupCode, "ТСК-групп", "https://etsk.ru", 3)
    };

    public static void EnsureStores(AppDbContext db)
    {
        var changed = false;
        foreach (var seed in DefaultStores)
        {
            if (db.Stores.Any(s => s.Code == seed.Code))
            {
                continue;
            }

            db.Stores.Add(new Store
            {
                Code = seed.Code,
                Name = seed.Name,
                BaseUrl = seed.BaseUrl,
                SortOrder = seed.SortOrder
            });
            changed = true;
        }

        if (!db.ScheduleSettings.Any(s => s.Id == 1))
        {
            db.ScheduleSettings.Add(new ScheduleSettings
            {
                Id = 1,
                Enabled = false,
                IntervalMinutes = 360,
                NextRunAt = null,
                UpdatedAt = DateTime.Now
            });
            changed = true;
        }

        if (changed)
        {
            db.SaveChanges();
        }
    }

    public static int RecoverInterruptedRuns(AppDbContext db)
    {
        var now = DateTime.Now;
        var staleRuns = db.CollectionRuns
            .Where(r => r.Status == CollectionStatuses.Queued || r.Status == CollectionStatuses.Running)
            .ToList();

        foreach (var run in staleRuns)
        {
            run.Status = CollectionStatuses.Failed;
            run.FinishedAt = now;
        }

        if (staleRuns.Count > 0)
        {
            db.SaveChanges();
        }

        return staleRuns.Count;
    }

    public static ScheduleSettings GetScheduleSettings(AppDbContext db)
    {
        var settings = db.ScheduleSettings.FirstOrDefault(s => s.Id == 1);
        if (settings is not null)
        {
            return settings;
        }

        settings = new ScheduleSettings
        {
            Id = 1,
            Enabled = false,
            IntervalMinutes = 360,
            NextRunAt = null,
            UpdatedAt = DateTime.Now
        };
        db.ScheduleSettings.Add(settings);
        db.SaveChanges();
        return settings;
    }
}

public record StoreSeed(string Code, string Name, string BaseUrl, int SortOrder);
