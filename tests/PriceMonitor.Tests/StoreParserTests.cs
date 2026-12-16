using PriceMonitor.Data;
using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class StoreParserTests
{
    private readonly UralInteriorPriceParser _ural = new();
    private readonly FirstStroyCenterPriceParser _first = new();
    private readonly TskGroupPriceParser _tsk = new();

    [Test]
    public void StoreCodes_MatchSeededStores()
    {
        Assert.That(_ural.StoreCode, Is.EqualTo(DbSeeder.UralInteriorCode));
        Assert.That(_first.StoreCode, Is.EqualTo(DbSeeder.FirstStroyCenterCode));
        Assert.That(_tsk.StoreCode, Is.EqualTo(DbSeeder.TskGroupCode));
    }

    [Test]
    public void UralInterior_ParsesMetaPriceAndTitle()
    {
        var html = TestFixtures.Load("uralint.html");
        var result = _ural.Parse(html, "https://uralint.ru/catalog/listovye/osb/plita_osb_3_kronobuild_2500x1250x12/");

        Assert.That(result.Price, Is.EqualTo(1164m));
        Assert.That(result.Title, Does.Contain("Плита OSB-3 Ultraply"));
        Assert.That(result.Unit, Is.Null);
        Assert.That(result.ImageUrl, Is.EqualTo("https://uralint.ru/upload/CNext/osb12.png"));
    }

    [Test]
    public void UralInterior_ParsesUppercaseMetaAttributes()
    {
        const string html = "<html><head><META ITEMPROP=\"price\" CONTENT=\"1 299,90\"></head><body><h1>Товар</h1></body></html>";

        var result = _ural.Parse(html, "https://uralint.ru/catalog/item/");

        Assert.That(result.Price, Is.EqualTo(1299.90m));
    }

    [Test]
    public void FirstStroyCenter_ConvertsPricePerKilogramToPackagePrice()
    {
        var html = TestFixtures.Load("first-sc-kg.html");
        var result = _first.Parse(html, "https://1-sc.ru/ekb/tovary/shtukaturki-gruntovki-shpatlevki/8202-shtukatura");

        Assert.That(result.Price, Is.EqualTo(587.10m));
        Assert.That(result.Unit, Is.EqualTo("кг"));
        Assert.That(result.Title, Is.EqualTo("Штукатурка Bergauf Bau Putz Gips 30 кг"));
    }

    [Test]
    public void FirstStroyCenter_KeepsPiecePriceWithoutConversion()
    {
        var html = TestFixtures.Load("first-sc-sht.html");
        var result = _first.Parse(html, "https://1-sc.ru/ekb/tovary/osb/6183-plita");

        Assert.That(result.Price, Is.EqualTo(1166m));
        Assert.That(result.Unit, Is.EqualTo("шт"));
        Assert.That(result.ImageUrl, Is.EqualTo("https://1-sc.ru/system/product_images/123/original/1.png"));
    }

    [Test]
    public void TskGroup_ResolvesRelativeOgImage()
    {
        const string html = """
            <html><head>
              <meta property="og:image" content="/upload/product.webp" />
              <meta itemprop="price" content="587" />
            </head><body><h1>Товар</h1></body></html>
            """;

        var result = _tsk.Parse(html, "https://etsk.ru/product/158109/");

        Assert.That(result.ImageUrl, Is.EqualTo("https://etsk.ru/upload/product.webp"));
    }

    [Test]
    public void StoreWithoutImage_ReturnsNullImageUrl()
    {
        var html = TestFixtures.Load("first-sc-kg.html");
        var result = _first.Parse(html, "https://1-sc.ru/ekb/tovary/8202");

        Assert.That(result.ImageUrl, Is.Null);
    }

    [Test]
    public void FirstStroyCenter_ZeroPriceWithOutOfStock_ThrowsClearError()
    {
        var html = TestFixtures.Load("first-sc-zero.html");
        var ex = Assert.Throws<PriceParseException>(() => _first.Parse(html, "https://1-sc.ru/ekb/tovary/2995"))!;

        Assert.That(ex.Message, Does.Contain("Цена не указана"));
    }

    [Test]
    public void FirstStroyCenter_KilogramPriceWithoutWeight_ThrowsClearError()
    {
        var html = TestFixtures.Load("first-sc-no-weight.html");
        var ex = Assert.Throws<PriceParseException>(() => _first.Parse(html, "https://1-sc.ru/ekb/tovary/8086"))!;

        Assert.That(ex.Message, Does.Contain("вес упаковки"));
    }

    [Test]
    public void FirstStroyCenter_UnsupportedAreaUnit_ThrowsClearErrorInsteadOfWrongComparison()
    {
        const string html = """
            <html><head><meta charset="utf-8"></head><body>
              <h1>Плита OSB-3 2500*1250*12мм</h1>
              <ul class="units-select"><li class="units-select__item_active">м2</li></ul>
              <div class="large-price-box__price-value" itemProp="price" content="388.67">388.67</div>
            </body></html>
            """;

        var ex = Assert.Throws<PriceParseException>(() => _first.Parse(html, "https://1-sc.ru/ekb/tovary/6183"))!;

        Assert.That(ex.Message, Does.Contain("м2"));
        Assert.That(ex.Message, Does.Contain("не поддерживается"));
    }

    [Test]
    public void TskGroup_ParsesPriceAndCleanH1Title()
    {
        var html = TestFixtures.Load("etsk.html");
        var result = _tsk.Parse(html, "https://etsk.ru/product/158109/");

        Assert.That(result.Price, Is.EqualTo(587m));
        Assert.That(result.Title, Is.EqualTo("Штукатурка гипсовая Бергауф Bau Putz Gips 30кг"));
    }

    [Test]
    public void TskGroup_FallsBackToLowPriceMeta()
    {
        const string html = """
            <html><head>
              <meta itemprop="lowPrice" content="799.50" />
              <meta itemprop="highPrice" content="799.50" />
            </head><body><h1>Товар</h1></body></html>
            """;

        var result = _tsk.Parse(html, "https://etsk.ru/product/1/");

        Assert.That(result.Price, Is.EqualTo(799.50m));
    }

    [Test]
    public void MissingPrice_ThrowsPriceParseException()
    {
        var html = TestFixtures.Load("no-price.html");

        var ex = Assert.Throws<PriceParseException>(() => _tsk.Parse(html, "https://etsk.ru/product/1/"))!;
        Assert.That(ex.Message, Does.Contain("Не удалось найти цену"));
    }

    [Test]
    public void EmptyHtml_ThrowsPriceParseException()
    {
        var ex = Assert.Throws<PriceParseException>(() => _ural.Parse("   ", "https://uralint.ru/"))!;
        Assert.That(ex.Message, Does.Contain("пустую страницу"));
    }
}
