using PriceMonitor.Data;

namespace PriceMonitor.Services;

public static class StoreUrlRules
{
    public static bool IsAllowedHost(string storeCode, string host) => storeCode switch
    {
        DbSeeder.UralInteriorCode => host.Equals("uralint.ru", StringComparison.OrdinalIgnoreCase) ||
                                     host.Equals("www.uralint.ru", StringComparison.OrdinalIgnoreCase),
        DbSeeder.FirstStroyCenterCode => host.Equals("1-sc.ru", StringComparison.OrdinalIgnoreCase) ||
                                         host.Equals("www.1-sc.ru", StringComparison.OrdinalIgnoreCase),
        DbSeeder.TskGroupCode => host.Equals("etsk.ru", StringComparison.OrdinalIgnoreCase) ||
                                 host.Equals("www.etsk.ru", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    public static string AllowedHostsText(string storeCode) => storeCode switch
    {
        DbSeeder.UralInteriorCode => "uralint.ru",
        DbSeeder.FirstStroyCenterCode => "1-sc.ru",
        DbSeeder.TskGroupCode => "etsk.ru",
        _ => "сайт магазина"
    };

    public static string ExampleUrl(string storeCode) => storeCode switch
    {
        DbSeeder.UralInteriorCode => "https://uralint.ru/catalog/...",
        DbSeeder.FirstStroyCenterCode => "https://1-sc.ru/ekb/tovary/...",
        DbSeeder.TskGroupCode => "https://etsk.ru/product/...",
        _ => "https://..."
    };

    public static string StoreColor(string? storeCode) => storeCode switch
    {
        DbSeeder.UralInteriorCode => "#2563eb",
        DbSeeder.FirstStroyCenterCode => "#059669",
        DbSeeder.TskGroupCode => "#d97706",
        _ => "#6b7280"
    };
}
