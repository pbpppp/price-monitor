using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using PriceMonitor.Data;
using PriceMonitor.Services;

var culture = CultureInfo.GetCultureInfo("ru-RU");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=data/pricemonitor.db"));

builder.Services.AddHttpClient<PriceFetcher>(client =>
{
    var timeoutSeconds = builder.Configuration.GetValue<int?>("Collection:RequestTimeoutSeconds") ?? 20;
    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 120));
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
    client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ru-RU,ru;q=0.9");
    client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
});

builder.Services.AddSingleton<IStorePriceParser, UralInteriorPriceParser>();
builder.Services.AddSingleton<IStorePriceParser, FirstStroyCenterPriceParser>();
builder.Services.AddSingleton<IStorePriceParser, TskGroupPriceParser>();
builder.Services.AddSingleton<CollectionLock>();
builder.Services.AddSingleton(sp => new ProductImageStorage(sp.GetRequiredService<IWebHostEnvironment>()));
builder.Services.AddSingleton(sp =>
{
    var environment = sp.GetRequiredService<IHostEnvironment>();
    var configuration = sp.GetRequiredService<IConfiguration>();
    var configuredPath = configuration["Collection:LogPath"] ?? "logs/collection.log";
    var logPath = Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.Combine(environment.ContentRootPath, configuredPath);
    return new CollectionFileLogger(logPath, sp.GetRequiredService<ILogger<CollectionFileLogger>>());
});
builder.Services.AddScoped<PriceCollectionService>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddSingleton<CollectionQueue>();
builder.Services.AddHostedService<CollectionBackgroundService>();
builder.Services.AddHostedService<ScheduleWorker>();

builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(culture);
    options.SupportedCultures = new[] { culture };
    options.SupportedUICultures = new[] { culture };
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var connectionString = db.Database.GetConnectionString();
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource;
        var directory = Path.GetDirectoryName(dataSource);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    db.Database.EnsureCreated();
    DbSeeder.EnsureStores(db);
    DbSeeder.RecoverInterruptedRuns(db);

    if (args.Any(a => string.Equals(a, "seed", StringComparison.OrdinalIgnoreCase)))
    {
        var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
        var added = seeder.Seed();
        Console.WriteLine(added > 0
            ? $"Демо-данные добавлены: товаров — {added}, запусков — 5."
            : "Демо-данные уже загружены, повторное добавление не требуется.");
        return;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Products/Index");
}

app.UseRequestLocalization();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Products}/{action=Index}/{id?}");

app.Run();

public partial class Program
{
}
