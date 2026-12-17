using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopRag.Application.Assistant;
using ShopRag.Infrastructure.DependencyInjection;

internal static partial class EvaluationRunner
{
    private static async Task<int> RunFrozenAssistantAsync(string path, string output, int seed,
        string[] args, IConfiguration config)
    {
        var providerName = GetOption(args, "--provider") ?? throw new ArgumentException("Select --provider ollama or gemini.");
        if (providerName is not ("ollama" or "gemini")) throw new ArgumentException("Unknown assistant provider.");
        var set = GetOption(args, "--set") ?? throw new ArgumentException("Select --set pilot, final, holdout or fresh.");
        if (set is not ("pilot" or "final" or "holdout" or "fresh")) throw new ArgumentException("Unknown question set.");
        var trials = GetIntOption(args, "--trials", 1);
        var firstTrial = GetIntOption(args, "--start-trial", 1);
        if (trials is < 1 or > 5 || firstTrial is < 1 or > 5 || firstTrial + trials > 6)
            throw new ArgumentException("Trial numbering must stay between 1 and 5.");
        var probe = args.Contains("--probe", StringComparer.OrdinalIgnoreCase);
        var study = await ReadJsonAsync<FrozenAssistantStudy>(path) ?? throw new InvalidDataException("Missing frozen study.");
        if (study.Version != AssistantStudyVersion || study.Cases.Any(row =>
            row.PromptSha256 != PromptSha256(row.SystemMessage, row.Item.Question, row.CatalogReply)))
            throw new InvalidDataException("A frozen prompt failed its integrity check.");
        var cases = study.Cases.Where(row => row.Item.Set == set).ToArray();
        if (cases.Length == 0) throw new InvalidDataException($"No questions in set '{set}'.");
        var warmup = study.Cases.Single(row => row.Item.Set == "warmup");
        var frozenHash = await FileSha256Async(path);
        var settings = study.Settings;
        var sourceHashes = await AssistantRunSourceHashesAsync();
        var tariff = providerName == "gemini" ? TariffFor(settings.GeminiModel) : null;

        using var ollama = new HttpClient { BaseAddress = new Uri(config["Llm:Ollama:Endpoint"] ?? "http://localhost:11434"),
            Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds) };
        await using var geminiServices = providerName == "gemini" ? BuildStudyGemini(config, settings.GeminiModel) : null;
        var gemini = geminiServices?.GetRequiredService<IChatClient>();
        var runtime = providerName == "ollama" ? await ReadOllamaRuntimeAsync(ollama, settings) : null;
        var started = DateTimeOffset.UtcNow;
        var resultsPath = Path.Combine(output, "answers.jsonl");
        var manifestPath = Path.Combine(output, "run.json");
        if (File.Exists(resultsPath) || File.Exists(manifestPath)) throw new IOException($"The run already exists in '{output}'.");
        await WriteStudyFileAsync(Path.Combine(output, "run-start.json"), new
        {
            study.Id, Set = set, Provider = providerName, FrozenSha256 = frozenHash, study.CatalogSha256,
            Seed = seed, Trials = trials, FirstTrial = firstTrial, Probe = probe, StartedUtc = started, Settings = settings, Ollama = runtime,
            SourceHashes = sourceHashes, GeminiTariff = tariff
        });
        var rows = new List<AssistantStudyRow>();
        await using (var file = new FileStream(resultsPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        await using (var writer = new StreamWriter(file, new UTF8Encoding(false)) { AutoFlush = true })
        {
            var first = await MeasureAssistantCaseAsync(warmup, 0, seed, settings, ollama, gemini);
            rows.Add(first);
            await writer.WriteLineAsync(JsonSerializer.Serialize(first, StudyJsonLine));
            if (first.Error is null && !probe)
            {
                for (var trial = firstTrial; trial < firstTrial + trials; trial++)
                    foreach (var index in Shuffle(cases.Length, unchecked(seed + trial - 1)))
                    {
                        var run = await MeasureAssistantCaseAsync(cases[index], trial, seed, settings, ollama, gemini);
                        rows.Add(run);
                        await writer.WriteLineAsync(JsonSerializer.Serialize(run, StudyJsonLine));
                    }
            }
        }

        var measured = rows.Where(row => row.Trial > 0).ToArray();
        var finalRuntime = runtime is null ? null : await TryReadOllamaAllocationAsync(ollama, settings.OllamaModel);
        var status = rows[0].Error is not null ? "warmup-failed" : probe ? "probe"
            : measured.Any(row => row.Error is not null) ? "completed-with-errors" : "complete";
        var usage = new AssistantRunUsage(SummarizeUsage(rows, tariff is not null),
            SummarizeUsage([rows[0]], tariff is not null), SummarizeUsage(measured, tariff is not null));
        var manifest = new AssistantRun(AssistantStudyVersion, study.Id, set, providerName,
            providerName == "ollama" ? settings.OllamaModel : settings.GeminiModel, frozenHash, study.CatalogSha256,
            seed, trials, status, started, DateTimeOffset.UtcNow, Path.GetFileName(resultsPath), settings, runtime,
            finalRuntime, rows[0].ElapsedMs, measured.Length, measured.Count(row => row.Error is not null),
            RuntimeInformation.OSDescription, RuntimeInformation.FrameworkDescription,
            SummarizeAssistantLatencies(measured), sourceHashes, tariff, usage,
            measured.Count(row => row.AnswerSource == "catalog"),
            SummarizeAssistantLatencies(measured.Where(row => row.AnswerSource != "catalog").ToArray()), firstTrial);
        await WriteStudyFileAsync(manifestPath, manifest);
        Console.WriteLine($"{providerName}: {status}. Recorded {measured.Length} measured requests in {manifestPath}.");
        return status is "warmup-failed" or "completed-with-errors" ? 1 : 0;
    }

    private static ServiceProvider BuildStudyGemini(IConfiguration config, string model)
    {
        if (string.IsNullOrWhiteSpace(config["Llm:Gemini:ApiKey"]))
            throw new InvalidOperationException("Set Llm__Gemini__ApiKey in the current environment to enable Gemini.");
        var providerConfig = new ConfigurationBuilder().AddConfiguration(config).AddInMemoryCollection(
            new Dictionary<string, string?> { ["Llm:Provider"] = "Gemini", ["Llm:Gemini:Model"] = model }).Build();
        return new ServiceCollection().AddAssistantServices(providerConfig).BuildServiceProvider();
    }

    private static async Task<AssistantStudyRow> MeasureAssistantCaseAsync(FrozenAssistantCase entry,
        int trial, int seed, AssistantStudySettings settings, HttpClient ollama, IChatClient? gemini)
    {
        var started = Stopwatch.GetTimestamp();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            // Exercise the configured provider on the warm-up even when the storefront can answer it directly.
            if (trial > 0 && entry.CatalogReply is { } direct)
            {
                var skus = entry.Products.ToDictionary(row => row.ProductId, row => row.Sku);
                return new AssistantStudyRow(entry.Item.Id, entry.Item.Set, entry.Item.Group, entry.Item.Category,
                    trial, entry.PromptSha256, entry.GroundingComplete, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    null, direct.Content, direct.Products.Select(link => skus[link.ProductId]).ToArray(), null, "catalog");
            }
            var output = gemini is null
                ? await GenerateOllamaAsync(ollama, entry, settings, seed, deadline.Token)
                : await GenerateGeminiAsync(gemini, entry, settings, seed, deadline.Token);
            var latency = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (string.IsNullOrWhiteSpace(output.RawAnswer))
                return new AssistantStudyRow(entry.Item.Id, entry.Item.Set, entry.Item.Group, entry.Item.Category,
                    trial, entry.PromptSha256, entry.GroundingComplete, latency, output, null, [], "empty-response");
            var answer = entry.StructuredReply ? AssistantReplyText.ParseStructured(output.RawAnswer, entry.Products, entry.Recommendation)
                : AssistantReplyText.Parse(output.RawAnswer, entry.Products);
            if (answer is null)
                return new AssistantStudyRow(entry.Item.Id, entry.Item.Set, entry.Item.Group, entry.Item.Category,
                    trial, entry.PromptSha256, entry.GroundingComplete, latency, output, null, [], "invalid-structured-response");
            var byId = entry.Products.ToDictionary(row => row.ProductId, row => row.Sku);
            return new AssistantStudyRow(entry.Item.Id, entry.Item.Set, entry.Item.Group, entry.Item.Category,
                trial, entry.PromptSha256, entry.GroundingComplete, latency, output, answer.Content,
                answer.Products.Select(reference => byId[reference.ProductId]).ToArray(), null);
        }
        catch (Exception error)
        {
            // HTTP client exception messages can include request URLs or credentials.
            var reason = error is OperationCanceledException ? "timeout"
                : error is HttpRequestException { StatusCode: { } status } ? $"http-{(int)status}"
                : error.GetType().Name;
            return new AssistantStudyRow(entry.Item.Id, entry.Item.Set, entry.Item.Group, entry.Item.Category,
                trial, entry.PromptSha256, entry.GroundingComplete, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                null, null, [], reason);
        }
    }

    private static async Task<AssistantGeneration> GenerateOllamaAsync(HttpClient client, FrozenAssistantCase row,
        AssistantStudySettings settings, int seed, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("api/chat", new
        {
            model = settings.OllamaModel,
            think = settings.OllamaThink,
            stream = false,
            keep_alive = "15m",
            format = row.StructuredReply ? AssistantReplyText.StructuredSchema : (JsonElement?)null,
            options = new
            {
                num_ctx = settings.OllamaContext,
                num_batch = settings.OllamaBatch,
                num_predict = settings.MaxOutputTokens,
                temperature = settings.Temperature,
                seed
            },
            messages = new[] { new { role = "system", content = row.SystemMessage },
                new { role = "user", content = row.Item.Question } }
        }, token);
        response.EnsureSuccessStatusCode();
        var reply = await response.Content.ReadFromJsonAsync<OllamaStudyReply>(cancellationToken: token)
            ?? throw new InvalidDataException("Ollama returned no chat data.");
        return new AssistantGeneration(reply.Message?.Content, reply.Model, reply.DoneReason, reply.PromptEvalCount,
            reply.EvalCount, reply.PromptEvalCachedCount, Milliseconds(reply.LoadDuration), Milliseconds(reply.TotalDuration),
            Milliseconds(reply.PromptEvalDuration), Milliseconds(reply.EvalDuration));
    }

    private static async Task<AssistantGeneration> GenerateGeminiAsync(IChatClient client, FrozenAssistantCase row,
        AssistantStudySettings settings, int seed, CancellationToken token)
    {
        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.System, row.SystemMessage), new ChatMessage(ChatRole.User, row.Item.Question)],
            new ChatOptions
            {
                MaxOutputTokens = settings.GeminiMaxOutputTokens ?? settings.MaxOutputTokens,
                Temperature = settings.Temperature,
                Seed = seed,
                ResponseFormat = row.StructuredReply ? AssistantReplyText.StructuredFormat : null
            }, token);
        var usage = ReadGeminiMetering(response, TariffFor(settings.GeminiModel));
        return new AssistantGeneration(response.Text, response.ModelId, response.FinishReason?.ToString(),
            usage.PromptTokens, usage.BillableOutputTokens, usage.CachedPromptTokens, null, null, null, null, usage);
    }

    private static async Task<AssistantOllamaRuntime> ReadOllamaRuntimeAsync(HttpClient client, AssistantStudySettings settings)
    {
        var models = await client.GetFromJsonAsync<OllamaModelList>("api/tags")
            ?? throw new InvalidDataException("Ollama did not report its installed models.");
        var model = models.Models.SingleOrDefault(item => item.Name == settings.OllamaModel);
        if (model?.Digest != settings.OllamaDigest)
            throw new InvalidOperationException($"Install '{settings.OllamaModel}' with manifest digest '{settings.OllamaDigest}'.");
        var version = await client.GetFromJsonAsync<OllamaVersion>("api/version");
        return new AssistantOllamaRuntime(version?.Version, model.Digest,
            await TryReadOllamaAllocationAsync(client, settings.OllamaModel));
    }

    private static async Task<OllamaStudyModel?> TryReadOllamaAllocationAsync(HttpClient client, string model)
    {
        try
        {
            var process = await client.GetFromJsonAsync<OllamaModelList>("api/ps");
            return process?.Models.SingleOrDefault(row => row.Name == model);
        }
        catch (HttpRequestException) { return null; }
        catch (OperationCanceledException) { return null; }
        catch (JsonException) { return null; }
    }

    private static double? Milliseconds(long? nanoseconds) => nanoseconds / 1_000_000d;

    private static async Task<IReadOnlyDictionary<string, string>> AssistantRunSourceHashesAsync()
    {
        var root = FindRepositoryRoot();
        var files = new[] { "src/ShopRag.Application/Assistant/AssistantReplyText.cs",
            "src/ShopRag.Application/Assistant/AssistantCatalogAnswers.cs", "src/ShopRag.Application/Assistant/AssistantService.cs",
            "src/ShopRag.Application/Assistant/AssistantContextBuilder.cs", "src/ShopRag.Application/Assistant/AssistantRequirements.cs",
            "src/ShopRag.Application/Assistant/AssistantNamedProducts.cs", "src/ShopRag.Application/Search/SearchRankFusion.cs",
            "src/ShopRag.Infrastructure/Assistant/EfAssistantCatalog.cs", "tools/ShopRag.Evaluation/AssistantStudyPreparation.cs",
            "tools/ShopRag.Evaluation/AssistantStudyExecution.cs", "tools/ShopRag.Evaluation/AssistantStudyAccounting.cs",
            "src/ShopRag.Infrastructure/DependencyInjection/InfrastructureServiceCollectionExtensions.cs" };
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files) hashes.Add(file, await FileSha256Async(Path.Combine(root, file)));
        return hashes;
    }

    private static GroupLatency[] SummarizeAssistantLatencies(IReadOnlyList<AssistantStudyRow> rows) =>
        new[] { (Group: "all", Rows: rows.AsEnumerable()) }.Concat(rows.GroupBy(row => row.Group)
            .Select(group => (Group: group.Key, Rows: group.AsEnumerable()))).Select(group =>
        {
            var times = group.Rows.Where(row => row.Error is null).Select(row => row.ElapsedMs).Order().ToArray();
            return new GroupLatency(group.Group, times.Length, group.Rows.Count(row => row.Error is not null),
                times.Length == 0 ? null : Percentile(times, .5), times.Length == 0 ? null : Percentile(times, .95));
        }).ToArray();

    private sealed record AssistantStudyRow(string CaseId, string Set, string Group, string Category, int Trial,
        string PromptSha256, bool GroundingComplete, double ElapsedMs, AssistantGeneration? Generation, string? Answer,
        IReadOnlyList<string> ReferencedSkus, string? Error, string AnswerSource = "model");

    private sealed record AssistantGeneration(string? RawAnswer, string? ReportedModel, string? FinishReason,
        long? InputTokens, long? OutputTokens, long? CachedInputTokens, double? ModelLoadMs,
        double? ProviderTotalMs, double? PromptEvaluationMs, double? GenerationMs, GeminiMetering? Gemini = null);

    private sealed record AssistantRun(int Version, string StudyId, string Set, string Provider, string Model,
        string FrozenSha256, string CatalogSha256, int Seed, int Trials, string Status, DateTimeOffset StartedUtc,
        DateTimeOffset CompletedUtc, string ResultsFile, AssistantStudySettings Settings, AssistantOllamaRuntime? Ollama,
        OllamaStudyModel? OllamaAfterRun, double WarmupMs, int MeasuredRequests, int FailedRequests,
        string Os, string Dotnet, IReadOnlyList<GroupLatency> Latencies, IReadOnlyDictionary<string, string>? SourceHashes,
        GeminiTariff? GeminiTariff = null, AssistantRunUsage? Usage = null, int CatalogReplies = 0,
        IReadOnlyList<GroupLatency>? ModelLatencies = null, int FirstTrial = 1);
    private sealed record GroupLatency(string Group, int Succeeded, int Failed, double? P50Ms, double? P95Ms);
    private sealed record AssistantOllamaRuntime(string? Version, string Digest, OllamaStudyModel? BeforeWarmup);
    private sealed record OllamaVersion(string Version);
    private sealed record OllamaModelList(IReadOnlyList<OllamaStudyModel> Models);
    private sealed record OllamaStudyModel(string Name, string Digest, long Size,
        [property: System.Text.Json.Serialization.JsonPropertyName("size_vram")] long? SizeVram,
        [property: System.Text.Json.Serialization.JsonPropertyName("context_length")] int? ContextLength);
    private sealed record OllamaStudyReply(OllamaStudyMessage? Message, string? Model,
        [property: System.Text.Json.Serialization.JsonPropertyName("done_reason")] string? DoneReason,
        [property: System.Text.Json.Serialization.JsonPropertyName("prompt_eval_count")] long? PromptEvalCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("eval_count")] long? EvalCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("prompt_eval_cached_count")] long? PromptEvalCachedCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("load_duration")] long? LoadDuration,
        [property: System.Text.Json.Serialization.JsonPropertyName("total_duration")] long? TotalDuration,
        [property: System.Text.Json.Serialization.JsonPropertyName("prompt_eval_duration")] long? PromptEvalDuration,
        [property: System.Text.Json.Serialization.JsonPropertyName("eval_duration")] long? EvalDuration);
    private sealed record OllamaStudyMessage(string Content);
}
