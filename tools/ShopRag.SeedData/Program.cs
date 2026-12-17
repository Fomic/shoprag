// See https://aka.ms/new-console-template for more information
using Microsoft.EntityFrameworkCore;
using Pgvector.EntityFrameworkCore;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
if (!string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Demo data can only be seeded when ASPNETCORE_ENVIRONMENT=Development.");
}

var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings__DefaultConnection must be configured.");
var options = new DbContextOptionsBuilder<ShopDbContext>()
    .UseNpgsql(connectionString, postgres => postgres.UseVector())
    .Options;

await using var dbContext = new ShopDbContext(options);

if (args is ["--import-real-catalog", var snapshotPath])
{
    await RealCatalogImporter.ImportAsync(dbContext, snapshotPath);
    return;
}

if (args is ["--apply-catalog-enrichment", var basePath, var enrichedPath])
{
    await RealCatalogImporter.ApplyEnrichmentAsync(dbContext, connectionString, basePath, enrichedPath);
    return;
}

if (args is ["--rebuild-catalog-indexes"] or ["--rebuild-catalog-indexes", "--elastic-only"])
{
    await RealCatalogImporter.RebuildIndexesAsync(connectionString, args.Length == 2);
    return;
}

await dbContext.Database.MigrateAsync();

if (args.Contains("--repair-product-types"))
{
    await SyntheticCatalogSeeder.RepairProductTypesAsync(dbContext);
    return;
}

var categories = new Dictionary<string, Category>();
foreach (var categoryName in new[] { "Дім і затишок", "Аксесуари", "Електроніка" })
{
    var category = await dbContext.Categories.SingleOrDefaultAsync(item => item.Name == categoryName);
    if (category is null)
    {
        category = new Category(categoryName);
        dbContext.Categories.Add(category);
    }
    categories.Add(categoryName, category);
}
await dbContext.SaveChangesAsync();

var demoTypes = new Dictionary<string, ProductType>();
foreach (var pair in new[] { (Category: "Дім і затишок", Type: "Посуд"), (Category: "Дім і затишок", Type: "Текстиль"), (Category: "Аксесуари", Type: "Гаманці та кардхолдери"), (Category: "Електроніка", Type: "Освітлення") })
{
    var categoryId = categories[pair.Category].Id;
    var type = await dbContext.ProductTypes.SingleOrDefaultAsync(item => item.CategoryId == categoryId && item.Name == pair.Type);
    if (type is null)
    {
        type = new ProductType(categoryId, pair.Type);
        type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, "Матеріал", false, true));
        if (pair.Type == "Освітлення") type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, "Світло", false, true));
        dbContext.ProductTypes.Add(type);
    }
    demoTypes.Add(pair.Type, type);
}
await dbContext.SaveChangesAsync();

var demoProducts = new[]
{
    new { Name = "Керамічна чашка", Description = "Мінімалістична чашка ручної роботи для щоденних напоїв.", Price = 329m, Category = "Дім і затишок", Type = "Посуд", Sku = "DEMO-CUP-01", Stock = 18, Attribute = ("Матеріал", "Кераміка") },
    new { Name = "Лляний плед", Description = "Легкий плед із натурального льону для дому та подорожей.", Price = 1490m, Category = "Дім і затишок", Type = "Текстиль", Sku = "DEMO-THROW-01", Stock = 7, Attribute = ("Матеріал", "Льон") },
    new { Name = "Шкіряний кардхолдер", Description = "Компактний кардхолдер із натуральної шкіри.", Price = 890m, Category = "Аксесуари", Type = "Гаманці та кардхолдери", Sku = "DEMO-CARD-01", Stock = 12, Attribute = ("Матеріал", "Шкіра") },
    new { Name = "Настільна лампа", Description = "Лаконічна LED-лампа з теплим світлом для робочого столу.", Price = 2190m, Category = "Електроніка", Type = "Освітлення", Sku = "DEMO-LAMP-01", Stock = 5, Attribute = ("Світло", "Тепле LED") }
};

foreach (var item in demoProducts)
{
    var existingProduct = await dbContext.Products.SingleOrDefaultAsync(product => product.Sku == item.Sku);
    if (existingProduct is not null)
    {
        existingProduct.AssignProductType(demoTypes[item.Type].Id);
        continue;
    }
    var product = new Product(item.Name, item.Description, item.Price, categories[item.Category].Id, item.Sku, item.Stock, productTypeId: demoTypes[item.Type].Id);
    product.Attributes.Add(new ProductAttribute(product.Id, item.Attribute.Item1, item.Attribute.Item2));
    dbContext.Products.Add(product);
}

await dbContext.SaveChangesAsync();
await SyntheticCatalogSeeder.SeedAsync(dbContext, args);
Console.WriteLine("Development demo and synthetic catalog are ready. Synthetic query labels are an unreviewed draft, not ground truth.");
