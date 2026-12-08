
using System;
using System.IO;
using System.Linq;
using Core;
using Core.Abstractions;
using Core.Services;
using Core.Storage;
using Core.Events;
using Core.Notifications;
using Core.Reports;
using Core.Domain;

try
{
    // Вибір способу зберігання
    bool useFile = args.Contains("--file");

    // Визначення команди (ігноруємо --file)
    var command = args.FirstOrDefault(
        a => !a.StartsWith("--")) ?? "report-top";

    // Шлях до JSON-файлу
    string dataPath = Path.Combine(
        AppContext.BaseDirectory,
        "data",
        "catalog.json");

    // Створення необхідного сховища
    ICatalogStore store = useFile
        ? new FileCatalogStore(dataPath)
        : new InMemoryCatalogStore(SampleData.Products());

    // Створення обробників повідомлень
    string logPath = Path.Combine(
        AppContext.BaseDirectory,
        "logs",
        "app.log");

    INotificationSink[] sinks =
    {
        new ConsoleSink(),
        new FileSink(logPath)
    };

    // Передавання обробників у сервіс
    var service = new CatalogService(store, sinks);

    Directory.CreateDirectory(
        Path.GetDirectoryName(logPath)!);

    // Перший підписник: консоль і файл
    void OnCatalogChanged(
        object? sender,
        CatalogChangedEventArgs e)
    {
        var line =
            $"{e.At:HH:mm:ss} {e.Kind,-8} {e.Id} " +
            $"{e.Delta,4:+0;-0} → залишок {e.QuantityAfter}";

        Console.WriteLine(line);
    }

    // Підписка першого обробника
    service.Changed += OnCatalogChanged;

    // Другий підписник: лічильник подій
    int changes = 0;

    service.Changed += (_, _) => changes++;

    Console.WriteLine($"Сховище: {store.GetType().Name}");
    Console.WriteLine();

    // Додавання товару
    var created = service.Add(
        "SKU-101",
        "Кабель UTP cat6",
        "м",
        50);

    Console.WriteLine("Додано новий товар.");

    // Реєстрація надходження
    service.Receive(created.Id, 25);

    Console.WriteLine("Зареєстровано надходження: 25.");

    Console.WriteLine();
    Console.WriteLine($"Подій отримано: {changes}");

    // Виведення всіх товарів
    Console.WriteLine();
    Console.WriteLine("СПИСОК ТОВАРІВ:");

    foreach (var p in service.All())
    {
        Console.WriteLine(
            $"{p.Id} {p.Sku,-12} {p.Name,-25} {p.Quantity,5} {p.Unit}");
    }

    // Пошук товару
    var found = service.Find(created.Id);

    Console.WriteLine();
    Console.WriteLine(
        found != null
            ? $"Знайдено товар: {found.Name}"
            : "Товар не знайдено.");

    // Сценарій відмови
    Console.WriteLine();
    Console.WriteLine("ПЕРЕВІРКА ПОМИЛКИ:");

    try
    {
        service.Receive("UNKNOWN", 10);
    }
    catch (InvalidOperationException ex)
    {
        Console.WriteLine($"Помилка: {ex.Message}");
    }

    // Відписка першого обробника
    Console.WriteLine();
    Console.WriteLine("ВІДПИСКА ВІД ПОДІЇ:");

    service.Changed -= OnCatalogChanged;

    // Лямбда продовжує рахувати події
    service.Receive(created.Id, 5);

    Console.WriteLine("Виконано надходження після відписки.");
    Console.WriteLine($"Подій отримано: {changes}");

    // Пошук товарів за умовою через Func
    Console.WriteLine();
    Console.WriteLine("ПОШУК ТОВАРІВ З КІЛЬКІСТЮ МЕНШЕ 10:");

    var lowStock = service.FindAll(
        p => p.Quantity < 10);

    foreach (var product in lowStock)
    {
        Console.WriteLine(
            $"{product.Name}: {product.Quantity} {product.Unit}");
    }

    // ДОДАТКОВЕ ЗАВДАННЯ №2: ВИКОРИСТАННЯ ACTION
    Console.WriteLine();
    Console.WriteLine("ІМПОРТ ТОВАРІВ:");

    // Дані для імпорту
    string[] importRows =
    {
        "SKU-201;Миша Logitech;шт;10",
        "",
        "SKU-202;Клавіатура;шт;abc",
        "SKU-203;Монітор Samsung;шт;5",
        "SKU-204;Флешка 32GB;шт;15"
    };

    // Імпорт товарів
    int imported = service.Import(
        importRows,
        message => Console.WriteLine($"Пропущено: {message}")
    );

    Console.WriteLine(
        $"Успішно імпортовано товарів: {imported}");

    // ==========================================
    // ЛАБОРАТОРНА РОБОТА №7: ЗВІТИ ЧЕРЕЗ LINQ
    // ==========================================

    Console.WriteLine();
    Console.WriteLine("================================");
    Console.WriteLine("       ЗВІТИ ЧЕРЕЗ LINQ");
    Console.WriteLine("================================");
    Console.WriteLine();

    // Отримання товарів для звітів
    var items = service.All();

    switch (command)
    {
        // Звіт 1: Топ-5 товарів
        case "report-top":

            Console.WriteLine("ТОП-5 ТОВАРІВ ЗА КІЛЬКІСТЮ:");
            Console.WriteLine();

            Print(ReportService.TopByQuantity(items, 5));

            break;

        // Звіт 2: Товари з малим залишком
        case "report-low":

            Console.WriteLine("ТОВАРИ З МАЛИМ ЗАЛИШКОМ:");
            Console.WriteLine();

            Print(ReportService.LowStock(items, 10));

            break;

        // Звіт 3: Групування за одиницями
        case "report-groups":

            Console.WriteLine("ГРУПУВАННЯ ЗА ОДИНИЦЯМИ ВИМІРЮВАННЯ:");
            Console.WriteLine();

            foreach (var g in ReportService.ByUnit(items))
            {
                Console.WriteLine(
                    $"{g.Key,-6} позицій: {g.Count,3} " +
                    $"сумарно: {g.TotalQuantity,6}");
            }

            break;

        // Звіт 4: Загальна статистика
        case "report-sum":

            Console.WriteLine("ЗАГАЛЬНА СТАТИСТИКА:");
            Console.WriteLine();

            var t = ReportService.Totals(items);

            Console.WriteLine(
                $"Позицій: {t.Items}, " +
                $"всього: {t.Total}, " +
                $"середнє: {t.Average:F2}, " +
                $"максимум: {t.Max}");

            break;

        // Демонстрація відкладеного виконання
        case "report-demo":

            Console.WriteLine("ДЕМОНСТРАЦІЯ ВІДКЛАДЕНОГО ВИКОНАННЯ:");
            Console.WriteLine();

            var source = items.ToList();

            var query = source.Where(p => p.Quantity < 10);

            Console.WriteLine(
                $"Дефіцитних до змін: {query.Count()}");

            source.Add(Product.Create(
                "tmp00001",
                "SKU-999",
                "Скоба",
                "шт",
                3));

            Console.WriteLine(
                $"Дефіцитних після змін: {query.Count()}");

            var snapshot = query.ToList();

            source.Clear();

            Console.WriteLine(
                $"У знімку лишилось: {snapshot.Count}");

            break;

        default:

            Console.WriteLine("Доступні команди:");
            Console.WriteLine("report-top");
            Console.WriteLine("report-low");
            Console.WriteLine("report-groups");
            Console.WriteLine("report-sum");
            Console.WriteLine("report-demo");

            break;
    }

    // Метод виведення результатів звіту
    static void Print(IReadOnlyList<StockLine> lines)
    {
        foreach (var l in lines)
        {
            Console.WriteLine(
                $"{l.Sku,-10} {l.Name,-22} {l.Quantity,6} {l.Unit}");
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Критична помилка: {ex.Message}");
}
