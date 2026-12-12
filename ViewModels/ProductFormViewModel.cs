using System.ComponentModel.DataAnnotations;

namespace PriceMonitor.ViewModels;

public class StoreLinkInput
{
    public int StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string StoreCode { get; set; } = string.Empty;
    public string ExampleUrl { get; set; } = string.Empty;
    public string AllowedHosts { get; set; } = string.Empty;
    public string? Url { get; set; }
}

public class ProductFormViewModel : IValidatableObject
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Укажите название товара.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Название должно содержать от 2 до 200 символов.")]
    [Display(Name = "Название товара")]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000, ErrorMessage = "Описание не должно превышать 1000 символов.")]
    [Display(Name = "Краткое описание")]
    public string? Description { get; set; }

    public List<StoreLinkInput> Links { get; set; } = new();

    public bool IsEdit => Id.HasValue;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Links.Count == 0 || Links.Any(l => l.StoreId <= 0))
        {
            yield return new ValidationResult("Не удалось определить список магазинов. Обновите страницу и попробуйте снова.", new[] { nameof(Links) });
            yield break;
        }

        var seenStores = new HashSet<int>();
        foreach (var link in Links)
        {
            var storeName = string.IsNullOrWhiteSpace(link.StoreName) ? "магазин" : link.StoreName;
            if (!seenStores.Add(link.StoreId))
            {
                yield return new ValidationResult($"Для магазина «{storeName}» указано несколько ссылок.", new[] { nameof(Links) });
                continue;
            }

            var url = link.Url?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                yield return new ValidationResult($"Укажите ссылку на товар в магазине «{storeName}».", new[] { nameof(Links) });
                continue;
            }

            if (url.Length > 1000)
            {
                yield return new ValidationResult($"Ссылка для магазина «{storeName}» слишком длинная (максимум 1000 символов).", new[] { nameof(Links) });
                continue;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                yield return new ValidationResult($"Ссылка для магазина «{storeName}» должна быть полным адресом, начинающимся с https://.", new[] { nameof(Links) });
                continue;
            }

            if (!Services.StoreUrlRules.IsAllowedHost(link.StoreCode, uri.Host))
            {
                yield return new ValidationResult(
                    $"Ссылка для магазина «{storeName}» должна вести на сайт {link.AllowedHosts}.",
                    new[] { nameof(Links) });
            }
        }
    }
}
