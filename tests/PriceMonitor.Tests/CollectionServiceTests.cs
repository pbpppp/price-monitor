using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PriceMonitor.Data;
using PriceMonitor.Models;
using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class CollectionServiceTests
{
    private string _tempDir = null!;
    private string _dbPath = null!;
    private string _logPath = null!;
    private string _imagesDir = null!;
    private AppDbContext _db = null!;

    [SetUp]
    public void SetUp()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pricemonitor-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "test.db");
        _logPath = Path.Combine(_tempDir, "logs", "collection.log");
        _imagesDir = Path.Combine(_tempDir, "wwwroot", "uploads", "products");
        _db = CreateContext();
        _db.Database.EnsureCreated();
        DbSeeder.EnsureStores(_db);
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;
        return new AppDbContext(options);
    }

    private static PriceFetcher CreateFetcher(HttpMessageHandler handler)
    {
        var parsers = new IStorePriceParser[]
        {
            new UralInteriorPriceParser(),
            new FirstStroyCenterPriceParser(),
            new TskGroupPriceParser()
        };
        return new PriceFetcher(new HttpClient(handler), parsers, NullLogger<PriceFetcher>.Instance);
    }

    private PriceCollectionService CreateService(HttpMessageHandler handler, AppDbContext? db = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Collection:UralInteriorParallelRequests"] = "3",
                ["Collection:DefaultStoreParallelRequests"] = "3",
                ["Collection:RequestTimeoutSeconds"] = "10"
            })
            .Build();
        var fileLogger = new CollectionFileLogger(_logPath, NullLogger<CollectionFileLogger>.Instance);
        return new PriceCollectionService(
            db ?? _db,
            CreateFetcher(handler),
            fileLogger,
            new CollectionLock(),
            new ProductImageStorage(_imagesDir),
            configuration,
            NullLogger<PriceCollectionService>.Instance);
    }

    private Product AddProduct(params (string StoreCode, string Url)[] links)
    {
        var stores = _db.Stores.ToDictionary(s => s.Code, s => s.Id);
        var product = new Product
        {
            Name = "Тестовый товар",
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };
        foreach (var (storeCode, url) in links)
        {
            product.Links.Add(new ProductLink { StoreId = stores[storeCode], Url = url });
        }

        _db.Products.Add(product);
        _db.SaveChanges();
        return product;
    }

    private static HttpResponseMessage Html(string html) =>
        new(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };

    private static HttpResponseMessage Status(HttpStatusCode code) => new(code);

    private static HttpResponseMessage Image(byte[] bytes, string contentType = "image/png")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_responder(request));
        }
    }

    [Test]
    public async Task RunAsync_SavesPricesHistoryAndLogs()
    {
        AddProduct(
            (DbSeeder.UralInteriorCode, "https://uralint.ru/p/1"),
            (DbSeeder.FirstStroyCenterCode, "https://1-sc.ru/p/1"),
            (DbSeeder.TskGroupCode, "https://etsk.ru/p/1"));

        var responses = new Dictionary<string, HttpResponseMessage>
        {
            ["https://uralint.ru/p/1"] = Html(TestFixtures.Load("uralint.html")),
            ["https://1-sc.ru/p/1"] = Html(TestFixtures.Load("first-sc-kg.html")),
            ["https://etsk.ru/p/1"] = Html(TestFixtures.Load("etsk.html"))
        };
        var service = CreateService(new StubHandler(req => responses[req.RequestUri!.AbsoluteUri]));

        var run = await service.RunAsync(CollectionTriggers.Manual);

        Assert.That(run.Id, Is.GreaterThan(0));
        Assert.That(run.Status, Is.EqualTo(CollectionStatuses.Success));
        Assert.That(run.TotalCount, Is.EqualTo(3));
        Assert.That(run.SuccessCount, Is.EqualTo(3));
        Assert.That(run.ErrorCount, Is.Zero);
        Assert.That(run.StartedAt, Is.EqualTo(DateTime.Now).Within(TimeSpan.FromSeconds(10)));
        Assert.That(run.FinishedAt, Is.Not.Null);

        var prices = await _db.PriceRecords.OrderBy(p => p.Id).ToListAsync();
        Assert.That(prices, Has.Count.EqualTo(3));
        Assert.That(prices.Select(p => p.Price), Is.EquivalentTo(new[] { 1164m, 587.10m, 587m }));
        Assert.That(prices.All(p => p.Currency == "RUB"), Is.True);
        Assert.That(prices.All(p => p.CollectionRunId == run.Id), Is.True);

        var entries = await _db.CollectionLogEntries.OrderBy(e => e.Id).ToListAsync();
        Assert.That(entries, Has.Count.EqualTo(3));
        Assert.That(entries.All(e => e.Status == "OK"), Is.True);
        Assert.That(entries.All(e => e.Price.HasValue), Is.True);

        var log = File.ReadAllText(_logPath);
        Assert.That(log, Does.Contain($"[INFO] Запуск #{run.Id} начат (Вручную). Ссылок: 3."));
        Assert.That(log, Does.Contain("[OK] Товар «Тестовый товар» / УралИнтерьер: 1"));
        Assert.That(log, Does.Contain("587,10 ₽"));
        Assert.That(log, Does.Contain($"[INFO] Запуск #{run.Id} завершён: успешно 3 из 3, ошибок 0"));
    }

    [Test]
    public async Task RunAsync_PartialFailures_LogsErrorsAndKeepsSuccessfulPrices()
    {
        AddProduct(
            (DbSeeder.UralInteriorCode, "https://uralint.ru/p/404"),
            (DbSeeder.FirstStroyCenterCode, "https://1-sc.ru/p/no-price"),
            (DbSeeder.TskGroupCode, "https://etsk.ru/p/ok"));

        var service = CreateService(new StubHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://uralint.ru/p/404" => Status(HttpStatusCode.NotFound),
            "https://1-sc.ru/p/no-price" => Html(TestFixtures.Load("no-price.html")),
            "https://etsk.ru/p/ok" => Html(TestFixtures.Load("etsk.html")),
            _ => Status(HttpStatusCode.InternalServerError)
        }));

        var run = await service.RunAsync(CollectionTriggers.Manual);

        Assert.That(run.Status, Is.EqualTo(CollectionStatuses.CompletedWithErrors));
        Assert.That(run.TotalCount, Is.EqualTo(3));
        Assert.That(run.SuccessCount, Is.EqualTo(1));
        Assert.That(run.ErrorCount, Is.EqualTo(2));

        var prices = await _db.PriceRecords.ToListAsync();
        Assert.That(prices, Has.Count.EqualTo(1));
        Assert.That(prices[0].Price, Is.EqualTo(587m));
        Assert.That(prices[0].StoreId, Is.EqualTo(_db.Stores.Single(s => s.Code == DbSeeder.TskGroupCode).Id));

        var entries = await _db.CollectionLogEntries.OrderBy(e => e.Id).ToListAsync();
        Assert.That(entries, Has.Count.EqualTo(3));
        Assert.That(entries.Count(e => e.Status == "ERROR"), Is.EqualTo(2));
        Assert.That(entries.Single(e => e.Url == "https://uralint.ru/p/404").ErrorMessage, Is.EqualTo("Магазин вернул HTTP 404"));
        Assert.That(entries.Single(e => e.Url == "https://1-sc.ru/p/no-price").ErrorMessage, Is.EqualTo("Не удалось найти цену на странице"));

        var log = File.ReadAllText(_logPath);
        Assert.That(log, Does.Contain("[ERROR]"));
        Assert.That(log, Does.Contain("Магазин вернул HTTP 404"));
        Assert.That(log, Does.Contain("Не удалось найти цену на странице"));
        Assert.That(log, Does.Contain("успешно 1 из 3, ошибок 2"));
    }

    [Test]
    public async Task RunAsync_AllFailures_SetsFailedStatus()
    {
        AddProduct(
            (DbSeeder.UralInteriorCode, "https://uralint.ru/p/500"),
            (DbSeeder.TskGroupCode, "https://etsk.ru/p/500"));

        var service = CreateService(new StubHandler(_ => Status(HttpStatusCode.InternalServerError)));

        var run = await service.RunAsync(CollectionTriggers.Schedule);

        Assert.That(run.Status, Is.EqualTo(CollectionStatuses.Failed));
        Assert.That(run.TotalCount, Is.EqualTo(2));
        Assert.That(run.SuccessCount, Is.Zero);
        Assert.That(run.ErrorCount, Is.EqualTo(2));
        Assert.That(await _db.PriceRecords.CountAsync(), Is.Zero);
        Assert.That(File.ReadAllText(_logPath), Does.Contain("начат (По расписанию)"));
    }

    [Test]
    public async Task RunAsync_WithoutProducts_CompletesWithZeroCounts()
    {
        var service = CreateService(new StubHandler(_ => Status(HttpStatusCode.OK)));

        var run = await service.RunAsync(CollectionTriggers.Manual);

        Assert.That(run.Status, Is.EqualTo(CollectionStatuses.Success));
        Assert.That(run.TotalCount, Is.Zero);
        Assert.That(run.SuccessCount, Is.Zero);
        Assert.That(run.ErrorCount, Is.Zero);
        Assert.That(File.ReadAllText(_logPath), Does.Contain("Ссылок: 0."));
    }

    [Test]
    public async Task RunAsync_ConcurrentCalls_AreSerializedByLock()
    {
        AddProduct(
            (DbSeeder.UralInteriorCode, "https://uralint.ru/p/1"),
            (DbSeeder.FirstStroyCenterCode, "https://1-sc.ru/p/1"),
            (DbSeeder.TskGroupCode, "https://etsk.ru/p/1"));

        var service = CreateService(new StubHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://uralint.ru/p/1" => Html(TestFixtures.Load("uralint.html")),
            "https://1-sc.ru/p/1" => Html(TestFixtures.Load("first-sc-kg.html")),
            "https://etsk.ru/p/1" => Html(TestFixtures.Load("etsk.html")),
            _ => Status(HttpStatusCode.NotFound)
        }));

        var runs = await Task.WhenAll(
            service.RunAsync(CollectionTriggers.Manual),
            service.RunAsync(CollectionTriggers.Schedule));

        Assert.That(runs.Select(r => r.Id).Distinct().Count(), Is.EqualTo(2));
        Assert.That(runs.All(r => r.Status == CollectionStatuses.Success), Is.True);
        Assert.That(await _db.CollectionRuns.CountAsync(), Is.EqualTo(2));
        Assert.That(await _db.PriceRecords.CountAsync(), Is.EqualTo(6));
    }

    [Test]
    public async Task RunQueuedAsync_ProcessesQueuedRunAndIsIdempotent()
    {
        AddProduct(
            (DbSeeder.UralInteriorCode, "https://uralint.ru/p/1"),
            (DbSeeder.FirstStroyCenterCode, "https://1-sc.ru/p/1"),
            (DbSeeder.TskGroupCode, "https://etsk.ru/p/1"));

        var run = new CollectionRun
        {
            StartedAt = DateTime.Now,
            Trigger = CollectionTriggers.Manual,
            Status = CollectionStatuses.Queued,
            TotalCount = 3
        };
        _db.CollectionRuns.Add(run);
        _db.SaveChanges();

        var service = CreateService(new StubHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://uralint.ru/p/1" => Html(TestFixtures.Load("uralint.html")),
            "https://1-sc.ru/p/1" => Html(TestFixtures.Load("first-sc-kg.html")),
            "https://etsk.ru/p/1" => Html(TestFixtures.Load("etsk.html")),
            _ => Status(HttpStatusCode.NotFound)
        }));

        var completed = await service.RunQueuedAsync(run.Id);

        Assert.That(completed, Is.Not.Null);
        Assert.That(completed!.Status, Is.EqualTo(CollectionStatuses.Success));
        Assert.That(completed.SuccessCount, Is.EqualTo(3));
        Assert.That(completed.ErrorCount, Is.Zero);
        Assert.That(await _db.CollectionLogEntries.CountAsync(), Is.EqualTo(3));
        Assert.That(await _db.PriceRecords.CountAsync(), Is.EqualTo(3));

        var repeated = await service.RunQueuedAsync(run.Id);
        Assert.That(repeated!.Status, Is.EqualTo(CollectionStatuses.Success));
        Assert.That(await _db.CollectionLogEntries.CountAsync(), Is.EqualTo(3));
        Assert.That(await _db.PriceRecords.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public void RecoverInterruptedRuns_MarksQueuedAndRunningRunsAsFailed()
    {
        var now = DateTime.Now;
        var running = new CollectionRun { StartedAt = now, Status = CollectionStatuses.Running, Trigger = CollectionTriggers.Manual, TotalCount = 4, SuccessCount = 1 };
        var queued = new CollectionRun { StartedAt = now, Status = CollectionStatuses.Queued, Trigger = CollectionTriggers.Manual, TotalCount = 4 };
        var done = new CollectionRun { StartedAt = now, FinishedAt = now, Status = CollectionStatuses.Success, Trigger = CollectionTriggers.Schedule, TotalCount = 4, SuccessCount = 4 };
        _db.CollectionRuns.AddRange(running, queued, done);
        _db.SaveChanges();

        var recovered = DbSeeder.RecoverInterruptedRuns(_db);

        Assert.That(recovered, Is.EqualTo(2));
        _db.ChangeTracker.Clear();
        var runs = _db.CollectionRuns.OrderBy(r => r.Id).ToList();
        Assert.That(runs.Single(r => r.Id == running.Id).Status, Is.EqualTo(CollectionStatuses.Failed));
        Assert.That(runs.Single(r => r.Id == running.Id).FinishedAt, Is.Not.Null);
        Assert.That(runs.Single(r => r.Id == queued.Id).Status, Is.EqualTo(CollectionStatuses.Failed));
        Assert.That(runs.Single(r => r.Id == done.Id).Status, Is.EqualTo(CollectionStatuses.Success));
    }

    [Test]
    public async Task RunAsync_DownloadsAndSavesProductImage()
    {
        var product = AddProduct(
            (DbSeeder.FirstStroyCenterCode, "https://1-sc.ru/p/img"),
            (DbSeeder.TskGroupCode, "https://etsk.ru/p/1"));
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9Zp9sAAAAASUVORK5CYII=");

        var service = CreateService(new StubHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://1-sc.ru/p/img" => Html(TestFixtures.Load("first-sc-sht.html")),
            "https://1-sc.ru/system/product_images/123/original/1.png" => Image(png),
            "https://etsk.ru/p/1" => Html(TestFixtures.Load("etsk.html")),
            _ => Status(HttpStatusCode.NotFound)
        }));

        var run = await service.RunAsync(CollectionTriggers.Manual);

        Assert.That(run.Status, Is.EqualTo(CollectionStatuses.Success));
        Assert.That(run.SuccessCount, Is.EqualTo(2));

        _db.ChangeTracker.Clear();
        var saved = await _db.Products.SingleAsync(p => p.Id == product.Id);
        Assert.That(saved.ImageSourceUrl, Is.EqualTo("https://1-sc.ru/system/product_images/123/original/1.png"));
        Assert.That(saved.ImagePath, Does.StartWith($"/uploads/products/product-{product.Id}.png"));
        var files = Directory.GetFiles(_imagesDir);
        Assert.That(files, Has.Length.EqualTo(1));
        Assert.That(File.ReadAllBytes(files[0]), Is.EqualTo(png));
    }

    [Test]
    public async Task RunAsync_RetriesTransientErrorOnce()
    {
        AddProduct((DbSeeder.TskGroupCode, "https://etsk.ru/p/retry"));
        var calls = 0;
        var service = CreateService(new StubHandler(_ =>
        {
            calls++;
            return calls == 1 ? Status(HttpStatusCode.InternalServerError) : Html(TestFixtures.Load("etsk.html"));
        }));

        var run = await service.RunAsync(CollectionTriggers.Manual);

        Assert.That(calls, Is.EqualTo(2));
        Assert.That(run.Status, Is.EqualTo(CollectionStatuses.Success));
        Assert.That(run.SuccessCount, Is.EqualTo(1));
        Assert.That(run.ErrorCount, Is.Zero);
        Assert.That((await _db.PriceRecords.SingleAsync()).Price, Is.EqualTo(587m));
    }

    [Test]
    public void FileLogger_WritesTimestampedLevelsAndCreatesDirectory()
    {
        var path = Path.Combine(_tempDir, "nested", "dir", "collection.log");
        var logger = new CollectionFileLogger(path, NullLogger<CollectionFileLogger>.Instance);

        logger.Info("Старт");
        logger.Success("Цена получена");
        logger.Error("Ошибка сети");

        Assert.That(File.Exists(path), Is.True);
        var lines = File.ReadAllLines(path);
        Assert.That(lines, Has.Length.EqualTo(3));
        Assert.That(lines[0], Does.Match(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \[INFO\] Старт$"));
        Assert.That(lines[1], Does.Contain("[OK] Цена получена"));
        Assert.That(lines[2], Does.Contain("[ERROR] Ошибка сети"));
    }
}
