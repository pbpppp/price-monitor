using PriceMonitor.Data;
using PriceMonitor.Models;

namespace PriceMonitor.Services;

public class DemoDataSeeder
{
    private static readonly DateTime[] DemoRunDates =
    {
        new(2026, 12, 11, 19, 20, 0),
        new(2026, 12, 12, 20, 5, 0),
        new(2026, 12, 14, 19, 45, 0),
        new(2026, 12, 15, 20, 10, 0),
        new(2026, 12, 16, 19, 30, 0)
    };

    private static readonly DemoProduct[] DemoProducts =
    {
        new(
            "Штукатурка цементная Крепс Простоштукатурка 25 кг",
            "Цементная штукатурка для внутренних и наружных работ, мешок 25 кг.",
            "https://uralint.ru/catalog/smesi/shtukaturka/shtukaturki_zement/shtukaturka_tsementnaya_kreps_prostoshtukaturka_25kg_56sht_pal/",
            "https://1-sc.ru/ekb/tovary/shtukaturki-gruntovki-shpatlevki/8071-shtukaturka-cementnaq-kreps-prostoshtukaturka-25-kg",
            "https://etsk.ru/product/74405/",
            new[] { 369m, 365m, 359m, 362m, 359m },
            new[] { 375m, 375m, 379m, 375m, 375m },
            new[] { 315m, 319m, 325m, 329m, 325m }),
        new(
            "Штукатурка гипсовая Бергауф Bau Putz Gips 30 кг",
            "Гипсовая штукатурка ручного нанесения для стен и потолков, мешок 30 кг.",
            "https://uralint.ru/catalog/smesi/shtukaturka/shtukaturki_gips/shtukaturka_bergauf_bau_putz_gips_30kg_/",
            "https://1-sc.ru/ekb/tovary/shtukaturki-gruntovki-shpatlevki/8202-shtukaturka-bergauf-bau-putz-gips-30-kg",
            "https://etsk.ru/product/158109/",
            new[] { 589m, 585m, 579m, 579m, 585m },
            new[] { 587.10m, 587.10m, 587.10m, 590m, 587.10m },
            new[] { 575m, 579m, 587m, 587m, 599m }),
        new(
            "Клей плиточный Бергауф Keramik Pro C1 25 кг",
            "Усиленный плиточный клей класса С1 для керамической плитки и керамогранита, мешок 25 кг.",
            "https://uralint.ru/catalog/smesi/plitka_kley/kley_dlya_plitki_i_keramogranita_bergauf_keramik_pro_s1_25kg_56sht_pal/",
            "https://1-sc.ru/ekb/tovary/kleya/8221-klej-bergauf-keramik-pro-s1-25-kg",
            "https://etsk.ru/product/74388/",
            new[] { 569m, 565m, 559m, 559m, 565m },
            new[] { 570m, 570m, 570m, 574m, 570m },
            new[] { 560m, 565m, 570m, 575m, 570m }),
        new(
            "Шпаклёвка полимерная Крепс КР+ 20 кг",
            "Готовая к применению полимерная финишная шпаклёвка, ведро 20 кг.",
            "https://uralint.ru/catalog/smesi/shpatlevka/shpatlevka_polimer/shpaklevka_polimernaya_kreps_kr_plyus_20kg/",
            "https://1-sc.ru/ekb/tovary/otdelka/shpaklevki/8090-shpaklewka-polimernaq-kreps-kr-pljus-finishnaq-20-kg",
            "https://etsk.ru/product/74395/",
            new[] { 529m, 525m, 519m, 519m, 525m },
            new[] { 542m, 542m, 542m, 548m, 542m },
            new[] { 515m, 519m, 523m, 529m, 523m }),
        new(
            "Шпаклёвка гипсовая Крепс Гипласт 20 кг",
            "Гипсовая финишная шпаклёвка для заделки швов и выравнивания поверхности, мешок 20 кг.",
            "https://uralint.ru/catalog/smesi/shpatlevka/shpatlevka_gips/shpaklevka_gipsovaya_kreps_giplast_20kg/",
            "https://1-sc.ru/ekb/tovary/otdelka/shpaklevki/8093-shpaklewka-gipsowaq-kreps-giplast-finishnaq-20-kg",
            "https://etsk.ru/product/126856/",
            new[] { 515m, 512m, 509m, 512m, 509m },
            new[] { 542m, 542m, 546m, 542m, 542m },
            new[] { 475m, 479m, 483m, 489m, 483m }),
        new(
            "Клей плиточный Крепс Усиленный 25 кг",
            "Плиточный клей для керамической плитки и керамогранита, мешок 25 кг.",
            "https://uralint.ru/catalog/smesi/plitka_kley/kley_dlya_plitki_kreps_usilennyy_s1_25kg_56sht_pal/",
            "https://1-sc.ru/ekb/tovary/kleya/8086-klej-dlq-plitki-kreps-usilennyj-25-kg",
            "https://etsk.ru/product/74384/",
            new[] { 545m, 539m, 529m, 532m, 529m },
            new[] { 538m, 538m, 542m, 538m, 538m },
            new[] { 529m, 532m, 537m, 542m, 537m }),
        new(
            "Плита OSB-3 Kronospan 2500×1250×12 мм",
            "Ориентированно-стружечная плита OSB-3 толщиной 12 мм. В магазинах указывается под марками Ultraply, Ultradecor или «Кроношпан».",
            "https://uralint.ru/catalog/listovye/osb/plita_osb_3_kronobuild_2500x1250x12/",
            "https://1-sc.ru/ekb/tovary/osb/6183-plita-osb-3-2500-1250-12mm-ultradecor",
            "https://etsk.ru/product/178968/",
            new[] { 1279m, 1259m, 1249m, 1249m, 1259m },
            new[] { 1189m, 1179m, 1166m, 1166m, 1179m },
            new[] { 1275.50m, 1289.90m, 1300.42m, 1315m, 1300.42m }),
        new(
            "Плита OSB-3 Kronospan 2500×1250×9 мм",
            "Ориентированно-стружечная плита OSB-3 толщиной 9 мм. В магазинах указывается под марками Ultraply, Ultradecor или «Кроношпан».",
            "https://uralint.ru/catalog/listovye/osb/plita_osb_3_kronobuild_2500x1250x9/",
            "https://1-sc.ru/ekb/tovary/osb/6184-plita-osb-3-2500-1250-9mm-ultradecor",
            "https://etsk.ru/product/152329/",
            new[] { 989m, 979m, 969m, 969m, 979m },
            new[] { 935m, 929m, 920m, 920m, 929m },
            new[] { 989.90m, 999.50m, 1012.75m, 1025m, 1012.75m })
    };

    private readonly AppDbContext _db;

    public DemoDataSeeder(AppDbContext db)
    {
        _db = db;
    }

    public int Seed()
    {
        DbSeeder.EnsureStores(_db);
        if (_db.Products.Any())
        {
            return 0;
        }

        var stores = _db.Stores.ToDictionary(s => s.Code);
        var ural = stores[DbSeeder.UralInteriorCode];
        var first = stores[DbSeeder.FirstStroyCenterCode];
        var tsk = stores[DbSeeder.TskGroupCode];

        var now = DemoRunDates[0];
        var products = new List<Product>();
        foreach (var demo in DemoProducts)
        {
            var product = new Product
            {
                Name = demo.Name,
                Description = demo.Description,
                CreatedAt = now.AddHours(-1),
                UpdatedAt = now.AddHours(-1)
            };
            product.Links.Add(new ProductLink { StoreId = ural.Id, Url = demo.UralUrl });
            product.Links.Add(new ProductLink { StoreId = first.Id, Url = demo.FirstStroyUrl });
            product.Links.Add(new ProductLink { StoreId = tsk.Id, Url = demo.EtskUrl });
            products.Add(product);
        }

        _db.Products.AddRange(products);
        _db.SaveChanges();

        for (var runIndex = 0; runIndex < DemoRunDates.Length; runIndex++)
        {
            var startedAt = DemoRunDates[runIndex];
            var run = new CollectionRun
            {
                StartedAt = startedAt,
                FinishedAt = startedAt.AddSeconds(24 + runIndex),
                Trigger = CollectionTriggers.Demo,
                Status = CollectionStatuses.Success,
                TotalCount = products.Count * 3,
                SuccessCount = products.Count * 3,
                ErrorCount = 0
            };
            _db.CollectionRuns.Add(run);
            _db.SaveChanges();

            for (var productIndex = 0; productIndex < products.Count; productIndex++)
            {
                var product = products[productIndex];
                var demo = DemoProducts[productIndex];
                var storeData = new[]
                {
                    (Store: ural, Url: demo.UralUrl, Prices: demo.UralPrices),
                    (Store: first, Url: demo.FirstStroyUrl, Prices: demo.FirstStroyPrices),
                    (Store: tsk, Url: demo.EtskUrl, Prices: demo.EtskPrices)
                };

                for (var storeIndex = 0; storeIndex < storeData.Length; storeIndex++)
                {
                    var data = storeData[storeIndex];
                    var price = data.Prices[runIndex];
                    var checkedAt = startedAt.AddSeconds(5 + productIndex * 3 + storeIndex);
                    var durationMs = 650 + ((productIndex * 37 + runIndex * 53 + storeIndex * 29) % 850);

                    _db.PriceRecords.Add(new PriceRecord
                    {
                        ProductId = product.Id,
                        StoreId = data.Store.Id,
                        CollectionRunId = run.Id,
                        Price = price,
                        Currency = "RUB",
                        CollectedAt = checkedAt
                    });

                    _db.CollectionLogEntries.Add(new CollectionLogEntry
                    {
                        CollectionRunId = run.Id,
                        ProductId = product.Id,
                        StoreId = data.Store.Id,
                        ProductName = product.Name,
                        StoreName = data.Store.Name,
                        Url = data.Url,
                        Status = "OK",
                        Price = price,
                        CheckedAt = checkedAt,
                        DurationMs = durationMs
                    });
                }
            }

            _db.SaveChanges();
        }

        return products.Count;
    }

    private sealed record DemoProduct(
        string Name,
        string Description,
        string UralUrl,
        string FirstStroyUrl,
        string EtskUrl,
        decimal[] UralPrices,
        decimal[] FirstStroyPrices,
        decimal[] EtskPrices);
}
