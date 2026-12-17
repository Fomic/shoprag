using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

internal static partial class EvaluationRunner
{
    private static async Task<int> RecoverAssistantRunAsync(string sourcePath, string output, string[] args, IConfiguration config)
    {
        var frozenPath = GetOption(args, "--frozen") ?? throw new ArgumentException("Pass the original --frozen file.");
        var source = await ReadJsonAsync<AssistantRun>(sourcePath) ?? throw new InvalidDataException("Missing original run.");
        var study = await ReadJsonAsync<FrozenAssistantStudy>(frozenPath) ?? throw new InvalidDataException("Missing frozen study.");
        var frozenHash = await FileSha256Async(frozenPath);
        var hashes = await AssistantRunSourceHashesAsync();
        if (source.Provider != "gemini" || source.Version != AssistantStudyVersion || study.Version != AssistantStudyVersion
            || source.Status is not ("warmup-failed" or "completed-with-errors" or "recovery-incomplete" or "complete")
            || source.Set is not ("pilot" or "final" or "holdout" or "fresh") || source.Trials is < 1 or > 5
            || source.FirstTrial is < 1 or > 5 || source.FirstTrial + source.Trials > 6
            || source.StudyId != study.Id || source.FrozenSha256 != frozenHash || source.CatalogSha256 != study.CatalogSha256
            || source.Settings != study.Settings || source.Model != study.Settings.GeminiModel
            || source.SourceHashes is null || source.SourceHashes.Count != hashes.Count
            || !hashes.All(pair => source.SourceHashes.TryGetValue(pair.Key, out var hash) && hash == pair.Value)
            || source.GeminiTariff != TariffFor(source.Model)
            || study.Cases.Any(row => row.PromptSha256 != PromptSha256(row.SystemMessage, row.Item.Question, row.CatalogReply)))
            throw new InvalidDataException("Recovery requires the original Gemini settings, source versions, tariff, and frozen contexts.");

        var cases = study.Cases.Where(row => row.Item.Set == source.Set).ToArray();
        if (cases.Length == 0) throw new InvalidDataException("The frozen set is empty.");
        var warmupCase = study.Cases.Single(row => row.Item.Set == "warmup");
        var schedule = Enumerable.Range(source.FirstTrial, source.Trials).SelectMany(trial =>
            Shuffle(cases.Length, unchecked(source.Seed + trial - 1))
                .Select(index => (Entry: cases[index], Trial: trial))).ToArray();
        var expected = schedule.ToDictionary(entry => (entry.Entry.Item.Id, entry.Trial), entry => entry.Entry);
        expected.Add((warmupCase.Item.Id, 0), warmupCase);
        if (Path.GetFileName(source.ResultsFile) != source.ResultsFile)
            throw new InvalidDataException("Invalid source answer filename.");
        var sourceAnswers = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sourcePath))!, source.ResultsFile);
        var sourceRows = new Dictionary<(string CaseId, int Trial), AssistantStudyRow>();
        await foreach (var line in File.ReadLinesAsync(sourceAnswers))
        {
            var row = JsonSerializer.Deserialize<AssistantStudyRow>(line, StudyJsonLine)
                ?? throw new InvalidDataException("Missing source answer.");
            var key = (row.CaseId, row.Trial);
            if (!expected.TryGetValue(key, out var entry) || row.PromptSha256 != entry.PromptSha256
                || row.GroundingComplete != entry.GroundingComplete || row.Set != entry.Item.Set
                || row.Group != entry.Item.Group || row.Category != entry.Item.Category
                || (row.Error is null && string.IsNullOrWhiteSpace(row.Answer))
                || !sourceRows.TryAdd(key, row))
                throw new InvalidDataException("Recovery found an unexpected, altered, or repeated source answer.");
        }
        var warmupKey = (warmupCase.Item.Id, 0);
        if (!sourceRows.TryGetValue(warmupKey, out var sourceWarmup) || sourceWarmup.ElapsedMs != source.WarmupMs
            || sourceRows.Count != source.MeasuredRequests + 1
            || sourceRows.Values.Count(row => row.Trial > 0 && row.Error is not null) != source.FailedRequests)
            throw new InvalidDataException("The Gemini manifest does not match its recorded answers.");

        var pending = schedule.Where(entry => !sourceRows.TryGetValue((entry.Entry.Item.Id, entry.Trial), out var row)
            || row.Error is not null).ToArray();
        await WriteStudyFileAsync(Path.Combine(output, "recovery-plan.json"), new
        {
            SourceRunSha256 = await FileSha256Async(sourcePath), SourceAnswersSha256 = await FileSha256Async(sourceAnswers),
            source.StartedUtc, source.Set, source.Model, source.Seed, source.Trials, source.FrozenSha256, source.SourceHashes,
            ScheduledQuestions = schedule.Length, SuccessfulAnswersPreserved = schedule.Length - pending.Length,
            Pending = pending.Select(entry => new { CaseId = entry.Entry.Item.Id, entry.Trial, entry.Entry.PromptSha256,
                PriorError = sourceRows.GetValueOrDefault((entry.Entry.Item.Id, entry.Trial))?.Error })
        });
        Console.WriteLine($"Preserving {schedule.Length - pending.Length} successful answers. Pending {pending.Length}.");
        if (args.Contains("--plan", StringComparer.OrdinalIgnoreCase) || pending.Length == 0) return 0;

        await using var geminiServices = BuildStudyGemini(config, source.Model);
        var gemini = geminiServices.GetRequiredService<IChatClient>();
        using var unusedOllama = new HttpClient();
        var settings = study.Settings;
        var started = DateTimeOffset.UtcNow;
        var attempts = new List<AssistantStudyRow>();
        var combined = new Dictionary<(string CaseId, int Trial), AssistantStudyRow>(sourceRows);
        await using (var stream = new FileStream(Path.Combine(output, "attempts.jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true })
        {
            async Task<AssistantStudyRow> MeasureAsync(FrozenAssistantCase entry, int trial)
            {
                var row = await MeasureAssistantCaseAsync(entry, trial, source.Seed, settings, unusedOllama, gemini);
                await writer.WriteLineAsync(JsonSerializer.Serialize(row, StudyJsonLine));
                attempts.Add(row);
                return row;
            }
            var warmup = await MeasureAsync(warmupCase, 0);
            if (sourceWarmup.Error is not null) combined[warmupKey] = warmup;
            if (warmup.Error is null)
            {
                foreach (var entry in pending)
                {
                    var row = await MeasureAsync(entry.Entry, entry.Trial);
                    combined[(row.CaseId, row.Trial)] = row;
                    if (row.Error is not null) break;
                }
            }
        }
        var measured = schedule.Where(entry => combined.ContainsKey((entry.Entry.Item.Id, entry.Trial)))
            .Select(entry => combined[(entry.Entry.Item.Id, entry.Trial)]).ToArray();
        var effectiveWarmup = combined[warmupKey];
        var effectiveRows = new[] { effectiveWarmup }.Concat(measured).ToArray();
        const string resultsFile = "answers.jsonl";
        await using (var stream = new FileStream(Path.Combine(output, resultsFile), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
        {
            foreach (var row in effectiveRows)
                await writer.WriteLineAsync(JsonSerializer.Serialize(row, StudyJsonLine));
        }
        var failed = measured.Count(row => row.Error is not null);
        var remaining = schedule.Length - measured.Length + failed;
        var status = effectiveWarmup.Error is not null ? "warmup-failed"
            : remaining == 0 ? "complete" : measured.Length == schedule.Length ? "completed-with-errors" : "recovery-incomplete";
        await WriteStudyFileAsync(Path.Combine(output, "run.json"), source with
        {
            Status = status, StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow, ResultsFile = resultsFile,
            WarmupMs = effectiveWarmup.ElapsedMs, MeasuredRequests = measured.Length, FailedRequests = failed,
            Latencies = SummarizeAssistantLatencies(measured),
            CatalogReplies = measured.Count(row => row.AnswerSource == "catalog"),
            ModelLatencies = SummarizeAssistantLatencies(measured.Where(row => row.AnswerSource != "catalog").ToArray()),
            Usage = new AssistantRunUsage(SummarizeUsage(effectiveRows, true), SummarizeUsage([effectiveWarmup], true), SummarizeUsage(measured, true))
        });
        await WriteStudyFileAsync(Path.Combine(output, "recovery.json"), new
        {
            source.FrozenSha256, Status = status, Remaining = remaining, StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow,
            ModuleSha256 = await FileSha256Async(typeof(EvaluationRunner).Assembly.Location),
            NewAnswers = attempts.Count(row => row.Trial > 0 && row.Error is null),
            Errors = attempts.Where(row => row.Error is not null).Select(row => new { row.CaseId, row.Trial, row.Error }),
            NewUsageIncludingWarmup = SummarizeUsage(attempts, true),
            MeasuredUsage = SummarizeUsage(attempts.Where(row => row.Trial > 0), true)
        });
        Console.WriteLine($"Recovery recorded {attempts.Count} additional calls, including warmup. Remaining {remaining}.");
        return remaining == 0 ? 0 : 1;
    }
}
