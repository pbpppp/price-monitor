using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PriceMonitor.Data;
using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class PriceFetcherTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) =>
            _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _responder(request, cancellationToken);
    }

    private static PriceFetcher CreateFetcher(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        var parsers = new IStorePriceParser[]
        {
            new UralInteriorPriceParser(),
            new FirstStroyCenterPriceParser(),
            new TskGroupPriceParser()
        };
        return new PriceFetcher(new HttpClient(new StubHandler(responder)), parsers, NullLogger<PriceFetcher>.Instance);
    }

    private static HttpResponseMessage Html(string html) =>
        new(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };

    [Test]
    public void FetchAsync_UnknownStore_ThrowsPriceParseException()
    {
        var fetcher = CreateFetcher((_, _) => Task.FromResult(Html("<html></html>")));

        var ex = Assert.ThrowsAsync<PriceParseException>(() =>
            fetcher.FetchAsync("unknown", "https://example.com/product"))!;

        Assert.That(ex.Message, Does.Contain("не настроен разбор цен"));
    }

    [TestCase("not-a-url")]
    [TestCase("ftp://uralint.ru/catalog/item/")]
    public void FetchAsync_InvalidUrl_ThrowsPriceParseException(string url)
    {
        var fetcher = CreateFetcher((_, _) => Task.FromResult(Html("<html></html>")));

        var ex = Assert.ThrowsAsync<PriceParseException>(() => fetcher.FetchAsync(DbSeeder.UralInteriorCode, url))!;

        Assert.That(ex.Message, Does.Contain("Некорректная ссылка"));
    }

    [TestCase(HttpStatusCode.Forbidden, "ограничил доступ")]
    [TestCase(HttpStatusCode.TooManyRequests, "ограничил доступ")]
    [TestCase(HttpStatusCode.NotFound, "HTTP 404")]
    [TestCase(HttpStatusCode.InternalServerError, "HTTP 500")]
    public void FetchAsync_HttpError_ThrowsPriceFetchException(HttpStatusCode status, string expected)
    {
        var fetcher = CreateFetcher((_, _) => Task.FromResult(new HttpResponseMessage(status)));

        var ex = Assert.ThrowsAsync<PriceFetchException>(() =>
            fetcher.FetchAsync(DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/item/"))!;

        Assert.That(ex.Message, Does.Contain(expected));
    }

    [Test]
    public void FetchAsync_NetworkError_ThrowsPriceFetchException()
    {
        var fetcher = CreateFetcher((_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException("connection refused")));

        var ex = Assert.ThrowsAsync<PriceFetchException>(() =>
            fetcher.FetchAsync(DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/item/"))!;

        Assert.That(ex.Message, Does.Contain("Ошибка подключения к магазину"));
    }

    [Test]
    public void FetchAsync_Timeout_ThrowsReadableMessage()
    {
        var fetcher = CreateFetcher((_, _) => Task.FromException<HttpResponseMessage>(new TaskCanceledException()));

        var ex = Assert.ThrowsAsync<PriceFetchException>(() =>
            fetcher.FetchAsync(DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/item/"))!;

        Assert.That(ex.Message, Does.Contain("Превышено время ожидания"));
    }

    [Test]
    public void FetchAsync_ValidPage_ReturnsParsedPrice()
    {
        var fetcher = CreateFetcher((_, _) => Task.FromResult(Html(TestFixtures.Load("uralint.html"))));

        var result = fetcher.FetchAsync(DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/item/").GetAwaiter().GetResult();

        Assert.That(result.Price, Is.EqualTo(1164m));
    }

    [Test]
    public void FetchAsync_EmptyBody_ThrowsPriceParseException()
    {
        var fetcher = CreateFetcher((_, _) => Task.FromResult(Html("   ")));

        var ex = Assert.ThrowsAsync<PriceParseException>(() =>
            fetcher.FetchAsync(DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/item/"))!;

        Assert.That(ex.Message, Does.Contain("пустую страницу"));
    }
}
