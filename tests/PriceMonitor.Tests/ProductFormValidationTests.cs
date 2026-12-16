using System.ComponentModel.DataAnnotations;
using PriceMonitor.Data;
using PriceMonitor.Services;
using PriceMonitor.ViewModels;

namespace PriceMonitor.Tests;

[TestFixture]
public class ProductFormValidationTests
{
    private static ProductFormViewModel CreateValidForm()
    {
        return new ProductFormViewModel
        {
            Name = "Штукатурка гипсовая Knauf Rotband 30 кг",
            Description = "Тестовое описание",
            Links = new List<StoreLinkInput>
            {
                Link(1, "УралИнтерьер", DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/smesi/rotband/"),
                Link(2, "Первый Стройцентр", DbSeeder.FirstStroyCenterCode, "https://1-sc.ru/ekb/tovary/2995-rotband"),
                Link(3, "ТСК-групп", DbSeeder.TskGroupCode, "https://etsk.ru/product/153139/")
            }
        };
    }

    private static StoreLinkInput Link(int id, string name, string code, string? url)
    {
        return new StoreLinkInput
        {
            StoreId = id,
            StoreName = name,
            StoreCode = code,
            AllowedHosts = StoreUrlRules.AllowedHostsText(code),
            ExampleUrl = StoreUrlRules.ExampleUrl(code),
            Url = url
        };
    }

    private static List<ValidationResult> Validate(ProductFormViewModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    [Test]
    public void ValidForm_HasNoErrors()
    {
        var results = Validate(CreateValidForm());
        Assert.That(results, Is.Empty);
    }

    [TestCase("not-a-url", "полным адресом")]
    [TestCase("ftp://uralint.ru/file", "полным адресом")]
    [TestCase("https://uralint.ru.evil.example/catalog/", "должна вести на сайт uralint.ru")]
    [TestCase("https://1-sc.ru/ekb/tovary/1", "должна вести на сайт uralint.ru")]
    public void InvalidUrl_ReturnsValidationError(string url, string expectedMessagePart)
    {
        var form = CreateValidForm();
        form.Links[0].Url = url;

        var results = Validate(form);

        Assert.That(results, Is.Not.Empty);
        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains(expectedMessagePart));
    }

    [Test]
    public void WrongStoreDomain_ReportsStoreNameAndHost()
    {
        var form = CreateValidForm();
        form.Links[1].Url = "https://uralint.ru/catalog/item/";

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("Первый Стройцентр").And.Contains("1-sc.ru"));
    }

    [Test]
    public void EmptyLink_ReturnsRequiredMessage()
    {
        var form = CreateValidForm();
        form.Links[2].Url = "   ";

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("Укажите ссылку на товар в магазине «ТСК-групп»"));
    }

    [Test]
    public void DuplicateStore_ReturnsError()
    {
        var form = CreateValidForm();
        form.Links.Add(Link(1, "УралИнтерьер", DbSeeder.UralInteriorCode, "https://uralint.ru/catalog/other/"));

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("несколько ссылок"));
    }

    [Test]
    public void EmptyName_ReturnsRequiredError()
    {
        var form = CreateValidForm();
        form.Name = "";

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("Укажите название товара"));
    }

    [Test]
    public void ShortName_ReturnsLengthError()
    {
        var form = CreateValidForm();
        form.Name = "Я";

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("от 2 до 200 символов"));
    }

    [Test]
    public void TooLongDescription_ReturnsLengthError()
    {
        var form = CreateValidForm();
        form.Description = new string('а', 1001);

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("не должно превышать 1000 символов"));
    }

    [Test]
    public void TooLongUrl_ReturnsError()
    {
        var form = CreateValidForm();
        form.Links[0].Url = "https://uralint.ru/" + new string('a', 1000);

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("слишком длинная"));
    }

    [Test]
    public void EmptyLinksList_ReturnsError()
    {
        var form = CreateValidForm();
        form.Links.Clear();

        var results = Validate(form);

        Assert.That(results.Select(r => r.ErrorMessage), Has.Some.Contains("Не удалось определить список магазинов"));
    }
}
