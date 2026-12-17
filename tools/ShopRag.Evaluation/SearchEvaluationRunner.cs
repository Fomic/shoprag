using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopRag.Application.Evaluation;
using ShopRag.Application.Search;

internal static partial class EvaluationRunner
{
    private const string ResultsHeader = "rowType,engine,query,mrr,recallAt1,recallAt5,recallAt10,ndcgAt10,latencyMs,queryCount,seed,queryId,queryGroup,productType,trial,position,hasRelevant,hitCount";
    private static readonly JsonSerializerOptions OutputJson = new(JsonSerializerDefaults.Web);

    private static async Task<int> RunSearchAsync(string path, string output, int seed, string[] args,
        IConfiguration config, string connection)
    {
        var topK = GetIntOption(args, "--top-k", 10);
        var trials = GetIntOption(args, "--trials", 1);
        var minGrade = GetIntOption(args, "--min-relevant-grade", 1);
        var hybrid = args.Contains("--hybrid", StringComparer.OrdinalIgnoreCase);
        if (topK is < 10 or > 100) throw new ArgumentException("--top-k must be between 10 and 100.");
        if (trials is < 1 or > 100) throw new ArgumentException("--trials must be between 1 and 100.");
        if (minGrade is < 1 or > 3) throw new ArgumentException("--min-relevant-grade must be between 1 and 3.");
        var queries = await LoadSearchQueriesAsync(path);
        var warmupPath = GetOption(args, "--warmup-file");
        var warmup = await LoadWarmupAsync(warmupPath, queries);
        var plans = queries.Select(query =>
        {
            var grades = query.RelevantProducts.ToDictionary(item => item.Sku, item => item.RelevanceGrade, StringComparer.OrdinalIgnoreCase);
            return new QueryPlan(query, grades, grades.Values.Any(grade => grade >= minGrade));
        }).ToArray();
        var initialOrder = Shuffle(plans.Length, seed);
        var engineOffsets = new int[plans.Length];
        for (var index = 0; index < initialOrder.Count; index++)
            engineOffsets[initialOrder[index]] = index % 2;

        var started = DateTimeOffset.UtcNow;
        var metadata = new
        {
            schemaVersion = 1, startedUtc = started, seed, topK, trials, minimumRelevantGrade = minGrade, hybrid,
            queryCount = plans.Length, answerableCount = plans.Count(plan => plan.HasRelevant), warmupCount = warmup.Count,
            queriesFile = Path.GetFileName(path), queriesSha256 = FileSha256(path),
            warmupFile = Path.GetFileName(warmupPath), warmupSha256 = warmupPath is null ? null : FileSha256(warmupPath),
            elasticIndex = config["Elasticsearch:IndexName"], runtime = RuntimeInformation.FrameworkDescription
        };
        var metadataFile = Path.Combine(output, "run.json");
        await WriteJsonFileAsync(metadataFile, new { status = "running", parameters = metadata });

        await using var provider = BuildServices(config, connection, assistant: false);
        await using var scope = provider.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<ISearchServiceResolver>();
        var semantic = resolver.Resolve("semantic") ?? throw new InvalidOperationException("Semantic search is unavailable.");
        var bm25 = resolver.Resolve("bm25") ?? throw new InvalidOperationException("BM25 search is unavailable.");
        var engines = new[] { bm25, semantic };
        for (var i = 0; i < warmup.Count; i++)
        {
            await engines[i % 2].SearchAsync(warmup[i], topK, null, CancellationToken.None);
            await engines[(i + 1) % 2].SearchAsync(warmup[i], topK, null, CancellationToken.None);
        }

        var rows = new List<SearchRow>();
        await using var csv = new StreamWriter(Path.Combine(output, "results.csv"), false, new UTF8Encoding(false)) { AutoFlush = true };
        await using var rankings = new StreamWriter(Path.Combine(output, "rankings.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
        await csv.WriteLineAsync(ResultsHeader);
        for (var round = 0; round < trials; round++)
        {
            Console.WriteLine($"Trial {round + 1}/{trials} ({plans.Length} queries)");
            var order = round == 0 ? initialOrder : Shuffle(plans.Length, unchecked(seed + round));
            foreach (var index in order)
            {
                var plan = plans[index];
                var first = (engineOffsets[index] + round) % 2;
                var a = await SearchOnceAsync(engines[first], plan.Query.Query, topK);
                await RecordAsync(a, plan, round + 1, 1);
                var b = await SearchOnceAsync(engines[1 - first], plan.Query.Query, topK);
                await RecordAsync(b, plan, round + 1, 2);

                if (hybrid)
                {
                    var timer = Stopwatch.StartNew();
                    var fused = SearchRankFusion.Merge(a.Hits, b.Hits, topK);
                    await RecordAsync(new("hybrid", fused, a.LatencyMs + b.LatencyMs + timer.Elapsed.TotalMilliseconds), plan, round + 1, 3);
                }
            }
        }

        var summaries = Summarize(rows);
        foreach (var summary in summaries.Where(summary => summary.Grouping == "all"))
            await csv.WriteLineAsync($"mean,{Csv(summary.Engine)},,{FormatMetrics(summary)},{F(summary.MeanMs)},{summary.QueryCount},{seed},,,,,,,");

        await File.WriteAllTextAsync(Path.Combine(output, "summary.csv"), SummaryCsv(summaries), new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(output, "report.md"), SearchReport(summaries, seed, topK, minGrade, trials, warmup.Count), new UTF8Encoding(false));
        await WriteJsonFileAsync(metadataFile, new { status = "complete", parameters = metadata, completedUtc = DateTimeOffset.UtcNow, measuredRows = rows.Count });
        Console.WriteLine($"Wrote {rows.Count} measurements to {output}.");
        return 0;

        async Task RecordAsync(SearchMeasurement measurement, QueryPlan plan, int trial, int position)
        {
            var query = plan.Query;
            var metrics = plan.HasRelevant ? RankingMetrics.Calculate(measurement.Hits.Select(hit => hit.Sku).ToArray(), plan.Grades, minGrade) : null;
            rows.Add(new(measurement.Engine, query.Id!, query.QueryGroup!, query.ProductType!, metrics, measurement.LatencyMs, measurement.Hits.Count));
            var formattedMetrics = metrics is null ? ",,,," : M(metrics);
            await csv.WriteLineAsync($"query,{Csv(measurement.Engine)},{Csv(query.Query)},{formattedMetrics},{F(measurement.LatencyMs)},,{seed},{Csv(query.Id!)},{Csv(query.QueryGroup!)},{Csv(query.ProductType!)},{trial},{position},{(plan.HasRelevant ? "true" : "false")},{measurement.Hits.Count}");
            await rankings.WriteLineAsync(JsonSerializer.Serialize(new
            {
                queryId = query.Id, measurement.Engine, trial, position, measurement.LatencyMs,
                hits = measurement.Hits.Select((hit, rank) => new
                {
                    rank = rank + 1, hit.Sku, hit.Score, grade = plan.Grades.GetValueOrDefault(hit.Sku)
                })
            }, OutputJson));
        }
    }

    private static async Task<SearchMeasurement> SearchOnceAsync(ISearchService engine, string query, int topK)
    {
        var timer = Stopwatch.StartNew();
        var hits = await engine.SearchAsync(query, topK, null, CancellationToken.None);
        return new(engine.EngineName, hits, timer.Elapsed.TotalMilliseconds);
    }

    private static async Task<IReadOnlyList<SearchQuery>> LoadSearchQueriesAsync(string path)
    {
        var queries = await ReadJsonAsync<List<SearchQuery>>(path);
        if (queries is null || queries.Count == 0) throw new InvalidDataException("Provide at least one search query.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < queries.Count; index++)
        {
            var item = queries[index];
            if (item is null || string.IsNullOrWhiteSpace(item.Query) || item.RelevantProducts is null)
                throw new InvalidDataException($"Query {index + 1} requires query text and relevantProducts.");
            if (item.RelevantProducts.Any(grade => grade is null || string.IsNullOrWhiteSpace(grade.Sku) || grade.RelevanceGrade is < 0 or > 3))
                throw new InvalidDataException($"Query {index + 1} has an empty SKU or grade outside 0–3.");
            if (item.RelevantProducts.Select(grade => grade.Sku).Distinct(StringComparer.OrdinalIgnoreCase).Count() != item.RelevantProducts.Count)
                throw new InvalidDataException($"Query {index + 1} has duplicate SKU judgments.");
            var id = string.IsNullOrWhiteSpace(item.Id) ? $"q{index + 1:D3}" : item.Id;
            if (!ids.Add(id)) throw new InvalidDataException($"Duplicate query ID '{id}'.");
            queries[index] = item with { Id = id, QueryGroup = item.QueryGroup ?? "unspecified", ProductType = item.ProductType ?? "unspecified" };
        }
        return queries;
    }

    private static async Task<IReadOnlyList<string>> LoadWarmupAsync(string? path, IReadOnlyList<SearchQuery> measured)
    {
        if (path is null) return [];
        var warmup = await ReadJsonAsync<List<string>>(path);
        if (warmup is null || warmup.Count == 0 || warmup.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("The warmup file must contain an array of non-empty query strings.");
        var measuredText = measured.Select(query => query.Query.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (warmup.Any(query => measuredText.Contains(query.Trim())))
            throw new InvalidDataException("Warmup queries must be separate from measured queries.");
        return warmup;
    }

    private static IReadOnlyList<Summary> Summarize(IReadOnlyList<SearchRow> rows)
    {
        var combinations = new[] {
            (Name: "all", Select: (Func<SearchRow, string>)(_ => "all")),
            (Name: "query_group", Select: (Func<SearchRow, string>)(row => row.QueryGroup)),
            (Name: "product_type", Select: (Func<SearchRow, string>)(row => row.ProductType))
        };
        return rows.GroupBy(row => row.Engine, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
            .SelectMany(engine => combinations.SelectMany(grouping => engine.GroupBy(grouping.Select).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => Aggregate(engine.Key, grouping.Name, group.Key, group)))).ToArray();
    }

    private static Summary Aggregate(string engine, string grouping, string group, IEnumerable<SearchRow> rows)
    {
        var samples = rows.ToArray();
        var answered = samples.Where(row => row.Metrics is not null).ToArray();
        var unanswerable = samples.Where(row => row.Metrics is null).ToArray();
        var latencies = samples.Select(row => row.LatencyMs).Order().ToArray();
        var metrics = answered.Length == 0 ? null : new SearchEvaluationMetrics(
            answered.Average(row => row.Metrics!.MeanReciprocalRank), answered.Average(row => row.Metrics!.RecallAt1),
            answered.Average(row => row.Metrics!.RecallAt5), answered.Average(row => row.Metrics!.RecallAt10),
            answered.Average(row => row.Metrics!.NdcgAt10));
        return new(engine, grouping, group, samples.Select(row => row.QueryId).Distinct().Count(),
            answered.Select(row => row.QueryId).Distinct().Count(), samples.Length, metrics, latencies.Average(),
            Percentile(latencies, .50), Percentile(latencies, .95),
            unanswerable.Length == 0 ? null : unanswerable.Average(row => row.HitCount == 0 ? 1d : 0d));
    }

    private static double Percentile(double[] ordered, double fraction) => ordered[(int)Math.Ceiling(ordered.Length * fraction) - 1];

    private static string SummaryCsv(IReadOnlyList<Summary> summaries)
    {
        var result = new StringBuilder("engine,grouping,group,queryCount,answerableQueryCount,observationCount,mrr,recallAt1,recallAt5,recallAt10,ndcgAt10,meanMs,p50Ms,p95Ms,noAnswerEmptyRate\n");
        foreach (var s in summaries)
            result.AppendLine($"{Csv(s.Engine)},{Csv(s.Grouping)},{Csv(s.Group)},{s.QueryCount},{s.AnswerableQueries},{s.Observations},{FormatMetrics(s)},{F(s.MeanMs)},{F(s.P50Ms)},{F(s.P95Ms)},{(s.EmptyRate is { } rate ? F(rate) : "")}");
        return result.ToString();
    }

    private static string SearchReport(IReadOnlyList<Summary> summaries, int seed, int topK, int minGrade, int trials, int warmups)
    {
        var report = new StringBuilder("# ShopRag search evaluation\n\n")
            .AppendLine($"Seed {seed}, top-{topK}, {trials} trial(s), warmup queries per engine {warmups}.")
            .AppendLine($"MRR and Recall use relevance grade ≥ {minGrade}. NDCG@10 uses graded gain.")
            .AppendLine("Ranking metrics exclude queries without a relevant product. Latencies include all measured queries.")
            .AppendLine("Latency covers the search service call, including query embedding for semantic search. p50 and p95 use nearest rank.")
            .AppendLine("Optional hybrid (RRF, k=60) latency is a sum of constituent calls and fusion time.")
            .AppendLine()
            .AppendLine("| Engine | Grouping | Group | Queries | Answerable | Observations | MRR | Recall@10 | NDCG@10 | p50 ms | p95 ms | No-answer empty rate |")
            .AppendLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var s in summaries)
        {
            var group = s.Group.Replace("|", "\\|", StringComparison.Ordinal);
            report.AppendLine($"| {s.Engine} | {s.Grouping} | {group} | {s.QueryCount} | {s.AnswerableQueries} | {s.Observations} | {ReportMetric(s.Metrics?.MeanReciprocalRank)} | {ReportMetric(s.Metrics?.RecallAt10)} | {ReportMetric(s.Metrics?.NdcgAt10)} | {F(s.P50Ms)} | {F(s.P95Ms)} | {ReportMetric(s.EmptyRate)} |");
        }
        return report.ToString();
    }

    private static string ReportMetric(double? value) => value is { } number ? F(number) : "—";
    private static string FormatMetrics(Summary s) => s.Metrics is { } metrics ? M(metrics) : ",,,,";
    private static string M(SearchEvaluationMetrics m) => string.Join(',', F(m.MeanReciprocalRank), F(m.RecallAt1), F(m.RecallAt5), F(m.RecallAt10), F(m.NdcgAt10));
    private static string FileSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    private static Task WriteJsonFileAsync(string path, object value) =>
        File.WriteAllTextAsync(path, JsonSerializer.Serialize(value, new JsonSerializerOptions(OutputJson) { WriteIndented = true }) + "\n");

    private sealed record SearchQuery(string Query, List<Relevance> RelevantProducts, string? Id, string? QueryGroup, string? ProductType);
    private sealed record Relevance(string Sku, int RelevanceGrade);
    private sealed record QueryPlan(SearchQuery Query, IReadOnlyDictionary<string, int> Grades, bool HasRelevant);
    private sealed record SearchMeasurement(string Engine, IReadOnlyList<SearchResult> Hits, double LatencyMs);
    private sealed record SearchRow(string Engine, string QueryId, string QueryGroup, string ProductType, SearchEvaluationMetrics? Metrics, double LatencyMs, int HitCount);
    private sealed record Summary(string Engine, string Grouping, string Group, int QueryCount, int AnswerableQueries, int Observations,
        SearchEvaluationMetrics? Metrics, double MeanMs, double P50Ms, double P95Ms, double? EmptyRate);
}
