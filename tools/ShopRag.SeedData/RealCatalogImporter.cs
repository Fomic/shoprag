using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopRag.Application.Search;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.DependencyInjection;
using ShopRag.Infrastructure.Persistence;
using ShopRag.Infrastructure.Search;

internal static class RealCatalogImporter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task ImportAsync(ShopDbContext dbContext, string path)
    {
        var snapshot = await ReadSnapshotAsync(path);

        await dbContext.Database.MigrateAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var products = snapshot.Products;
        var skus = products.Select(row => row.Sku).ToArray();
        var existingSkus = (await dbContext.Products.Where(product => skus.Contains(product.Sku))
            .Select(product => product.Sku).ToListAsync()).ToHashSet(StringComparer.Ordinal);
        var categories = await dbContext.Categories
            .Include(category => category.ProductTypes)
            .ThenInclude(type => type.AttributeDefinitions)
            .ToDictionaryAsync(category => category.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var group in products.Where(row => !existingSkus.Contains(row.Sku)).GroupBy(row => (row.Category, row.Type)))
        {
            if (!categories.TryGetValue(group.Key.Category, out var category))
            {
                category = new Category(group.Key.Category);
                dbContext.Categories.Add(category);
                categories.Add(category.Name, category);
            }

            var type = category.ProductTypes.SingleOrDefault(item => item.Name.Equals(group.Key.Type, StringComparison.OrdinalIgnoreCase));
            if (type is null)
            {
                type = new ProductType(category.Id, group.Key.Type);
                category.ProductTypes.Add(type);
                dbContext.ProductTypes.Add(type);
            }

            var definitions = type.AttributeDefinitions.ToDictionary(definition => definition.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var name in group.SelectMany(row => row.Attributes.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (definitions.ContainsKey(name)) continue;
                var definition = new ProductTypeAttributeDefinition(type.Id, name, isRequired: false, isFilterable: true);
                type.AttributeDefinitions.Add(definition);
                dbContext.Set<ProductTypeAttributeDefinition>().Add(definition);
                definitions.Add(name, definition);
            }

            foreach (var row in group)
            {
                var names = row.Attributes.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (definitions.Values.Any(definition => definition.IsRequired && !names.Contains(definition.Name)))
                    throw new InvalidDataException($"Product {row.Sku} is missing a required {type.Name} characteristic.");
                var product = new Product(row.Name, row.Description, row.Price, category.Id, row.Sku,
                    row.StockQuantity, productTypeId: type.Id, brand: row.Brand);
                product.ReplaceAttributes(row.Attributes.Select(pair => (definitions[pair.Key].Name, pair.Value)));
                dbContext.Products.Add(product);
            }
        }

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine($"{snapshot.Version}: added {products.Count - existingSkus.Count}, already present {existingSkus.Count}.");
    }

    public static async Task ApplyEnrichmentAsync(ShopDbContext dbContext, string connection, string basePath, string enrichedPath)
    {
        var baseline = await ReadSnapshotAsync(basePath);
        var enriched = await ReadSnapshotAsync(enrichedPath);
        if (enriched.BaseVersion != baseline.Version || enriched.Products.Count != baseline.Products.Count)
            throw new InvalidDataException("The enriched snapshot must reference the supplied baseline and retain all products.");
        await using (var baselineFile = File.OpenRead(basePath))
        {
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(baselineFile));
            if (!string.Equals(hash, enriched.BaseSnapshotSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The base snapshot does not match the enrichment's recorded SHA-256.");
        }

        var changes = CatalogChanges(baseline, enriched);
        await using var provider = BuildSearchProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        await using (var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            var skus = changes.Select(change => change.Enriched.Sku).ToArray();
            var products = await dbContext.Products.Where(product => skus.Contains(product.Sku))
                .Include(product => product.Attributes)
                .Include(product => product.Category)
                .Include(product => product.ProductType).ThenInclude(type => type!.AttributeDefinitions)
                .AsSplitQuery().ToDictionaryAsync(product => product.Sku);
            var updated = new List<Product>();
            var conflicts = 0;
            foreach (var change in changes)
            {
                var row = change.Enriched;
                if (!products.TryGetValue(row.Sku, out var product)
                    || !string.Equals(product.ProductType?.Name, row.Type, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(product.Category?.Name, row.Category, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Cannot match {row.Sku} to the existing product type and category.");

                var (changed, localEdits) = ApplySpecifications(dbContext, product, change);
                conflicts += localEdits;
                if (changed) updated.Add(product);
            }

            Console.WriteLine($"{enriched.Version}: preparing vectors for {updated.Count} updated products. Retained {conflicts} locally edited attribute values.");
            if (updated.Count > 0)
                await scope.ServiceProvider.GetRequiredService<ProductEmbeddingIndexer>().UpdateEmbeddingsAsync(updated, CancellationToken.None);
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        // Refresh on replay as well, so an interrupted Elasticsearch update can be retried.
        var documents = await scope.ServiceProvider.GetRequiredService<ElasticSearchService>().UpsertCatalogAsync(CancellationToken.None);
        Console.WriteLine($"Elasticsearch documents: {documents}.");
    }

    private static List<CatalogChange> CatalogChanges(CatalogSnapshot baseline, CatalogSnapshot enriched)
    {
        var oldRows = baseline.Products.ToDictionary(row => row.Sku, StringComparer.Ordinal);
        var changes = new List<CatalogChange>();
        foreach (var row in enriched.Products)
        {
            if (!oldRows.TryGetValue(row.Sku, out var old) || row.Name != old.Name || row.Brand != old.Brand
                || row.Category != old.Category || row.Type != old.Type || row.Source != old.Source || row.SourceRecord != old.SourceRecord
                || row.Price != old.Price || row.StockQuantity != old.StockQuantity || old.Attributes.Keys.Except(row.Attributes.Keys).Any())
                throw new InvalidDataException($"Enrichment changes the catalog identity or removes an attribute for {row.Sku}.");
            var attributes = row.Attributes.Where(pair => !old.Attributes.TryGetValue(pair.Key, out var value) || value != pair.Value).ToArray();
            if (attributes.Length > 0 || row.Description != old.Description)
                changes.Add(new CatalogChange(old, row, attributes));
        }
        return changes;
    }

    private static (bool Changed, int LocalEdits) ApplySpecifications(ShopDbContext dbContext, Product product, CatalogChange change)
    {
        var type = product.ProductType!;
        var definitions = type.AttributeDefinitions.ToDictionary(definition => definition.Name, StringComparer.OrdinalIgnoreCase);
        var attributes = product.Attributes.ToDictionary(attribute => attribute.Name, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        var localEdits = 0;
        foreach (var (name, value) in change.Attributes)
        {
            if (attributes.TryGetValue(name, out var attribute))
            {
                if (attribute.Value == value) continue;
                if (attribute.Value != change.Baseline.Attributes.GetValueOrDefault(name))
                {
                    localEdits++;
                    continue;
                }
                dbContext.Entry(attribute).Property(item => item.Value).CurrentValue = value;
            }
            else
            {
                if (!definitions.TryGetValue(name, out var definition))
                {
                    definition = new ProductTypeAttributeDefinition(type.Id, name, isRequired: false, isFilterable: true);
                    type.AttributeDefinitions.Add(definition);
                    dbContext.Set<ProductTypeAttributeDefinition>().Add(definition);
                    definitions.Add(name, definition);
                }
                var added = new ProductAttribute(product.Id, definition.Name, value);
                product.Attributes.Add(added);
                dbContext.ProductAttributes.Add(added);
            }
            changed = true;
        }
        if (localEdits == 0 && product.Description == change.Baseline.Description && product.Description != change.Enriched.Description)
        {
            dbContext.Entry(product).Property(item => item.Description).CurrentValue = change.Enriched.Description;
            changed = true;
        }
        return (changed, localEdits);
    }

    public static async Task RebuildIndexesAsync(string connection, bool elasticOnly)
    {
        await using var provider = BuildSearchProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        if (!elasticOnly)
        {
            Console.WriteLine("Building product embeddings.");
            var vectors = await scope.ServiceProvider.GetRequiredService<IProductEmbeddingIndexer>()
                .ReindexAllAsync(CancellationToken.None);
            Console.WriteLine($"Product embeddings: {vectors}.");
        }

        var documents = await scope.ServiceProvider.GetRequiredService<IElasticProductIndexer>()
            .ReindexAllAsync(CancellationToken.None);
        Console.WriteLine($"Elasticsearch documents: {documents}.");
    }

    private static ServiceProvider BuildSearchProvider(string connection)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(connection);
        services.AddSearchServices(configuration);
        return services.BuildServiceProvider();
    }

    private static async Task<CatalogSnapshot> ReadSnapshotAsync(string path)
    {
        await using var file = File.OpenRead(path);
        var snapshot = await JsonSerializer.DeserializeAsync<CatalogSnapshot>(file, JsonOptions)
            ?? throw new InvalidDataException("A catalog snapshot is required.");
        Validate(snapshot);
        return snapshot;
    }

    private static void Validate(CatalogSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot.Version) || snapshot.Products is null || snapshot.Products.Count == 0)
            throw new InvalidDataException("The snapshot needs a version and products.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in snapshot.Products)
        {
            if (!Valid(row.Sku, 100) || !row.Sku.StartsWith("REAL-", StringComparison.Ordinal) || !seen.Add(row.Sku)
                || !Valid(row.Name, 200) || !Valid(row.Description, 4000)
                || !Valid(row.Category, 120) || !Valid(row.Type, 120) || !Valid(row.Brand, 200)
                || row.Price <= 0 || row.StockQuantity < 0 || row.Attributes is null || row.Attributes.Count == 0
                || row.Attributes.Any(pair => !Valid(pair.Key, 100) || !Valid(pair.Value, 500))
                || row.Attributes.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != row.Attributes.Count
                || string.IsNullOrWhiteSpace(row.Source) || string.IsNullOrWhiteSpace(row.SourceRecord))
                throw new InvalidDataException($"Invalid or duplicate catalog row: {row.Sku}.");
        }
    }

    private static bool Valid(string? value, int maxLength) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maxLength && value == value.Trim();

    private sealed record CatalogSnapshot(string Version, List<CatalogRow> Products, string? BaseVersion, string? BaseSnapshotSha256);
    private sealed record CatalogChange(CatalogRow Baseline, CatalogRow Enriched, KeyValuePair<string, string>[] Attributes);
    private sealed record CatalogRow(string Sku, string Category, string Type, string Name, string Brand, string Description,
        decimal Price, int StockQuantity, Dictionary<string, string> Attributes, string Source, string SourceRecord);
}
