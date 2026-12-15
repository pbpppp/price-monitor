using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Models;

namespace PriceMonitor.Services;

public class CollectionBackgroundService : BackgroundService
{
    private readonly CollectionQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly CollectionFileLogger _fileLogger;
    private readonly ILogger<CollectionBackgroundService> _logger;

    public CollectionBackgroundService(
        CollectionQueue queue,
        IServiceScopeFactory scopeFactory,
        CollectionFileLogger fileLogger,
        ILogger<CollectionBackgroundService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _fileLogger = fileLogger;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var runId in _queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var collectionService = scope.ServiceProvider.GetRequiredService<PriceCollectionService>();
                    await collectionService.RunQueuedAsync(runId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    await MarkFailedAsync(runId, "Запуск прерван из-за остановки приложения");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка фонового сбора для запуска #{RunId}", runId);
                    _fileLogger.Error($"Не удалось выполнить запуск #{runId}: {ex.Message}");
                    await MarkFailedAsync(runId, ex.Message);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task MarkFailedAsync(int runId, string error)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = await db.CollectionRuns.FirstOrDefaultAsync(r => r.Id == runId);
            if (run is null || !DisplayFormat.IsActive(run.Status))
            {
                return;
            }

            run.Status = CollectionStatuses.Failed;
            run.FinishedAt = DateTime.Now;
            run.ErrorCount = Math.Max(run.ErrorCount, Math.Max(0, run.TotalCount - run.SuccessCount));
            await db.SaveChangesAsync();
            _fileLogger.Error($"Запуск #{runId} завершён с ошибкой: {error}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не удалось отметить запуск #{RunId} как ошибочный", runId);
        }
    }
}
