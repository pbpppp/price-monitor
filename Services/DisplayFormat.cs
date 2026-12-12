using System.Globalization;
using System.Text.RegularExpressions;
using PriceMonitor.Models;

namespace PriceMonitor.Services;

public static partial class PriceParser
{
    public static bool TryParse(string? raw, out decimal price)
    {
        price = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw
            .Replace('\u00A0', ' ')
            .Replace('\u202F', ' ')
            .Replace('\u2009', ' ');

        text = Regex.Replace(
            text,
            @"(?i)(руб\.?|rur|rub|₽|от\b|цена|шт\.?|/ ?шт\.?|/ ?кг|/ ?м2|/ ?м3|/ ?л)",
            " ");

        if (Regex.IsMatch(text, @"-\s*\d"))
        {
            return false;
        }

        var match = Regex.Match(text, @"\d[\d\s.,]*");
        if (!match.Success)
        {
            return false;
        }

        var token = Regex.Replace(match.Value.Trim().TrimEnd('.', ',', ' '), @"\s+", string.Empty);
        if (token.Length == 0 || token.Length > 24)
        {
            return false;
        }

        var lastComma = token.LastIndexOf(',');
        var lastDot = token.LastIndexOf('.');
        char decimalSeparator = '\0';

        if (lastComma >= 0 && lastDot >= 0)
        {
            decimalSeparator = lastComma > lastDot ? ',' : '.';
        }
        else if (lastComma >= 0)
        {
            decimalSeparator = IsDecimalSeparator(token, ',', lastComma) ? ',' : '\0';
        }
        else if (lastDot >= 0)
        {
            decimalSeparator = IsDecimalSeparator(token, '.', lastDot) ? '.' : '\0';
        }

        string normalized;
        if (decimalSeparator == '\0')
        {
            normalized = token.Replace(",", string.Empty).Replace(".", string.Empty);
        }
        else
        {
            var integerPart = token[..token.LastIndexOf(decimalSeparator)].Replace(",", string.Empty).Replace(".", string.Empty);
            var fractionPart = token[(token.LastIndexOf(decimalSeparator) + 1)..];
            if (integerPart.Length == 0 || fractionPart.Length == 0 || !fractionPart.All(char.IsDigit))
            {
                return false;
            }

            normalized = integerPart + "." + fractionPart;
        }

        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        value = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (value <= 0m || value > 1_000_000_000m)
        {
            return false;
        }

        price = value;
        return true;
    }

    private static bool IsDecimalSeparator(string token, char separator, int lastIndex)
    {
        var count = token.Count(c => c == separator);
        var digitsAfter = token.Length - lastIndex - 1;
        var integerPart = token[..lastIndex];

        if (count == 1 && digitsAfter is 1 or 2)
        {
            return true;
        }

        if (count == 1 && digitsAfter == 3 && integerPart.TrimStart('0').Length == 0)
        {
            return true;
        }

        return false;
    }
}

public static class DisplayFormat
{
    public static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Price(decimal price) => price.ToString("N2", Russian) + " ₽";

    public static string Price(decimal? price) => price.HasValue ? Price(price.Value) : "—";

    public static string DateTime(DateTime? value) =>
        value.HasValue ? value.Value.ToString("dd.MM.yyyy HH:mm", Russian) : "—";

    public static string DateTimeSeconds(DateTime? value) =>
        value.HasValue ? value.Value.ToString("dd.MM.yyyy HH:mm:ss", Russian) : "—";

    public static string ShortDateTime(DateTime? value) =>
        value.HasValue ? value.Value.ToString("dd.MM HH:mm", Russian) : "—";

    public static string Trigger(string? trigger) => trigger switch
    {
        CollectionTriggers.Manual => "Вручную",
        CollectionTriggers.Schedule => "По расписанию",
        CollectionTriggers.Demo => "Демо-данные",
        _ => trigger ?? "—"
    };

    public static string Status(string? status) => status switch
    {
        CollectionStatuses.Success => "Успешно",
        CollectionStatuses.CompletedWithErrors => "С ошибками",
        CollectionStatuses.Failed => "Ошибка",
        CollectionStatuses.Running => "Выполняется",
        CollectionStatuses.Queued => "В очереди",
        _ => status ?? "—"
    };

    public static string StatusBadgeClass(string? status) => status switch
    {
        CollectionStatuses.Success => "text-bg-success",
        CollectionStatuses.CompletedWithErrors => "text-bg-warning",
        CollectionStatuses.Failed => "text-bg-danger",
        CollectionStatuses.Running => "text-bg-primary",
        CollectionStatuses.Queued => "text-bg-info",
        _ => "text-bg-light"
    };

    public static bool IsActive(string? status) =>
        status is CollectionStatuses.Queued or CollectionStatuses.Running;

    public static string TriggerBadgeClass(string? trigger) => trigger switch
    {
        CollectionTriggers.Manual => "text-bg-primary",
        CollectionTriggers.Schedule => "text-bg-info",
        CollectionTriggers.Demo => "text-bg-secondary",
        _ => "text-bg-light"
    };

    public static string Interval(int minutes)
    {
        if (minutes <= 0)
        {
            return "—";
        }

        if (minutes % 1440 == 0)
        {
            return Plural(minutes / 1440, "день", "дня", "дней");
        }

        if (minutes % 60 == 0)
        {
            return Plural(minutes / 60, "час", "часа", "часов");
        }

        return Plural(minutes, "минута", "минуты", "минут");
    }

    public static string Plural(int count, string one, string few, string many)
    {
        var mod100 = Math.Abs(count) % 100;
        var mod10 = mod100 % 10;
        string word;
        if (mod100 is >= 11 and <= 14)
        {
            word = many;
        }
        else if (mod10 == 1)
        {
            word = one;
        }
        else if (mod10 is >= 2 and <= 4)
        {
            word = few;
        }
        else
        {
            word = many;
        }

        return $"{count} {word}";
    }

    public static string Products(int count) => Plural(count, "товар", "товара", "товаров");

    public static string Errors(int count) => Plural(count, "ошибка", "ошибки", "ошибок");
}
