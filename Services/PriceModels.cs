namespace PriceMonitor.Services;

public sealed record PriceFetchResult(decimal Price, string Title, string? Unit = null, string? ImageUrl = null);

public class PriceParseException : Exception
{
    public PriceParseException(string message) : base(message)
    {
    }
}

public class PriceFetchException : Exception
{
    public PriceFetchException(string message) : base(message)
    {
    }
}

public interface IStorePriceParser
{
    string StoreCode { get; }
    PriceFetchResult Parse(string html, string url);
}
