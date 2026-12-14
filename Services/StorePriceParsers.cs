using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using PriceMonitor.Data;

namespace PriceMonitor.Services;

public abstract class StorePriceParserBase : IStorePriceParser
{
    public abstract string StoreCode { get; }

    public PriceFetchResult Parse(string html, string url)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            throw new PriceParseException("Магазин вернул пустую страницу");
        }

        var document = new HtmlParser().ParseDocument(html);
        var title = ExtractTitle(document, html);
        var rawPrice = ExtractRawPrice(document, html, out var unit);

        if (string.IsNullOrWhiteSpace(rawPrice))
        {
            throw new PriceParseException("Не удалось найти цену на странице");
        }

        if (!PriceParser.TryParse(rawPrice, out var price))
        {
            var availability = GetAvailability(document);
            var outOfStock = availability is not null &&
                             availability.Contains("OutOfStock", StringComparison.OrdinalIgnoreCase);
            var normalizedRaw = rawPrice
                .Replace(" ", string.Empty)
                .Replace("\u00A0", string.Empty)
                .Replace("\u202F", string.Empty)
                .Replace(',', '.');
            var isZero = decimal.TryParse(
                normalizedRaw,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed) && parsed <= 0m;

            if (outOfStock || isZero)
            {
                throw new PriceParseException("Цена не указана (товар отсутствует в наличии)");
            }

            throw new PriceParseException("Не удалось разобрать цену на странице");
        }

        price = NormalizePrice(price, unit, title, document, html);
        var imageUrl = ExtractImageUrl(document, html, url);
        return new PriceFetchResult(price, title, unit, imageUrl);
    }

    protected virtual string? ExtractImageUrl(IDocument document, string html, string pageUrl)
    {
        var raw = document.QuerySelector("meta[property='og:image']")?.GetAttribute("content")
                  ?? document.QuerySelector("meta[name='og:image']")?.GetAttribute("content")
                  ?? document.QuerySelector("meta[name='twitter:image']")?.GetAttribute("content")
                  ?? document.QuerySelector("link[rel='image_src']")?.GetAttribute("href")
                  ?? document.QuerySelector("img[itemprop='image']")?.GetAttribute("src");
        return ResolveImageUrl(raw, pageUrl);
    }

    protected static string? ResolveImageUrl(string? raw, string pageUrl)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();
        if (value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!Uri.TryCreate(new Uri(pageUrl), value, out var absolute) ||
            (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        return absolute.AbsoluteUri;
    }

    protected virtual decimal NormalizePrice(decimal price, string? unit, string title, IDocument document, string html)
        => price;

    protected virtual string? ExtractRawPrice(IDocument document, string html, out string? unit)
    {
        unit = null;
        return GetMetaContent(document, "price") ?? GetElementPrice(document);
    }

    protected static string GetTitle(IDocument document, string html)
    {
        var title = GetMetaContent(document, "og:title");
        if (!string.IsNullOrWhiteSpace(title))
        {
            return CleanText(title);
        }

        var h1 = document.QuerySelector("h1")?.TextContent;
        if (!string.IsNullOrWhiteSpace(h1))
        {
            return CleanText(h1);
        }

        var titleElement = document.QuerySelector("title")?.TextContent;
        return string.IsNullOrWhiteSpace(titleElement) ? "Без названия" : CleanText(titleElement);
    }

    protected virtual string ExtractTitle(IDocument document, string html) => GetTitle(document, html);

    protected static string? GetMetaContent(IDocument document, string name)
    {
        var meta = document.QuerySelector($"meta[itemprop='{name}']")
                   ?? document.QuerySelector($"meta[property='{name}']")
                   ?? document.QuerySelector($"meta[name='{name}']");
        var content = meta?.GetAttribute("content");
        return string.IsNullOrWhiteSpace(content) ? null : content.Trim();
    }

    protected static string? GetElementPrice(IDocument document)
    {
        var element = document.QuerySelector("[itemprop='price']");
        if (element is null)
        {
            return null;
        }

        var content = element.GetAttribute("content");
        return !string.IsNullOrWhiteSpace(content) ? content.Trim() : element.TextContent.Trim();
    }

    protected static string? GetAvailability(IDocument document)
    {
        var link = document.QuerySelector("link[itemprop='availability']")?.GetAttribute("href");
        if (!string.IsNullOrWhiteSpace(link))
        {
            return link;
        }

        return document.QuerySelector("meta[itemprop='availability']")?.GetAttribute("content");
    }

    protected static string CleanText(string value) =>
        Regex.Replace(value.Replace('\u00A0', ' '), @"\s+", " ").Trim();
}

public sealed class UralInteriorPriceParser : StorePriceParserBase
{
    public override string StoreCode => DbSeeder.UralInteriorCode;

    protected override string? ExtractRawPrice(IDocument document, string html, out string? unit)
    {
        unit = null;
        var price = GetMetaContent(document, "price") ?? GetElementPrice(document);
        if (!string.IsNullOrWhiteSpace(price))
        {
            return price;
        }

        var fallback = document.QuerySelector(".price_value, .price-value, [data-price]");
        return fallback?.GetAttribute("data-price")?.Trim() ?? fallback?.TextContent.Trim();
    }
}

public sealed class FirstStroyCenterPriceParser : StorePriceParserBase
{
    private static readonly Regex WeightRegex = new(@"(?<!\d)(\d+(?:[.,]\d+)?)\s*кг\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public override string StoreCode => DbSeeder.FirstStroyCenterCode;

    protected override string ExtractTitle(IDocument document, string html)
    {
        var h1 = document.QuerySelector("h1")?.TextContent;
        return string.IsNullOrWhiteSpace(h1) ? base.ExtractTitle(document, html) : CleanText(h1);
    }

    protected override string? ExtractImageUrl(IDocument document, string html, string pageUrl)
    {
        // На карточках 1-СЦ в og:image подставлена общая заглушка сайта,
        // поэтому берём изображение товара из разметки карточки.
        var raw = document.QuerySelector("img[itemprop='image']")?.GetAttribute("src")
                  ?? document.QuerySelector("img[itemprop='image']")?.GetAttribute("data-src");
        return ResolveImageUrl(raw, pageUrl);
    }

    protected override string? ExtractRawPrice(IDocument document, string html, out string? unit)
    {
        var activeUnit = document.QuerySelector(".units-select__item_active")?.TextContent;
        unit = string.IsNullOrWhiteSpace(activeUnit) ? null : CleanText(activeUnit).ToLowerInvariant();
        return GetMetaContent(document, "price") ?? GetElementPrice(document);
    }

    protected override decimal NormalizePrice(decimal price, string? unit, string title, IDocument document, string html)
    {
        if (string.IsNullOrWhiteSpace(unit) ||
            unit.Equals("шт", StringComparison.OrdinalIgnoreCase))
        {
            return price;
        }

        if (!unit.Equals("кг", StringComparison.OrdinalIgnoreCase))
        {
            throw new PriceParseException(
                $"Цена в магазине указана за единицу «{unit}» — автоматический пересчёт к упаковке не поддерживается");
        }

        var packageName = string.Join(
            " ",
            title,
            GetMetaContent(document, "og:title"),
            document.QuerySelector("title")?.TextContent,
            document.QuerySelector("h1")?.TextContent);
        var match = WeightRegex.Match(packageName);
        if (!match.Success || !decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var weight) || weight <= 0m)
        {
            throw new PriceParseException("Не удалось определить вес упаковки для пересчёта цены за килограмм");
        }

        return Math.Round(price * weight, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed class TskGroupPriceParser : StorePriceParserBase
{
    public override string StoreCode => DbSeeder.TskGroupCode;

    protected override string ExtractTitle(IDocument document, string html)
    {
        var h1 = document.QuerySelector("h1")?.TextContent;
        return string.IsNullOrWhiteSpace(h1) ? base.ExtractTitle(document, html) : CleanText(h1);
    }

    protected override string? ExtractRawPrice(IDocument document, string html, out string? unit)
    {
        unit = null;
        var price = GetMetaContent(document, "price")
                    ?? GetElementPrice(document)
                    ?? GetMetaContent(document, "lowPrice");
        if (!string.IsNullOrWhiteSpace(price))
        {
            return price;
        }

        var jsonLd = document.QuerySelector("script[type='application/ld+json']")?.TextContent;
        if (!string.IsNullOrWhiteSpace(jsonLd))
        {
            var match = Regex.Match(jsonLd, "\"price\"\\s*:\\s*\"?([0-9\\s.,]+)\"?", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        var fallback = document.QuerySelector(".price__value, .product-price__value, [data-price]");
        return fallback?.GetAttribute("data-price")?.Trim() ?? fallback?.TextContent.Trim();
    }
}
