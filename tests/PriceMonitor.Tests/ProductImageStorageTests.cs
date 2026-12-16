using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class ProductImageStorageTests
{
    private string _tempDir = null!;
    private ProductImageStorage _storage = null!;

    [SetUp]
    public void SetUp()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pricemonitor-images", Guid.NewGuid().ToString("N"));
        _storage = new ProductImageStorage(_tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Test]
    public void DetectExtension_RecognizesCommonImageFormats()
    {
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9Zp9sAAAAASUVORK5CYII=");
        Assert.That(ProductImageStorage.DetectExtension(png, "image/png"), Is.EqualTo("png"));
        Assert.That(ProductImageStorage.DetectExtension("RIFF0000WEBPVP8 "u8.ToArray(), "image/webp"), Is.EqualTo("webp"));
        Assert.That(ProductImageStorage.DetectExtension(new byte[] { 0xFF, 0xD8, 0xFF, 0x00 }, "image/jpeg"), Is.EqualTo("jpg"));
        Assert.That(ProductImageStorage.DetectExtension("GIF89a"u8.ToArray(), "image/gif"), Is.EqualTo("gif"));
        Assert.That(ProductImageStorage.DetectExtension("<html></html>"u8.ToArray(), "text/html"), Is.Null);
    }

    [Test]
    public void Save_CreatesFileAndReturnsVersionedUrl()
    {
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9Zp9sAAAAASUVORK5CYII=");

        var path = _storage.Save(42, png, "image/png");

        Assert.That(path, Does.StartWith("/uploads/products/product-42.png?v="));
        var file = Directory.GetFiles(_tempDir).Single();
        Assert.That(Path.GetFileName(file), Is.EqualTo("product-42.png"));
        Assert.That(File.ReadAllBytes(file), Is.EqualTo(png));
    }

    [Test]
    public void Save_ReplacesFileWithDifferentExtension()
    {
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9Zp9sAAAAASUVORK5CYII=");
        _storage.Save(7, png, "image/png");

        var webp = "RIFF0000WEBPVP8 "u8.ToArray();
        var path = _storage.Save(7, webp, "image/webp");

        Assert.That(path, Does.StartWith("/uploads/products/product-7.webp?v="));
        Assert.That(Directory.GetFiles(_tempDir).Select(Path.GetFileName), Is.EquivalentTo(new[] { "product-7.webp" }));
    }

    [Test]
    public void Save_RejectsNonImageContent()
    {
        var path = _storage.Save(1, "<html></html>"u8.ToArray(), "text/html");

        Assert.That(path, Is.Null);
        Assert.That(Directory.Exists(_tempDir), Is.False);
    }
}
