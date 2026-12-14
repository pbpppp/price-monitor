using System.Net;

namespace PriceMonitor.Services;

public class PriceFetcher
{
    private readonly HttpClient _httpClient;
    private readonly IReadOnlyDictionary<string, IStorePriceParser> _parsers;
    private readonly ILogger<PriceFetcher> _logger;

    public PriceFetcher(HttpClient httpClient, IEnumerable<IStorePriceParser> parsers, ILogger<PriceFetcher> logger)
    {
        _httpClient = httpClient;
        _parsers = parsers.ToDictionary(p => p.StoreCode, StringComparer.OrdinalIgnoreCase);
        _logger = logger;
    }

    public async Task<PriceFetchResult> FetchAsync(string storeCode, string url, CancellationToken cancellationToken = default)
    {
        if (!_parsers.TryGetValue(storeCode, out var parser))
        {
            throw new PriceParseException("Для магазина не настроен разбор цен");
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new PriceParseException("Некорректная ссылка на товар");
        }

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PriceFetchException("Превышено время ожидания ответа магазина");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Ошибка запроса к {Url}", url);
            throw new PriceFetchException("Ошибка подключения к магазину: " + ex.Message);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                {
                    throw new PriceFetchException($"Магазин ограничил доступ (HTTP {(int)response.StatusCode})");
                }

                throw new PriceFetchException($"Магазин вернул HTTP {(int)response.StatusCode}");
            }

            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(html))
            {
                throw new PriceParseException("Магазин вернул пустую страницу");
            }

            return parser.Parse(html, url);
        }
    }

    public async Task<ProductImagePayload> FetchImageAsync(string? imageUrl, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new PriceFetchException("Некорректная ссылка на изображение товара");
        }

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PriceFetchException("Превышено время ожидания загрузки изображения");
        }
        catch (HttpRequestException ex)
        {
            throw new PriceFetchException("Ошибка подключения при загрузке изображения: " + ex.Message);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new PriceFetchException($"Сервер вернул HTTP {(int)response.StatusCode} при загрузке изображения");
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (string.IsNullOrWhiteSpace(mediaType) ||
                !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                throw new PriceFetchException("Ответ магазина на запрос изображения не является изображением");
            }

            if (response.Content.Headers.ContentLength is > 5 * 1024 * 1024)
            {
                throw new PriceFetchException("Изображение больше 5 МБ");
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (bytes.Length == 0)
            {
                throw new PriceFetchException("Получен пустой файл изображения");
            }

            if (bytes.Length > 5 * 1024 * 1024)
            {
                throw new PriceFetchException("Изображение больше 5 МБ");
            }

            return new ProductImagePayload(bytes, mediaType);
        }
    }
}

public sealed record ProductImagePayload(byte[] Bytes, string? ContentType);
