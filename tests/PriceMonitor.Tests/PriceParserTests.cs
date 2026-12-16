using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class PriceParserTests
{
    [TestCase("1 164,00 ₽", 1164.00)]
    [TestCase("1\u00A0164,00\u00A0₽", 1164.00)]
    [TestCase("1\u202F234,56 ₽", 1234.56)]
    [TestCase("1300.42", 1300.42)]
    [TestCase("1 300,42 руб.", 1300.42)]
    [TestCase("от 1 234,50 ₽", 1234.50)]
    [TestCase("12 990", 12990)]
    [TestCase("12,5", 12.5)]
    [TestCase("1,234.56", 1234.56)]
    [TestCase("1.234,56", 1234.56)]
    [TestCase("1.234", 1234)]
    [TestCase("0.50", 0.5)]
    [TestCase("587.10", 587.10)]
    [TestCase("  Цена: 7 490,90 ₽  ", 7490.90)]
    [TestCase("15", 15)]
    public void TryParse_ValidPrices(string raw, double expected)
    {
        var parsed = PriceParser.TryParse(raw, out var price);

        Assert.That(parsed, Is.True, $"Не удалось разобрать цену «{raw}»");
        Assert.That(price, Is.EqualTo((decimal)expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("нет в наличии")]
    [TestCase("₽")]
    [TestCase("abc")]
    [TestCase("0")]
    [TestCase("0,00 ₽")]
    [TestCase("-100 ₽")]
    [TestCase("1 000 000 001 ₽")]
    public void TryParse_InvalidPrices_ReturnsFalse(string? raw)
    {
        var parsed = PriceParser.TryParse(raw, out var price);

        Assert.That(parsed, Is.False);
        Assert.That(price, Is.Zero);
    }

    [Test]
    public void PriceParser_HandlesNonBreakingSpaces()
    {
        var raw = "1\u00A0234,50\u00A0₽";
        Assert.That(PriceParser.TryParse(raw, out var price), Is.True);
        Assert.That(price, Is.EqualTo(1234.50m));
    }

    [Test]
    public void DisplayFormat_UsesRussianDecimalCommaAndSpaces()
    {
        var formatted = TestFixtures.NormalizeSpaces(DisplayFormat.Price(1234.5m));

        Assert.That(formatted, Is.EqualTo("1 234,50 ₽"));
        Assert.That(TestFixtures.NormalizeSpaces(DisplayFormat.Price(587.10m)), Is.EqualTo("587,10 ₽"));
        Assert.That(DisplayFormat.Price((decimal?)null), Is.EqualTo("—"));
    }

    [Test]
    public void DisplayFormat_FormatsDatesAsDayMonthYear()
    {
        var date = new DateTime(2026, 12, 17, 18, 5, 9);

        Assert.That(DisplayFormat.DateTime(date), Is.EqualTo("17.12.2026 18:05"));
        Assert.That(DisplayFormat.DateTimeSeconds(date), Is.EqualTo("17.12.2026 18:05:09"));
        Assert.That(DisplayFormat.DateTime(null), Is.EqualTo("—"));
    }

    [TestCase(360, "6 часов")]
    [TestCase(60, "1 час")]
    [TestCase(120, "2 часа")]
    [TestCase(90, "90 минут")]
    [TestCase(1, "1 минута")]
    [TestCase(1440, "1 день")]
    [TestCase(2880, "2 дня")]
    [TestCase(10080, "7 дней")]
    public void DisplayFormat_Interval_UsesRussianPlurals(int minutes, string expected)
    {
        Assert.That(DisplayFormat.Interval(minutes), Is.EqualTo(expected));
    }

    [TestCase(1, "1 товар")]
    [TestCase(2, "2 товара")]
    [TestCase(5, "5 товаров")]
    [TestCase(11, "11 товаров")]
    [TestCase(21, "21 товар")]
    [TestCase(22, "22 товара")]
    [TestCase(0, "0 товаров")]
    public void DisplayFormat_Plural_HandlesRussianRules(int count, string expected)
    {
        Assert.That(DisplayFormat.Products(count), Is.EqualTo(expected));
    }
}
