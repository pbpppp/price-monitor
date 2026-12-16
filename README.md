# PriceMonitor

Веб-приложение на ASP.NET Core MVC (.NET 8) для сбора, хранения и сравнения цен на строительные материалы в трёх интернет-магазинах: УралИнтерьер (`uralint.ru`), Первый Стройцентр (`1-sc.ru`) и ТСК-групп (`etsk.ru`). Цены и история измерений хранятся в SQLite.

## Запуск

Требуется .NET 8 SDK.

```bash
dotnet restore
dotnet run --urls http://localhost:5080
```

Открыть `http://localhost:5080`. База данных `data/pricemonitor.db` создаётся автоматически при первом запуске; журнал `logs/collection.log` и каталог для изображений `wwwroot/uploads/products` — при первом сборе.

Демонстрационные товары и история за 11–16 декабря 2026 года:

```bash
dotnet run -- seed
```

Товары и ссылки добавляются в веб-интерфейсе. Сбор запускается кнопкой «Запустить сбор» или по расписанию; настройки расписания задаются на странице «Расписание». Скачанные изображения товаров сохраняются в `wwwroot/uploads/products`, журнал сбора — в `logs/collection.log`.

## Тесты

```bash
dotnet test PriceMonitor.sln
```

115 тестов NUnit. Workflow `.github/workflows/ci.yml` запускает сборку и тесты при push и pull request.

## Настройка

Параметры находятся в `appsettings.json`: строка подключения SQLite в `ConnectionStrings`, путь журнала, таймаут запроса и лимиты параллельных запросов в секции `Collection`. Для Первого Стройцентра цена за килограмм пересчитывается на вес упаковки из названия товара; цены за м², м³ и литр не пересчитываются и помечаются ошибкой.

## Структура

`Controllers`, `Models`, `Data`, `Services`, `ViewModels`, `Views`, `wwwroot` — стандартная MVC-структура; `tests/PriceMonitor.Tests` — тесты NUnit.
