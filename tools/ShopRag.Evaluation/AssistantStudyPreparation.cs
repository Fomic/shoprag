using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopRag.Application.Assistant;
using ShopRag.Infrastructure.Persistence;

internal static partial class EvaluationRunner
{
    private const int AssistantStudyVersion = 1;
    private static readonly JsonSerializerOptions StudyJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions StudyJsonLine = new(StudyJson) { WriteIndented = false };

    private static async Task<int> FreezeAssistantStudyAsync(string path, string output, string root,
        IConfiguration config, string connection)
    {
        var plan = await ReadJsonAsync<AssistantStudy>(path) ?? throw new InvalidDataException("Missing study plan.");
        ValidateAssistantStudy(plan);
        var catalogPath = Path.GetFullPath(plan.CatalogPath, root);
        var catalogHash = await FileSha256Async(catalogPath);
        if (!catalogHash.Equals(plan.CatalogSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The catalog snapshot SHA-256 differs from the study plan.");
        var catalog = await ReadJsonAsync<StudyCatalog>(catalogPath) ?? throw new InvalidDataException("Missing catalog.");
        var bySku = catalog.Products.ToDictionary(row => row.Sku, StringComparer.Ordinal);
        if (bySku.Count != plan.ProductCount) throw new InvalidDataException("Unexpected catalog size.");
        ValidateStudyCases(plan.Cases, bySku);

        var frozenAt = DateTimeOffset.UtcNow;
        var studyConfig = new ConfigurationBuilder().AddConfiguration(config).AddInMemoryCollection(
            new Dictionary<string, string?> {
                ["Elasticsearch:IndexName"] = plan.Index,
                ["Embedding:TokenizerType"] = plan.TokenizerType
            }).Build();
        await using var provider = BuildServices(studyConfig, connection, assistant: false);
        await using var scope = provider.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        if (database.Database.GetDbConnection().Database != plan.Database)
            throw new InvalidOperationException($"Use the dedicated study database '{plan.Database}'.");
        await VerifyAssistantCorpusAsync(database, bySku, frozenAt);
        var builder = scope.ServiceProvider.GetRequiredService<AssistantContextBuilder>();

        var frozen = new List<FrozenAssistantCase>(plan.Cases.Count);
        foreach (var item in plan.Cases)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var context = await builder.PrepareAsync(item.Question, plan.SearchEngine, plan.TopK, CancellationToken.None, frozenAt);
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var available = context.Products.Select(product => product.Sku).ToHashSet(StringComparer.Ordinal);
            var missingGroups = item.ExpectedSkuGroups.Where(group => !group.Any(available.Contains)).ToArray();
            var missingFacts = item.Facts.Select(fact => fact.Sku).Distinct().Where(sku => !available.Contains(sku)).ToArray();
            frozen.Add(new FrozenAssistantCase(item, context.SystemMessage, context.Products,
                PromptSha256(context.SystemMessage, item.Question, context.CatalogReply), elapsed, missingGroups, missingFacts,
                context.StructuredReply, context.Recommendation, context.CatalogReply));
        }

        var embeddingHash = await FileSha256Async(Path.GetFullPath(studyConfig["Embedding:ModelPath"]
            ?? "models/multilingual-e5-large-quantized.onnx", root));
        var tokenizerHash = await FileSha256Async(Path.GetFullPath(studyConfig["Embedding:TokenizerPath"]
            ?? "models/sentencepiece.bpe.model", root));
        var result = new FrozenAssistantStudy(AssistantStudyVersion, plan.Id, catalog.Version, catalogHash,
            await FileSha256Async(path), frozenAt, plan.Database, plan.Index, plan.SearchEngine, plan.TopK, plan.TokenizerType,
            embeddingHash, tokenizerHash, plan.Settings, frozen);
        await WriteStudyFileAsync(Path.Combine(output, "frozen.json"), result);
        Console.WriteLine($"Saved {frozen.Count} frozen prompts ({frozen.Count(row => row.GroundingComplete)} with all required catalog evidence).");
        return 0;
    }

    private static void ValidateAssistantStudy(AssistantStudy plan)
    {
        if (plan.Version != AssistantStudyVersion || string.IsNullOrWhiteSpace(plan.Id) || plan.ProductCount <= 0
            || string.IsNullOrWhiteSpace(plan.Database) || string.IsNullOrWhiteSpace(plan.Index)
            || plan.SearchEngine is not ("semantic" or "bm25" or AssistantContextBuilder.CatalogSearchEngine) || plan.TopK is < 1 or > 20
            || plan.Settings.Temperature is < 0 or > 2 || plan.Settings.MaxOutputTokens is < 1 or > 8192
            || plan.Settings.GeminiMaxOutputTokens is < 1 or > 8192
            || plan.Settings.OllamaContext < 1 || plan.Settings.OllamaBatch < 1
            || plan.Settings.TimeoutSeconds is < 1 or > 600
            || string.IsNullOrWhiteSpace(plan.Settings.OllamaModel) || string.IsNullOrWhiteSpace(plan.Settings.GeminiModel))
            throw new InvalidDataException("Invalid assistant study settings.");
    }

    private static void ValidateStudyCases(IReadOnlyList<AssistantStudyCase> cases, Dictionary<string, StudyCatalogProduct> catalog)
    {
        if (cases.Count(row => row.Set == "warmup") != 1 || !cases.Any(row => row.Set == "pilot") || !cases.Any(row => row.Set == "final")
            || cases.Select(row => row.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != cases.Count
            || cases.Select(row => row.Question.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != cases.Count)
            throw new InvalidDataException("Provide one warm-up question and distinct IDs and text in both measured sets.");

        foreach (var item in cases)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Question)
                || string.IsNullOrWhiteSpace(item.Expected) || string.IsNullOrWhiteSpace(item.Category)
                || item.Set is not ("warmup" or "pilot" or "final" or "holdout" or "fresh")
                || item.Group is not ("fact" or "compare" or "recommend" or "missing"))
                throw new InvalidDataException($"Invalid assistant question '{item.Id}'.");

            foreach (var group in item.ExpectedSkuGroups)
                if (group.Count == 0 || group.Distinct(StringComparer.Ordinal).Count() != group.Count
                    || group.Any(sku => !catalog.TryGetValue(sku, out var row) || row.Type != item.Category))
                    throw new InvalidDataException($"Question '{item.Id}' has a missing, duplicate or mismatched SKU.");

            foreach (var fact in item.Facts)
            {
                if (!catalog.TryGetValue(fact.Sku, out var product) || product.Type != item.Category
                    || string.IsNullOrWhiteSpace(fact.Field))
                    throw new InvalidDataException($"Question '{item.Id}' has invalid evidence for '{fact.Sku}'.");
                var value = fact.Field switch
                {
                    "$priceUah" => product.Price.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "$stockQuantity" => product.StockQuantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _ => product.Attributes.GetValueOrDefault(fact.Field)
                };
                if (value != fact.Value)
                    throw new InvalidDataException($"Question '{item.Id}' disagrees with the catalog on '{fact.Field}' for '{fact.Sku}'.");
            }
        }
    }

    private static async Task VerifyAssistantCorpusAsync(ShopDbContext database,
        Dictionary<string, StudyCatalogProduct> catalog, DateTimeOffset at)
    {
        var products = await database.Products.AsNoTracking().Include(product => product.Attributes)
            .Include(product => product.Category).Include(product => product.ProductType).AsSplitQuery().ToListAsync();
        if (products.Count != catalog.Count || products.Any(product => product.Embedding is not { Length: 1024 }))
            throw new InvalidDataException("The database does not match the complete vectorized catalog.");
        foreach (var product in products)
        {
            if (!catalog.TryGetValue(product.Sku, out var expected) || product.Name != expected.Name
                || product.Description != expected.Description || product.Brand != expected.Brand
                || !string.Equals(product.Category?.Name, expected.Category, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(product.ProductType?.Name, expected.Type, StringComparison.OrdinalIgnoreCase)
                || product.PriceAt(at) != expected.Price || product.StockQuantity != expected.StockQuantity
                || product.Attributes.Count != expected.Attributes.Count
                || product.Attributes.Any(attribute => expected.Attributes.GetValueOrDefault(attribute.Name) != attribute.Value))
                throw new InvalidDataException($"Study database product '{product.Sku}' differs from the catalog snapshot.");
        }
    }

    private static string PromptSha256(string system, string question, AssistantReply? catalogReply = null)
    {
        var input = catalogReply is null ? new[] { system, question } : [system, question, JsonSerializer.Serialize(catalogReply)];
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input))).ToLowerInvariant();
    }

    private static async Task<string> FileSha256Async(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();
    }

    private static async Task WriteStudyFileAsync<T>(string path, T content)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(stream, content, StudyJson);
        await stream.WriteAsync("\n"u8.ToArray());
    }

    private sealed record AssistantStudy(int Version, string Id, string CatalogPath, string CatalogSha256, int ProductCount,
        string Database, string Index, string SearchEngine, int TopK, string TokenizerType,
        AssistantStudySettings Settings, IReadOnlyList<AssistantStudyCase> Cases);

    private sealed record AssistantStudySettings(string OllamaModel, string OllamaDigest, int OllamaContext,
        int OllamaBatch, bool OllamaThink, string GeminiModel, float Temperature, int MaxOutputTokens, int TimeoutSeconds,
        int? GeminiMaxOutputTokens = null);

    private sealed record AssistantStudyCase(string Id, string Set, string Group, string Category, string Question,
        string Expected, IReadOnlyList<IReadOnlyList<string>> ExpectedSkuGroups, IReadOnlyList<StudyFact> Facts,
        string? BasedOn);

    private sealed record StudyFact(string Sku, string Field, string? Value);

    private sealed record FrozenAssistantStudy(int Version, string Id, string CatalogVersion, string CatalogSha256,
        string StudySha256, DateTimeOffset FrozenAtUtc, string Database, string Index, string SearchEngine, int TopK,
        string TokenizerType, string EmbeddingSha256, string TokenizerSha256, AssistantStudySettings Settings,
        IReadOnlyList<FrozenAssistantCase> Cases);

    private sealed record FrozenAssistantCase(AssistantStudyCase Item, string SystemMessage,
        IReadOnlyList<AssistantContextProduct> Products, string PromptSha256, double PreparationMs,
        IReadOnlyList<IReadOnlyList<string>> MissingSkuGroups, IReadOnlyList<string> MissingFactSkus, bool StructuredReply = false,
        AssistantRecommendation? Recommendation = null, AssistantReply? CatalogReply = null)
    {
        public bool GroundingComplete => MissingSkuGroups.Count == 0 && MissingFactSkus.Count == 0;
    }

    private sealed record StudyCatalog(string Version, IReadOnlyList<StudyCatalogProduct> Products);
    private sealed record StudyCatalogProduct(string Sku, string Name, string Brand, string Description, string Category,
        string Type, decimal Price, int StockQuantity, Dictionary<string, string> Attributes);
}
