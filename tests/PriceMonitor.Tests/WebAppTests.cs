using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PriceMonitor.Data;
using PriceMonitor.Models;
using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class WebAppTests
{
    private TestWebAppFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new TestWebAppFactory();
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
        _factory.Cleanup();
    }

    private sealed class TestWebAppFactory : WebApplicationFactory<Program>
    {
        public string TempDir { get; }
        public string DbPath { get; }
        public string LogPath { get; }

        public TestWebAppFactory()
        {
            TempDir = Path.Combine(Path.GetTempPath(), "pricemonitor-web", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(TempDir);
            DbPath = Path.Combine(TempDir, "test.db");
            LogPath = Path.Combine(TempDir, "logs", "collection.log");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={DbPath}",
                    ["Collection:LogPath"] = LogPath,
                    ["Collection:UralInteriorParallelRequests"] = "2",
                    ["Collection:DefaultStoreParallelRequests"] = "2",
                    ["Collection:RequestTimeoutSeconds"] = "5"
                });
            });
            builder.ConfigureTestServices(services =>
            {
                var worker = services.FirstOrDefault(d =>
                    d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType == typeof(CollectionBackgroundService));
                if (worker is not null)
                {
                    services.Remove(worker);
                }
            });
        }

        public void Cleanup()
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(TempDir, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static async Task<string> GetTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        if (!match.Success)
        {
            match = Regex.Match(html, @"value=""([^""]+)""[^>]*name=""__RequestVerificationToken""");
        }

        Assert.That(match.Success, Is.True, $"На странице {url} не найден маркер защиты от подделки запроса.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static List<Store> GetStores(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        DbSeeder.EnsureStores(db);
        return db.Stores.OrderBy(s => s.SortOrder).ToList();
    }

    private async Task<HttpResponseMessage> PostFormAsync(string url, IEnumerable<KeyValuePair<string, string>> fields)
    {
        return await _client.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    private static List<KeyValuePair<string, string>> BuildProductFields(
        string token,
        List<Store> stores,
        string name,
        string[] urls,
        string description = "Описание товара")
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", token),
            new("Name", name),
            new("Description", description)
        };

        for (var i = 0; i < stores.Count; i++)
        {
            fields.Add(new($"Links[{i}].StoreId", stores[i].Id.ToString()));
            fields.Add(new($"Links[{i}].Url", urls[i]));
        }

        return fields;
    }

    [Test]
    public async Task Dashboard_WithoutProducts_ShowsRussianEmptyState()
    {
        var response = await _client.GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("<html lang=\"ru\">"));
        Assert.That(html, Does.Contain("Сравнение цен"));
        Assert.That(html, Does.Contain("Пока нет товаров для сравнения"));
        Assert.That(html, Does.Contain("Добавить первый товар"));
    }

    [Test]
    public async Task CreateProduct_ValidForm_SavesLinksAndDisplaysFormattedComparison()
    {
        var stores = GetStores(_factory.Services);
        var urls = new[]
        {
            "https://uralint.ru/catalog/smesi/test/",
            "https://1-sc.ru/ekb/tovary/test",
            "https://etsk.ru/product/999999/"
        };
        var token = await GetTokenAsync(_client, "/Products/Create");

        var createResponse = await PostFormAsync(
            "/Products/Create",
            BuildProductFields(token, stores, "Тестовый товар для сравнения", urls));

        Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.Found));
        var location = createResponse.Headers.Location?.ToString() ?? string.Empty;
        var idMatch = Regex.Match(location, @"/Products/Details/(\d+)");
        Assert.That(idMatch.Success, Is.True, $"Неожиданный адрес перехода: {location}");
        var productId = int.Parse(idMatch.Groups[1].Value);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.Include(p => p.Links).SingleAsync(p => p.Id == productId);
            Assert.That(product.Name, Is.EqualTo("Тестовый товар для сравнения"));
            Assert.That(product.Links, Has.Count.EqualTo(3));
            Assert.That(product.Links.Select(l => l.Url), Is.EquivalentTo(urls));

            var run = new CollectionRun
            {
                StartedAt = new DateTime(2026, 12, 17, 19, 5, 0),
                FinishedAt = new DateTime(2026, 12, 17, 19, 5, 4),
                Trigger = CollectionTriggers.Manual,
                Status = CollectionStatuses.Success,
                TotalCount = 3,
                SuccessCount = 3,
                ErrorCount = 0
            };
            db.CollectionRuns.Add(run);
            await db.SaveChangesAsync();

            var collectedAt = new DateTime(2026, 12, 17, 19, 5, 10);
            var prices = new[] { 500.00m, 450.00m, 450.00m };
            for (var i = 0; i < stores.Count; i++)
            {
                db.PriceRecords.Add(new PriceRecord
                {
                    ProductId = productId,
                    StoreId = stores[i].Id,
                    CollectionRunId = run.Id,
                    Price = prices[i],
                    CollectedAt = collectedAt
                });
                db.CollectionLogEntries.Add(new CollectionLogEntry
                {
                    CollectionRunId = run.Id,
                    ProductId = productId,
                    StoreId = stores[i].Id,
                    ProductName = product.Name,
                    StoreName = stores[i].Name,
                    Url = urls[i],
                    Status = "OK",
                    Price = prices[i],
                    CheckedAt = collectedAt,
                    DurationMs = 900
                });
            }

            await db.SaveChangesAsync();
        }

        var dashboardResponse = await _client.GetAsync("/");
        var dashboardHtml = TestFixtures.NormalizeSpaces(WebUtility.HtmlDecode(await dashboardResponse.Content.ReadAsStringAsync()));

        Assert.That(dashboardResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(dashboardHtml, Does.Contain("Тестовый товар для сравнения"));
        Assert.That(dashboardHtml, Does.Contain("450,00 ₽"));
        Assert.That(dashboardHtml, Does.Contain("500,00 ₽"));
        Assert.That(dashboardHtml, Does.Contain("Первый Стройцентр и ТСК-групп"));
        Assert.That(dashboardHtml, Does.Contain("минимум"));
        Assert.That(dashboardHtml, Does.Contain($"class=\"min-price-link\""));
        Assert.That(dashboardHtml, Does.Contain($"/Products/Details/{productId}"));

        var detailsResponse = await _client.GetAsync($"/Products/Details/{productId}");
        var detailsHtml = TestFixtures.NormalizeSpaces(WebUtility.HtmlDecode(await detailsResponse.Content.ReadAsStringAsync()));

        Assert.That(detailsResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(detailsHtml, Does.Contain("Минимальная цена сейчас"));
        Assert.That(detailsHtml, Does.Contain("Минимум за всё время"));
        Assert.That(detailsHtml, Does.Contain("Динамика цен"));
        Assert.That(detailsHtml, Does.Contain("История цен"));
        Assert.That(detailsHtml, Does.Contain("17.12.2026 19:05:10"));
        Assert.That(detailsHtml, Does.Contain("450,00 ₽"));
        Assert.That(detailsHtml, Does.Contain("<svg"));
        Assert.That(detailsHtml, Does.Contain("<polyline"));
    }

    [Test]
    public async Task CreateProduct_InvalidLinks_ReturnsValidationErrors()
    {
        var stores = GetStores(_factory.Services);
        var urls = new[]
        {
            "https://uralint.ru/catalog/ok/",
            "https://uralint.ru/wrong-store/",
            ""
        };
        var token = await GetTokenAsync(_client, "/Products/Create");

        var response = await PostFormAsync(
            "/Products/Create",
            BuildProductFields(token, stores, "Некорректный товар", urls));
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("должна вести на сайт 1-sc.ru"));
        Assert.That(html, Does.Contain("Укажите ссылку на товар в магазине «ТСК-групп»"));
        Assert.That(html, Does.Contain("Некорректный товар"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Products.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Schedule_InvalidInterval_ShowsError_ValidSettingsUpdateNextRun()
    {
        var token = await GetTokenAsync(_client, "/Schedule");

        var invalid = await PostFormAsync("/Schedule/Save", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", token),
            new KeyValuePair<string, string>("enabled", "true"),
            new KeyValuePair<string, string>("enabled", "false"),
            new KeyValuePair<string, string>("intervalMinutes", "0")
        });
        var invalidHtml = TestFixtures.NormalizeSpaces(WebUtility.HtmlDecode(await invalid.Content.ReadAsStringAsync()));

        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(invalidHtml, Does.Contain("Интервал должен быть целым числом"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = db.ScheduleSettings.Single();
            Assert.That(settings.Enabled, Is.False);
            Assert.That(settings.IntervalMinutes, Is.EqualTo(360));
        }

        var before = DateTime.Now;
        var saved = await PostFormAsync("/Schedule/Save", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", token),
            new KeyValuePair<string, string>("enabled", "true"),
            new KeyValuePair<string, string>("enabled", "false"),
            new KeyValuePair<string, string>("intervalMinutes", "90")
        });

        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Found));
        Assert.That(saved.Headers.Location?.ToString(), Does.Contain("/Schedule"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = db.ScheduleSettings.Single();
            Assert.That(settings.Enabled, Is.True);
            Assert.That(settings.IntervalMinutes, Is.EqualTo(90));
            Assert.That(settings.NextRunAt, Is.Not.Null);
            Assert.That(settings.NextRunAt!.Value, Is.InRange(before.AddMinutes(89), DateTime.Now.AddMinutes(91)));
        }

        var disabled = await PostFormAsync("/Schedule/Save", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", token),
            new KeyValuePair<string, string>("enabled", "false"),
            new KeyValuePair<string, string>("intervalMinutes", "90")
        });
        Assert.That(disabled.StatusCode, Is.EqualTo(HttpStatusCode.Found));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = db.ScheduleSettings.Single();
            Assert.That(settings.Enabled, Is.False);
            Assert.That(settings.NextRunAt, Is.Null);
        }
    }

    [Test]
    public async Task EditAndDeleteProduct_UpdateDataAndKeepRunLogSnapshot()
    {
        int productId;
        int runId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stores = db.Stores.OrderBy(s => s.SortOrder).ToList();
            var product = new Product
            {
                Name = "Старое имя",
                Description = "Старое описание",
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            product.Links.Add(new ProductLink { StoreId = stores[0].Id, Url = "https://uralint.ru/old/" });
            product.Links.Add(new ProductLink { StoreId = stores[1].Id, Url = "https://1-sc.ru/ekb/old" });
            product.Links.Add(new ProductLink { StoreId = stores[2].Id, Url = "https://etsk.ru/product/1/" });
            db.Products.Add(product);
            db.SaveChanges();
            productId = product.Id;

            var run = new CollectionRun
            {
                StartedAt = DateTime.Now.AddMinutes(-5),
                FinishedAt = DateTime.Now.AddMinutes(-4),
                Trigger = CollectionTriggers.Manual,
                Status = CollectionStatuses.CompletedWithErrors,
                TotalCount = 1,
                SuccessCount = 0,
                ErrorCount = 1
            };
            db.CollectionRuns.Add(run);
            db.SaveChanges();
            runId = run.Id;

            db.CollectionLogEntries.Add(new CollectionLogEntry
            {
                CollectionRunId = run.Id,
                ProductId = product.Id,
                StoreId = stores[0].Id,
                ProductName = "Старое имя",
                StoreName = stores[0].Name,
                Url = "https://uralint.ru/old/",
                Status = "ERROR",
                ErrorMessage = "Не удалось найти цену на странице",
                CheckedAt = DateTime.Now.AddMinutes(-4),
                DurationMs = 1500
            });
            db.PriceRecords.Add(new PriceRecord
            {
                ProductId = product.Id,
                StoreId = stores[0].Id,
                CollectionRunId = run.Id,
                Price = 1000m,
                CollectedAt = DateTime.Now.AddMinutes(-4)
            });
            db.SaveChanges();
        }

        var editToken = await GetTokenAsync(_client, $"/Products/Edit/{productId}");
        var storesForEdit = GetStores(_factory.Services);
        var editResponse = await PostFormAsync($"/Products/Edit/{productId}", BuildProductFields(
            editToken,
            storesForEdit,
            "Новое имя товара",
            new[]
            {
                "https://uralint.ru/new/",
                "https://1-sc.ru/ekb/new",
                "https://etsk.ru/product/2/"
            },
            "Новое описание"));

        Assert.That(editResponse.StatusCode, Is.EqualTo(HttpStatusCode.Found));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.Include(p => p.Links).SingleAsync(p => p.Id == productId);
            Assert.That(product.Name, Is.EqualTo("Новое имя товара"));
            Assert.That(product.Description, Is.EqualTo("Новое описание"));
            Assert.That(product.Links.Single(l => l.StoreId == storesForEdit[0].Id).Url, Is.EqualTo("https://uralint.ru/new/"));
        }

        var runResponse = await _client.GetAsync($"/Collection/Details/{runId}");
        var runHtml = WebUtility.HtmlDecode(await runResponse.Content.ReadAsStringAsync());
        Assert.That(runHtml, Does.Contain("Ошибка"));
        Assert.That(runHtml, Does.Contain("Не удалось найти цену на странице"));
        Assert.That(runHtml, Does.Contain("Старое имя"));

        var deleteToken = await GetTokenAsync(_client, $"/Products/Details/{productId}");
        var deleteResponse = await PostFormAsync($"/Products/Delete/{productId}", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", deleteToken)
        });

        Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.Found));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.Products.AnyAsync(p => p.Id == productId), Is.False);
            Assert.That(await db.PriceRecords.CountAsync(), Is.Zero);
            var entry = await db.CollectionLogEntries.SingleAsync(e => e.CollectionRunId == runId);
            Assert.That(entry.ProductId, Is.Null);
            Assert.That(entry.ProductName, Is.EqualTo("Старое имя"));
        }
    }

    [Test]
    public async Task RunNow_WithProducts_QueuesRunImmediatelyAndShowsProgress()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stores = db.Stores.OrderBy(s => s.SortOrder).ToList();
            var product = new Product { Name = "Товар для сбора", CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now };
            product.Links.Add(new ProductLink { StoreId = stores[0].Id, Url = "https://uralint.ru/p/1" });
            product.Links.Add(new ProductLink { StoreId = stores[1].Id, Url = "https://1-sc.ru/p/1" });
            product.Links.Add(new ProductLink { StoreId = stores[2].Id, Url = "https://etsk.ru/p/1" });
            db.Products.Add(product);
            await db.SaveChangesAsync();
        }

        var token = await GetTokenAsync(_client, "/");
        var started = DateTime.Now;
        var response = await PostFormAsync("/Collection/RunNow", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", token)
        });
        var elapsed = DateTime.Now - started;

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Found));
        Assert.That(elapsed, Is.LessThan(TimeSpan.FromSeconds(5)), "Запуск должен ставиться в очередь без ожидания обхода магазинов");
        var location = response.Headers.Location?.ToString() ?? string.Empty;
        var idMatch = Regex.Match(location, @"/Collection/Details/(\d+)");
        Assert.That(idMatch.Success, Is.True, $"Неожиданный адрес перехода: {location}");
        var runId = int.Parse(idMatch.Groups[1].Value);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = await db.CollectionRuns.SingleAsync(r => r.Id == runId);
            Assert.That(run.Status, Is.EqualTo(CollectionStatuses.Queued));
            Assert.That(run.Trigger, Is.EqualTo(CollectionTriggers.Manual));
            Assert.That(run.TotalCount, Is.EqualTo(3));
        }

        var details = await _client.GetAsync($"/Collection/Details/{runId}");
        var detailsHtml = WebUtility.HtmlDecode(await details.Content.ReadAsStringAsync());
        Assert.That(details.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(detailsHtml, Does.Contain("Сбор цен поставлен в очередь"));
        Assert.That(detailsHtml, Does.Contain("Проверено 0 из 3"));
        Assert.That(detailsHtml, Does.Contain("progress-bar"));
        Assert.That(detailsHtml, Does.Contain("Прогресс и список результатов обновляются автоматически"));
        Assert.That(detailsHtml, Does.Contain("data-live-region=\"run\""));
        Assert.That(detailsHtml, Does.Contain("data-live-active=\"true\""));

        var dashboard = await _client.GetAsync("/");
        var dashboardHtml = WebUtility.HtmlDecode(await dashboard.Content.ReadAsStringAsync());
        Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(dashboardHtml, Does.Contain("Сбор цен поставлен в очередь"));
        Assert.That(dashboardHtml, Does.Contain("Проверено 0 из 3"));
        Assert.That(dashboardHtml, Does.Contain("data-live-region=\"dashboard\""));
        Assert.That(dashboardHtml, Does.Contain("data-live-active=\"true\""));
        Assert.That(dashboardHtml, Does.Not.Contain("data-run-form=\"true\""));

        var secondToken = await GetTokenAsync(_client, "/Schedule");
        var second = await PostFormAsync("/Collection/RunNow", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", secondToken)
        });
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Found));
        Assert.That(second.Headers.Location?.ToString(), Does.Contain($"/Collection/Details/{runId}"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.CollectionRuns.CountAsync(), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task RunNow_WithoutProducts_RedirectsAndShowsInfoMessage()
    {
        var token = await GetTokenAsync(_client, "/");

        var response = await PostFormAsync("/Collection/RunNow", new[]
        {
            new KeyValuePair<string, string>("__RequestVerificationToken", token)
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Found));

        var page = await _client.GetAsync("/");
        var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        Assert.That(html, Does.Contain("Сначала добавьте хотя бы один товар со ссылками на магазины."));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.CollectionRuns.CountAsync(), Is.Zero);
    }
}
