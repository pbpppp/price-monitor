using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Models;

namespace PriceMonitor.Services;

public class ScheduleWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ScheduleWorker> _logger;

    public ScheduleWorker(IServiceScopeFactory scopeFactory, ILogger<ScheduleWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(PollInterval, stoppingToken);
                await CheckScheduleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка в фоновом планировщике сбора цен");
            }
        }
    }

    internal async Task CheckScheduleAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var settings = await db.ScheduleSettings.FirstOrDefaultAsync(s => s.Id == 1, cancellationToken);
        if (settings is null || !settings.Enabled)
        {
            return;
        }

        var now = DateTime.Now;
        if (!settings.NextRunAt.HasValue)
        {
            settings.NextRunAt = now.AddMinutes(settings.IntervalMinutes);
            settings.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        if (settings.NextRunAt.Value > now)
        {
            return;
        }

        var collectionService = scope.ServiceProvider.GetRequiredService<PriceCollectionService>();
        await collectionService.RunAsync(CollectionTriggers.Schedule, cancellationToken);

        var finishedAt = DateTime.Now;
        settings = await db.ScheduleSettings.FirstOrDefaultAsync(s => s.Id == 1, cancellationToken);
        if (settings is not null)
        {
            settings.LastScheduledRunAt = finishedAt;
            settings.NextRunAt = settings.Enabled
                ? ScheduleCalculator.NextAfterRun(finishedAt, settings.IntervalMinutes)
                : null;
            settings.UpdatedAt = finishedAt;
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
