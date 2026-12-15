namespace PriceMonitor.Services;

public class ProductImageStorage
{
    private const int MaxImageBytes = 5 * 1024 * 1024;
    private readonly string _directory;

    public ProductImageStorage(IWebHostEnvironment environment)
        : this(Path.Combine(
            environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"),
            "uploads",
            "products"))
    {
    }

    public ProductImageStorage(string directory)
    {
        _directory = directory;
    }

    public string? Save(int productId, byte[] bytes, string? contentType)
    {
        if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
        {
            return null;
        }

        var extension = DetectExtension(bytes, contentType);
        if (extension is null)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(_directory);
            foreach (var oldExtension in new[] { "jpg", "jpeg", "png", "webp", "gif" })
            {
                if (oldExtension == extension)
                {
                    continue;
                }

                var oldPath = Path.Combine(_directory, $"product-{productId}.{oldExtension}");
                if (File.Exists(oldPath))
                {
                    File.Delete(oldPath);
                }
            }

            var fileName = $"product-{productId}.{extension}";
            File.WriteAllBytes(Path.Combine(_directory, fileName), bytes);
            return $"/uploads/products/{fileName}?v={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string? DetectExtension(byte[] bytes, string? contentType)
    {
        if (bytes.Length >= 12 &&
            bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
            bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            return "webp";
        }

        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            return "png";
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "jpg";
        }

        if (bytes.Length >= 6 &&
            bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F')
        {
            return "gif";
        }

        return contentType?.ToLowerInvariant() switch
        {
            "image/webp" => "webp",
            "image/png" => "png",
            "image/jpeg" or "image/jpg" => "jpg",
            "image/gif" => "gif",
            _ => null
        };
    }
}
