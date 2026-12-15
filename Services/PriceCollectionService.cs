using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Models;

namespace PriceMonitor.Services;

public class PriceCollectionService
{
    private readonly AppDbContext _db;
    private readonly PriceFetcher _fetcher;
    private readonly CollectionFileLogger _fileLogger;
    private readonly CollectionLock _collectionLock;
    private readonly ProductImageStorage _imageStorage;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PriceCollectionService> _logger;

    public PriceCollectionService(
        AppDbContext db,
        PriceFetcher fetcher,
        CollectionFileLogger fileLogger,
        CollectionLock collectionLock,
        ProductImageStorage imageStorage,
        IConfiguration configuration,
        ILogger<PriceCollectionService> logger)
    {
        _db = db;
        _fetcher = fetcher;
        _fileLogger = fileLogger;
        _collectionLock = collectionLock;
        _imageStorage = imageStorage;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<CollectionRun> RunAsync(string trigger, CancellationToken cancellationToken = default)
    {
        await _collectionLock.Semaphore.WaitAsync(cancellationToken);
        try
        {
            var run = new CollectionRun
            {
                StartedAt = DateTime.Now,
                Trigger = trigger,
                Status = CollectionStatuses.Running
            };
            _db.CollectionRuns.Add(run);
            await _db.SaveChangesAsync(cancellationToken);
            return await ExecuteRunAsync(run, cancellationToken);
        }
        finally
        {
            _collectionLock.Semaphore.Release();
        }
    }

    public async Task<CollectionRun?> RunQueuedAsync(int runId, CancellationToken cancellationToken = default)
    {
        await _collectionLock.Semaphore.WaitAsync(cancellationToken);
        try
        {
            var run = await _db.CollectionRuns.FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
            if (run is null || run.Status != CollectionStatuses.Queued)
            {
                return run;
            }

            run.Status = CollectionStatuses.Running;
            await _db.SaveChangesAsync(CancellationToken.None);
            return await ExecuteRunAsync(run, cancellationToken);
        }
        finally
        {
            _collectionLock.Semaphore.Release();
        }
    }

    private async Task<CollectionRun> ExecuteRunAsync(CollectionRun run, CancellationToken cancellationToken)
    {
        var links = await _db.ProductLinks
            .Include(l => l.Product)
            .Include(l => l.Store)
            .OrderBy(l => l.ProductId)
            .ThenBy(l => l.StoreId)
            .ToListAsync(CancellationToken.None);

        run.TotalCount = links.Count;
        run.SuccessCount = 0;
        run.ErrorCount = 0;
        await _db.SaveChangesAsync(CancellationToken.None);

        _fileLogger.Info(
            $"Запуск #{run.Id} начат ({DisplayFormat.Trigger(run.Trigger)}). Ссылок: {links.Count}.");

        if (links.Count > 0)
        {
            // У каждого магазина свой лимит одновременных запросов: медленный сайт
            // не занимает слоты остальных магазинов.
            var defaultLimit = Math.Clamp(_configuration.GetValue<int?>("Collection:DefaultStoreParallelRequests") ?? 4, 1, 8);
            var limits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                [DbSeeder.UralInteriorCode] = Math.Clamp(_configuration.GetValue<int?>("Collection:UralInteriorParallelRequests") ?? 4, 1, 8),
                [DbSeeder.FirstStroyCenterCode] = defaultLimit,
                [DbSeeder.TskGroupCode] = defaultLimit
            };
            var gates = links
                .Select(link => link.Store.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    code => code,
                    code =>
                    {
                        var limit = limits.GetValueOrDefault(code, defaultLimit);
                        return new SemaphoreSlim(limit, limit);
                    },
                    StringComparer.OrdinalIgnoreCase);

            var results = Channel.CreateUnbounded<LinkCheckResult>(
                new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

            try
            {
                var imageClaims = new ConcurrentDictionary<int, byte>();
                var workers = links
                    .Select(link => CheckLinkAsync(link, gates[link.Store.Code], results.Writer, imageClaims, cancellationToken))
                    .ToArray();

                _ = Task.WhenAll(workers).ContinueWith(
                    _ => results.Writer.TryComplete(),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);

                await foreach (var result in results.Reader.ReadAllAsync(CancellationToken.None))
                {
                    await SaveResultAsync(run, result);
                }

                await Task.WhenAll(workers);
            }
            finally
            {
                foreach (var gate in gates.Values)
                {
                    gate.Dispose();
                }
            }
        }

        run.FinishedAt = DateTime.Now;
        run.Status = links.Count == 0 || run.ErrorCount == 0
            ? CollectionStatuses.Success
            : run.SuccessCount == 0
                ? CollectionStatuses.Failed
                : CollectionStatuses.CompletedWithErrors;

        await _db.SaveChangesAsync(CancellationToken.None);

        _fileLogger.Info(
            $"Запуск #{run.Id} завершён: успешно {run.SuccessCount} из {run.TotalCount}, ошибок {run.ErrorCount}, статус «{DisplayFormat.Status(run.Status)}».");

        return run;
    }

    private async Task CheckLinkAsync(
        ProductLink link,
        SemaphoreSlim gate,
        ChannelWriter<LinkCheckResult> writer,
        ConcurrentDictionary<int, byte> imageClaims,
        CancellationToken cancellationToken)
    {
        var stopwatch = new Stopwatch();
        LinkCheckResult result;

        try
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                stopwatch.Start();
                try
                {
                    var fetched = await FetchWithRetryAsync(link, cancellationToken);
                    stopwatch.Stop();
                    var priceDurationMs = (int)stopwatch.ElapsedMilliseconds;
                    var image = await TryDownloadImageAsync(link, fetched.ImageUrl, imageClaims, cancellationToken);
                    result = new LinkCheckResult(
                        link,
                        true,
                        fetched.Price,
                        null,
                        DateTime.Now,
                        priceDurationMs,
                        image?.Bytes,
                        image?.ContentType,
                        image is null ? null : fetched.ImageUrl);
                }
                catch (PriceFetchException ex)
                {
                    stopwatch.Stop();
                    result = new LinkCheckResult(
                        link, false, null, ex.Message, DateTime.Now, (int)stopwatch.ElapsedMilliseconds);
                }
                catch (PriceParseException ex)
                {
                    stopwatch.Stop();
                    result = new LinkCheckResult(
                        link, false, null, ex.Message, DateTime.Now, (int)stopwatch.ElapsedMilliseconds);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    stopwatch.Stop();
                    result = new LinkCheckResult(
                        link, false, null, "Сбор был отменён", DateTime.Now, (int)stopwatch.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    stopwatch.Stop();
                    _logger.LogError(ex, "Неожиданная ошибка при проверке ссылки {Url}", link.Url);
                    result = new LinkCheckResult(
                        link, false, null, "Внутренняя ошибка при обработке ссылки", DateTime.Now, (int)stopwatch.ElapsedMilliseconds);
                }
            }
            finally
            {
                gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            result = new LinkCheckResult(
                link, false, null, "Сбор был отменён", DateTime.Now, (int)stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Неожиданная ошибка при ожидании очереди для ссылки {Url}", link.Url);
            result = new LinkCheckResult(
                link, false, null, "Внутренняя ошибка при обработке ссылки", DateTime.Now, (int)stopwatch.ElapsedMilliseconds);
        }

        await writer.WriteAsync(result, CancellationToken.None);
    }

    private async Task<PriceFetchResult> FetchWithRetryAsync(ProductLink link, CancellationToken cancellationToken)
    {
        try
        {
            return await _fetcher.FetchAsync(link.Store.Code, link.Url, cancellationToken);
        }
        catch (PriceFetchException ex) when (ShouldRetry(ex))
        {
            _logger.LogWarning(
                "Повторная попытка загрузки после ошибки «{Message}»: {Url}",
                ex.Message,
                link.Url);
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            return await _fetcher.FetchAsync(link.Store.Code, link.Url, cancellationToken);
        }
    }

    private static bool ShouldRetry(PriceFetchException exception)
    {
        var message = exception.Message;
        return message.Contains("Ошибка подключения", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("ограничил доступ", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("HTTP 5", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<ProductImagePayload?> TryDownloadImageAsync(
        ProductLink link,
        string? imageUrl,
        ConcurrentDictionary<int, byte> imageClaims,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !string.IsNullOrWhiteSpace(link.Product.ImagePath) ||
            cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        if (!imageClaims.TryAdd(link.ProductId, 0))
        {
            return null;
        }

        try
        {
            return await _fetcher.FetchImageAsync(imageUrl, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogInformation(
                "Не удалось загрузить изображение товара «{Product}» ({Url}): {Message}",
                link.Product.Name,
                imageUrl,
                ex.Message);
            return null;
        }
    }

    private async Task SaveResultAsync(CollectionRun run, LinkCheckResult result)
    {
        var link = result.Link;
        _db.CollectionLogEntries.Add(new CollectionLogEntry
        {
            CollectionRunId = run.Id,
            ProductId = link.ProductId,
            StoreId = link.StoreId,
            ProductName = link.Product.Name,
            StoreName = link.Store.Name,
            Url = link.Url,
            Status = result.IsSuccess ? "OK" : "ERROR",
            Price = result.Price,
            ErrorMessage = result.ErrorMessage,
            CheckedAt = result.CheckedAt,
            DurationMs = result.DurationMs
        });

        if (result.IsSuccess && result.Price.HasValue)
        {
            run.SuccessCount++;
            _db.PriceRecords.Add(new PriceRecord
            {
                ProductId = link.ProductId,
                StoreId = link.StoreId,
                CollectionRunId = run.Id,
                Price = result.Price.Value,
                Currency = "RUB",
                CollectedAt = result.CheckedAt
            });
            _fileLogger.Success(
                $"Товар «{link.Product.Name}» / {link.Store.Name}: {DisplayFormat.Price(result.Price.Value)} ({result.DurationMs} мс).");

            if (result.ImageBytes is { Length: > 0 } &&
                !string.IsNullOrWhiteSpace(result.ImageSourceUrl))
            {
                var savedPath = _imageStorage.Save(link.ProductId, result.ImageBytes, result.ImageContentType);
                if (!string.IsNullOrWhiteSpace(savedPath))
                {
                    link.Product.ImagePath = savedPath;
                    link.Product.ImageSourceUrl = result.ImageSourceUrl;
                }
            }
        }
        else
        {
            run.ErrorCount++;
            _fileLogger.Error(
                $"Товар «{link.Product.Name}» / {link.Store.Name}: {result.ErrorMessage} ({link.Url}).");
        }

        await _db.SaveChangesAsync(CancellationToken.None);
    }

    private sealed record LinkCheckResult(
        ProductLink Link,
        bool IsSuccess,
        decimal? Price,
        string? ErrorMessage,
        DateTime CheckedAt,
        int DurationMs,
        byte[]? ImageBytes = null,
        string? ImageContentType = null,
        string? ImageSourceUrl = null);
}
