using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

internal static class SyntheticCatalogSeeder
{
    private const int DefaultProductCount = 2000;
    private const int DefaultSeed = 1729;
    private static readonly string[] Modifiers = ["Компактний", "Практичний", "Сучасний", "Легкий", "Міцний", "Універсальний", "Ергономічний", "Стильний", "Надійний", "Функціональний"];
    private static readonly string[] Colors = ["чорний", "білий", "графітовий", "синій", "зелений", "бежевий", "сірий", "коричневий", "бордовий", "оливковий"];
    private static readonly string[] Sizes = ["S", "M", "L", "універсальний", "компактний", "середній", "великий"];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static readonly CategoryTemplate[] Catalog =
    [
        new("Смартфони та аксесуари", ["смартфон", "чохол", "захисне скло", "зарядний пристрій", "кабель USB-C", "підставка для телефона"], ["полікарбонат", "алюміній", "силікон", "загартоване скло"], ["щоденного спілкування", "мобільної роботи", "захисту смартфона"], ["підтримка швидкого заряджання", "захист від подряпин", "компактний формат"], 180, 32000),
        new("Комп'ютерна техніка", ["бездротова миша", "клавіатура", "вебкамера", "USB-хаб", "підставка для ноутбука", "гарнітура"], ["пластик", "алюміній", "текстиль", "метал"], ["навчання та роботи", "домашнього офісу", "відеодзвінків"], ["підключення через USB-C", "регулювання висоти", "тиха робота"], 250, 28000),
        new("Побутова техніка", ["пилосос", "зволожувач повітря", "настільний вентилятор", "електрочайник", "праска", "очищувач повітря"], ["ABS-пластик", "нержавіюча сталь", "алюміній", "загартоване скло"], ["щоденного побуту", "догляду за оселею", "комфортного мікроклімату"], ["кілька режимів роботи", "автоматичне вимкнення", "знімний фільтр"], 700, 18000),
        new("Кухонне приладдя", ["каструля", "сковорода", "ніж кухонний", "дошка для нарізання", "форма для випікання", "контейнер для продуктів"], ["нержавіюча сталь", "боросилікатне скло", "бамбук", "харчовий силікон"], ["домашнього приготування", "випікання", "зберігання продуктів"], ["можна мити в посудомийній машині", "термостійка поверхня", "зручна ручка"], 120, 6500),
        new("Освітлення", ["настільна лампа", "торшер", "нічник", "стельовий світильник", "настінний бра", "LED-стрічка"], ["алюміній", "метал", "скло", "дерево"], ["робочого столу", "затишного вечірнього світла", "освітлення кімнати"], ["регулювання яскравості", "тепле LED-світло", "низьке енергоспоживання"], 300, 12500),
        new("Меблі", ["письмовий стіл", "офісне крісло", "книжкова полиця", "тумба", "складний стілець", "журнальний столик"], ["масив бука", "МДФ", "метал", "бамбук"], ["робочої зони", "невеликої квартири", "організації зберігання"], ["регульована висота", "складана конструкція", "міцний каркас"], 900, 26000),
        new("Текстиль для дому", ["бавовняна постільна білизна", "плед", "рушник", "декоративна наволочка", "штора", "скатертина"], ["бавовна", "льон", "мікрофібра", "бавовняний сатин"], ["спальні", "вітальні", "щоденного домашнього використання"], ["приємна на дотик тканина", "машинне прання", "стійке фарбування"], 180, 5400),
        new("Товари для краси", ["фен", "щітка для волосся", "електричний тример", "косметичне дзеркало", "манікюрний набір", "дорожній органайзер"], ["ABS-пластик", "нержавіюча сталь", "силікон", "скло"], ["домашнього догляду", "подорожей", "щоденного укладання"], ["кілька температурних режимів", "компактний корпус", "зручне зберігання"], 150, 8900),
        new("Догляд за здоров'ям", ["електронний термометр", "тонометр", "масажер", "зволожувач для кімнати", "грілка", "контейнер для таблеток"], ["медичний пластик", "силікон", "бавовна", "нержавіюча сталь"], ["домашнього контролю самопочуття", "відпочинку", "щоденного догляду"], ["зручний дисплей", "автоматичне вимкнення", "компактне зберігання"], 100, 7200),
        new("Спорт і туризм", ["термос", "туристичний ліхтар", "килимок для фітнесу", "пляшка для води", "рюкзак", "комплект еспандерів"], ["нержавіюча сталь", "поліестер", "EVA-піна", "алюміній"], ["тренувань", "коротких подорожей", "активного відпочинку"], ["легка конструкція", "водонепроникна тканина", "зручне транспортування"], 160, 9800),
        new("Товари для дітей", ["дитячий рюкзак", "набір дерев'яних кубиків", "нічник", "пляшка для води", "м'яка іграшка", "набір для малювання"], ["бавовна", "дерево", "харчовий силікон", "безпечний пластик"], ["прогулянок", "творчих занять", "дитячої кімнати"], ["заокруглені краї", "простий догляд", "легка вага"], 140, 6400),
        new("Одяг", ["бавовняна футболка", "худі", "сорочка", "спортивні штани", "легка куртка", "шарф"], ["бавовна", "льон", "поліестер", "вовняна суміш"], ["щоденного гардероба", "прогулянок", "прохолодної погоди"], ["зручний крій", "м'яка тканина", "легкий догляд"], 240, 8200),
        new("Взуття", ["кросівки", "домашні капці", "черевики", "сандалі", "міські кеди", "гумові чоботи"], ["натуральна шкіра", "текстиль", "замша", "синтетичний матеріал"], ["міських прогулянок", "дому", "активного дня"], ["гнучка підошва", "м'яка устілка", "зручна застібка"], 500, 12500),
        new("Сад і город", ["секатор", "садові рукавички", "лійка", "набір для розсади", "садовий ліхтар", "шланг для поливу"], ["нержавіюча сталь", "поліпропілен", "бавовна", "гума"], ["догляду за рослинами", "роботи на присадибній ділянці", "поливу"], ["зручна рукоятка", "стійкість до вологи", "легке очищення"], 90, 4600),
        new("Автотовари", ["автомобільний тримач телефона", "компресор", "органайзер у багажник", "автомобільний зарядний пристрій", "щітка для салону", "аварійний ліхтар"], ["ABS-пластик", "алюміній", "гума", "поліестер"], ["поїздок містом", "подорожей автомобілем", "порядку в салоні"], ["живлення від USB-C", "компактне зберігання", "надійне кріплення"], 160, 8900)
    ];

    public static async Task SeedAsync(ShopDbContext dbContext, string[] args)
    {
        var count = ReadInt(args, "--count", DefaultProductCount);
        var seed = ReadInt(args, "--seed", DefaultSeed);
        if (count < 2000) throw new ArgumentOutOfRangeException("--count", "The synthetic catalog must contain at least 2000 products.");
        if (seed < 0) throw new ArgumentOutOfRangeException("--seed", "Seed must be zero or greater.");

        var categories = new Dictionary<string, Category>(StringComparer.Ordinal);
        foreach (var template in Catalog)
        {
            var category = await dbContext.Categories.SingleOrDefaultAsync(item => item.Name == template.Name);
            if (category is null)
            {
                category = new Category(template.Name);
                dbContext.Categories.Add(category);
            }
            categories.Add(template.Name, category);
        }
        await dbContext.SaveChangesAsync();

        var productTypeIds = new Dictionary<(string Category, string Name), Guid>();
        foreach (var template in Catalog)
        foreach (var name in template.ProductTypes)
        {
            var categoryId = categories[template.Name].Id;
            var type = await dbContext.ProductTypes.Include(item => item.AttributeDefinitions)
                .SingleOrDefaultAsync(item => item.CategoryId == categoryId && item.Name == name);
            if (type is null)
            {
                type = new ProductType(categoryId, name);
                foreach (var attributeName in new[] { "Матеріал", "Колір", "Розмір", "Особливість", "Призначення" })
                    type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, attributeName, false, true));
                dbContext.ProductTypes.Add(type);
            }
            productTypeIds[(template.Name, name)] = type.Id;
        }
        await dbContext.SaveChangesAsync();

        var prefix = $"SYN-{seed:D6}-";
        var existingProducts = await dbContext.Products.Where(product => product.Sku.StartsWith(prefix))
            .ToDictionaryAsync(product => product.Sku);
        var createdCount = 0;
        var baseDate = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < count; index++)
        {
            var random = new Random(unchecked(seed * 397 ^ index));
            var template = Catalog[index % Catalog.Length];
            var productType = Pick(random, template.ProductTypes);
            var modifier = Pick(random, Modifiers);
            var color = Pick(random, Colors);
            var material = Pick(random, template.Materials);
            var usage = Pick(random, template.Uses);
            var feature = Pick(random, template.Features);
            var size = Pick(random, Sizes);
            var sku = $"{prefix}{index + 1:D6}";
            if (existingProducts.TryGetValue(sku, out var existingProduct))
            {
                existingProduct.AssignProductType(productTypeIds[(template.Name, productType)]);
                continue;
            }

            var title = $"{modifier} {productType} {color} · серія {index + 1:D4}";
            var description = $"{productType} для {usage}. Модель виконана з матеріалу «{material}» у {color} кольорі. {feature}. Підійде для щоденного використання та стане практичним вибором для дому чи подорожей.";
            var price = random.Next(template.MinimumPrice, template.MaximumPrice + 1);
            var product = new Product(title, description, price, categories[template.Name].Id, sku, random.Next(0, 81), baseDate.AddMinutes(index), productTypeIds[(template.Name, productType)]);
            product.Attributes.Add(new ProductAttribute(product.Id, "Матеріал", material));
            product.Attributes.Add(new ProductAttribute(product.Id, "Колір", color));
            product.Attributes.Add(new ProductAttribute(product.Id, "Розмір", size));
            product.Attributes.Add(new ProductAttribute(product.Id, "Особливість", feature));
            product.Attributes.Add(new ProductAttribute(product.Id, "Призначення", usage));
            dbContext.Products.Add(product);
            createdCount++;
        }

        await dbContext.SaveChangesAsync();
        var queryPath = GetOption(args, "--queries-output") ?? Path.Combine(FindRepositoryRoot(), "tools", "ShopRag.Evaluation", "queries.draft.json");
        queryPath = Path.GetFullPath(queryPath);
        Directory.CreateDirectory(Path.GetDirectoryName(queryPath)!);
        var queries = Catalog.SelectMany(template => new[]
        {
            new DraftQuery($"Які товари з категорії «{template.Name}» підійдуть для {template.Uses[0]}?", []),
            new DraftQuery($"Потрібен {template.ProductTypes[0]} з характеристикою «{template.Features[0]}». Що є в каталозі?", [])
        }).ToArray();
        await File.WriteAllTextAsync(queryPath, JsonSerializer.Serialize(queries, JsonOptions));
        Console.WriteLine($"Synthetic seed {seed}: added {createdCount} products; skipped {count - createdCount} existing SKUs.");
        Console.WriteLine($"Ensured {Catalog.Length} synthetic categories and wrote {queries.Length} unreviewed query drafts to {queryPath}.");
    }

    // The original catalog migration placed old demo products into the generic "Інше" type.
    // Repair only recognizable generated/demo records, retaining their current prices, stock and vectors.
    public static async Task RepairProductTypesAsync(ShopDbContext dbContext)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var products = await dbContext.Products.Include(product => product.Category).Include(product => product.ProductType)
            .Include(product => product.Attributes).Where(product => product.ProductType == null || product.ProductType.Name == "Інше")
            .ToListAsync();
        var demo = new Dictionary<string, string>
        {
            ["DEMO-CUP-01"] = "Чашки", ["DEMO-THROW-01"] = "Пледи",
            ["DEMO-CARD-01"] = "Кардхолдери", ["DEMO-LAMP-01"] = "Настільні лампи"
        };
        var types = await dbContext.ProductTypes.Include(type => type.AttributeDefinitions).ToListAsync();
        var updated = 0;
        foreach (var product in products)
        {
            string? typeName = demo.GetValueOrDefault(product.Sku);
            if (typeName is null && System.Text.RegularExpressions.Regex.IsMatch(product.Sku, "^SYN-[0-9]{6}-[0-9]{6}$"))
            {
                var template = Catalog.SingleOrDefault(template => template.Name == product.Category?.Name);
                typeName = template?.ProductTypes.SingleOrDefault(name => product.Name.Contains($" {name} ", StringComparison.OrdinalIgnoreCase));
            }
            if (typeName is null) continue;
            var type = types.SingleOrDefault(type => type.CategoryId == product.CategoryId && type.Name == typeName);
            if (type is null)
            {
                type = new ProductType(product.CategoryId, typeName);
                foreach (var name in product.Attributes.Select(attribute => attribute.Name).Distinct())
                    type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, name, false, true));
                dbContext.ProductTypes.Add(type);
                types.Add(type);
            }
            var embedding = product.Embedding;
            product.AssignProductType(type.Id);
            // ProductEmbeddingIndexer currently embeds name, description, category and attributes, all unchanged here.
            product.SetEmbedding(embedding);
            updated++;
        }
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine($"Assigned specific types to {updated} existing demo products. Prices, stock, attributes and embeddings retained.");
    }

    private static string Pick(Random random, IReadOnlyList<string> values) => values[random.Next(values.Count)];
    private static int ReadInt(string[] args, string name, int fallback) => int.TryParse(GetOption(args, name), out var value) ? value : fallback;
    private static string? GetOption(string[] args, string name)
    {
        var position = Array.FindIndex(args, value => value.Equals(name, StringComparison.OrdinalIgnoreCase));
        return position >= 0 && position + 1 < args.Length ? args[position + 1] : null;
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ShopRag.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("Run this tool from the repository or one of its subdirectories.");
    }

    private sealed record CategoryTemplate(string Name, string[] ProductTypes, string[] Materials, string[] Uses, string[] Features, int MinimumPrice, int MaximumPrice);
    private sealed record DraftQuery(string Query, IReadOnlyList<object> RelevantProducts);
}
