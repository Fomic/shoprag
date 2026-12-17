using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShopRag.Application.Assistant;
using ShopRag.Application.Search;
using ShopRag.Infrastructure.DependencyInjection;

internal static partial class EvaluationRunner
{
    private const int DefaultSeed = 1729;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0] is "--help" or "-h") { PrintUsage(); return args.Length == 0 ? 2 : 0; }
            var mode = args[0].ToLowerInvariant();
            if (mode is not ("search" or "assistant" or "assistant-prepare" or "assistant-run" or "assistant-review" or "assistant-score" or "assistant-recover"))
                throw new ArgumentException($"Unknown mode '{args[0]}'.");
            if (args.Length < 2) throw new ArgumentException("An input JSON file is required.");
            var inputPath = Path.GetFullPath(args[1]);
            var seed = GetIntOption(args, "--seed", DefaultSeed);
            var outputDirectory = Path.GetFullPath(GetOption(args, "--output-dir") ?? Directory.GetCurrentDirectory());
            Directory.CreateDirectory(outputDirectory);
            var root = FindRepositoryRoot();
            var config = LoadConfiguration(root);
            if (mode == "assistant-run") return await RunFrozenAssistantAsync(inputPath, outputDirectory, seed, args, config);
            if (mode == "assistant-recover") return await RecoverAssistantRunAsync(inputPath, outputDirectory, args, config);
            if (mode == "assistant-review") return await PrepareAssistantReviewAsync(inputPath, outputDirectory, seed, args);
            if (mode == "assistant-score") return await ScoreAssistantReviewAsync(inputPath, outputDirectory, args);
            var connection = config.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection in the environment before running evaluation.");
            if (mode == "assistant-prepare") return await FreezeAssistantStudyAsync(inputPath, outputDirectory, root, config, connection);
            return mode == "search"
                ? await RunSearchAsync(inputPath, outputDirectory, seed, args, config, connection)
                : await RunAssistantAsync(inputPath, outputDirectory, seed, config, connection);
        }
        catch (Exception exception) { Console.Error.WriteLine($"Evaluation failed: {exception.Message}"); return 1; }
    }

    private static async Task<int> RunAssistantAsync(string path, string output, int seed, IConfiguration config, string connection)
    {
        var cases = await ReadJsonAsync<List<AssistantQuestion>>(path) ?? throw new InvalidDataException("Assistant question JSON cannot be null.");
        if (cases.Count == 0 || cases.Any(item => string.IsNullOrWhiteSpace(item.Question))) throw new InvalidDataException("Provide non-empty questions.");
        await using var provider = BuildServices(config, connection, assistant: true);
        using var scope = provider.CreateScope();
        var assistant = scope.ServiceProvider.GetRequiredService<IAssistantService>();
        var rows = new List<AssistantRow>();
        foreach (var index in Shuffle(cases.Count, seed))
        {
            var item = cases[index];
            // Each run gets fresh conversation IDs so persisted history from a previous run cannot contaminate answers.
            var id = Guid.NewGuid();
            var result = await assistant.AskAsync(id, item.Question, CancellationToken.None);
            rows.Add(new AssistantRow(item.Question, id, result.Content, string.Join(";", result.Products.Select(product => product.ProductId))));
        }
        var file = Path.Combine(output, "assistant-results.csv");
        var csv = new StringBuilder("question,conversationId,answer,referencedProductIds,faithful,hallucinatedSpec,seed\n");
        foreach (var row in rows) csv.Append(Csv(row.Question)).Append(',').Append(Csv(row.ConversationId.ToString())).Append(',').Append(Csv(row.Answer)).Append(',').Append(Csv(row.References)).Append(",,").Append(seed).AppendLine();
        await File.WriteAllTextAsync(file, csv.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"Wrote {file}. Fill faithful and hallucinatedSpec with yes/no labels.");
        return 0;
    }

    private static ServiceProvider BuildServices(IConfiguration config, string connection, bool assistant)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Warning));
        services.AddInfrastructure(connection);
        services.AddSearchServices(config);
        if (assistant) services.AddAssistantServices(config);
        return services.BuildServiceProvider();
    }

    private static async Task<T?> ReadJsonAsync<T>(string path)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions);
    }

    private static IReadOnlyList<int> Shuffle(int count, int seed)
    {
        return Enumerable.Range(0, count)
            .Select(index => (Index: index, Key: SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}:{index}"))))
            .OrderBy(item => Convert.ToHexString(item.Key), StringComparer.Ordinal)
            .Select(item => item.Index)
            .ToArray();
    }

    private static IConfiguration LoadConfiguration(string root) => new ConfigurationBuilder().SetBasePath(root).AddJsonFile(Path.Combine("src", "ShopRag.Api", "appsettings.json"), optional: true).AddEnvironmentVariables().Build();
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ShopRag.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("Run this command from the repository or one of its subdirectories.");
    }
    private static string? GetOption(string[] args, string name) { var i = Array.FindIndex(args, item => item.Equals(name, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    private static int GetIntOption(string[] args, string name, int fallback)
    {
        if (!args.Contains(name, StringComparer.OrdinalIgnoreCase)) return fallback;
        return int.TryParse(GetOption(args, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number : throw new ArgumentException($"{name} requires an integer.");
    }
    private static string F(double value) => value.ToString("0.000000", CultureInfo.InvariantCulture);
    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    private static void PrintUsage()
    {
        Console.WriteLine("Search: dotnet run --project tools/ShopRag.Evaluation -- search queries.json [--output-dir out] [--seed 1729] [--top-k 10] [--trials 1] [--warmup-file warmup.json] [--min-relevant-grade 1] [--hybrid]");
        Console.WriteLine("Assistant: dotnet run --project tools/ShopRag.Evaluation -- assistant questions.json [--output-dir out] [--seed 1729]");
        Console.WriteLine("Assistant study: assistant-prepare study.json --output-dir out");
        Console.WriteLine("Assistant study: assistant-run out/frozen.json --provider ollama|gemini --set pilot|final|holdout|fresh --output-dir run [--seed 1729] [--start-trial 1] [--trials 1] [--probe]");
        Console.WriteLine("Assistant study: assistant-recover gemini-run/run.json --frozen out/frozen.json --output-dir recovery [--plan]");
        Console.WriteLine("Assistant study: assistant-review ollama-run/run.json --frozen out/frozen.json --output-dir review [--other gemini-run/run.json] [--seed 1729]");
        Console.WriteLine("Assistant study: assistant-score review/blind-review.csv --key review/review-key.json --output-dir scores");
        Console.WriteLine("Search format: [{\"id\":\"q1\",\"queryGroup\":\"exact\",\"productType\":\"Laptop\",\"query\":\"...\",\"relevantProducts\":[{\"sku\":\"SKU-1\",\"relevanceGrade\":3}]}]");
        Console.WriteLine("Assistant format: [{\"question\":\"...\"}]");
    }

    private sealed record AssistantQuestion(string Question);
    private sealed record AssistantRow(string Question, Guid ConversationId, string Answer, string References);
}
