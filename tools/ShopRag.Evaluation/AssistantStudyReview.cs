using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

internal static partial class EvaluationRunner
{
    private static async Task<int> PrepareAssistantReviewAsync(string firstPath, string output, int seed, string[] args)
    {
        var otherPath = GetOption(args, "--other");
        var frozenPath = GetOption(args, "--frozen") ?? throw new ArgumentException("Pass the shared --frozen frozen.json.");
        var first = await ReadJsonAsync<AssistantRun>(firstPath) ?? throw new InvalidDataException("Missing first run.");
        var second = otherPath is null ? null
            : await ReadJsonAsync<AssistantRun>(otherPath) ?? throw new InvalidDataException("Missing second run.");
        if (first.Version != AssistantStudyVersion || first.FrozenSha256 != await FileSha256Async(frozenPath)
            || first.Status is not ("complete" or "completed-with-errors"))
            throw new InvalidDataException("Use a measured run with its frozen file.");
        if (second is not null && (second.Version != AssistantStudyVersion
            || first.Provider == second.Provider || first.Set != second.Set || first.Seed != second.Seed
            || first.Trials != second.Trials || first.FirstTrial != second.FirstTrial || first.Settings != second.Settings
            || first.FrozenSha256 != second.FrozenSha256
            || first.SourceHashes is null || second.SourceHashes is null
            || !first.SourceHashes.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .SequenceEqual(second.SourceHashes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            || second.Status is not ("complete" or "completed-with-errors")))
            throw new InvalidDataException("Use two measured runs with the same frozen file, question set, source versions, and trial settings.");

        var study = await ReadJsonAsync<FrozenAssistantStudy>(frozenPath) ?? throw new InvalidDataException("Missing frozen study.");
        var cases = study.Cases.Where(row => row.Item.Set == first.Set).ToDictionary(row => row.Item.Id, StringComparer.Ordinal);
        var firstRows = await ReadAssistantRunRowsAsync(firstPath, first, cases);
        var otherRows = second is null ? null : (await ReadAssistantRunRowsAsync(otherPath!, second, cases))
            .ToDictionary(row => (row.CaseId, row.Trial));
        if (otherRows is not null && (firstRows.Count != otherRows.Count
            || firstRows.Any(row => !otherRows.ContainsKey((row.CaseId, row.Trial)))))
            throw new InvalidDataException("The two runs contain different case and trial pairs.");

        var review = new StringBuilder("pairId,caseId,trial,group,category,question,expected,evidenceFromV2,providedProducts,groundingComplete"
            + ",label,answer,referencedSkus,error,faithful,complete,correctRefs,hallucinatedSpec,notes\n");
        var key = new List<AssistantReviewKey>();
        foreach (var firstRow in firstRows)
        {
            var pairId = $"{firstRow.CaseId}-t{firstRow.Trial}";
            var entry = cases[firstRow.CaseId];
            if (otherRows is null)
                Add("A", firstRow, first.Provider);
            else
            {
                var other = otherRows[(firstRow.CaseId, firstRow.Trial)];
                var swap = (SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}:{pairId}"))[0] & 1) != 0;
                Add("A", swap ? other : firstRow, swap ? second!.Provider : first.Provider);
                Add("B", swap ? firstRow : other, swap ? first.Provider : second!.Provider);
            }

            void Add(string label, AssistantStudyRow row, string provider)
            {
                var evidence = string.Join('\n', entry.Item.Facts.Select(fact =>
                    $"{fact.Sku} | {fact.Field} | {fact.Value ?? "(поле відсутнє)"}"));
                var available = string.Join(" | ", entry.Products.Select(product => $"{product.Sku} {product.Name}"));
                string[] data = [pairId, row.CaseId, row.Trial.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    entry.Item.Group, entry.Item.Category, entry.Item.Question, entry.Item.Expected, evidence, available,
                    entry.GroundingComplete ? "yes" : "no", label, row.Answer ?? "", string.Join(";", row.ReferencedSkus),
                    row.Error ?? "", "", "", "", "", ""];
                review.AppendLine(string.Join(',', data.Select(SpreadsheetCell)));
                key.Add(new AssistantReviewKey(pairId, label, provider, entry.Item.Group, entry.GroundingComplete, row.Error is not null));
            }
        }

        await using (var file = new FileStream(Path.Combine(output, "blind-review.csv"), FileMode.CreateNew, FileAccess.Write))
        await using (var writer = new StreamWriter(file, new UTF8Encoding(true)))
            await writer.WriteAsync(review.ToString());
        await WriteStudyFileAsync(Path.Combine(output, "review-key.json"), new AssistantReviewDocument(seed, first.FrozenSha256, first.Set, key));
        Console.WriteLine(second is null ? $"Prepared review for {firstRows.Count} observations."
            : $"Prepared blind review for {firstRows.Count} matched pairs.");
        return 0;
    }

    private static async Task<List<AssistantStudyRow>> ReadAssistantRunRowsAsync(string manifest,
        AssistantRun run, IReadOnlyDictionary<string, FrozenAssistantCase> cases)
    {
        var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(manifest))!, run.ResultsFile);
        var rows = new List<AssistantStudyRow>();
        var seen = new HashSet<(string, int)>();
        await foreach (var line in File.ReadLinesAsync(path))
        {
            var row = JsonSerializer.Deserialize<AssistantStudyRow>(line, StudyJsonLine)
                ?? throw new InvalidDataException("Missing answer row.");
            if (row.Trial == 0) continue;
            if (!cases.TryGetValue(row.CaseId, out var entry) || entry.PromptSha256 != row.PromptSha256
                || row.Trial < run.FirstTrial || row.Trial >= run.FirstTrial + run.Trials || !seen.Add((row.CaseId, row.Trial)))
                throw new InvalidDataException("Run contains an unexpected, repeated, or altered case.");
            rows.Add(row);
        }
        if (rows.Count != cases.Count * run.Trials)
            throw new InvalidDataException("Run is missing measured answers.");
        return rows;
    }

    private static string SpreadsheetCell(string text)
    {
        var first = text.TrimStart();
        return Csv(first.Length > 0 && first[0] is '=' or '+' or '-' or '@' ? "'" + text : text);
    }

    private static async Task<int> ScoreAssistantReviewAsync(string path, string output, string[] args)
    {
        var keyPath = GetOption(args, "--key") ?? throw new ArgumentException("Provide --key review-key.json.");
        var review = await ReadJsonAsync<AssistantReviewDocument>(keyPath) ?? throw new InvalidDataException("Missing review key.");
        var map = review.Entries.ToDictionary(key => (key.PairId, key.Label));
        var scored = new List<AssistantReviewScore>();
        using var parser = new TextFieldParser(path) { TrimWhiteSpace = false, HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var columns = (parser.ReadFields() ?? throw new InvalidDataException("Missing review CSV header."))
            .Select((name, index) => (name, index)).ToDictionary(column => column.name, column => column.index);
        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields() ?? [];
            string Field(string name) => fields[columns[name]].Trim();
            var pair = Field("pairId");
            if (!map.Remove((pair, Field("label")), out var key))
                throw new InvalidDataException($"Unknown or repeated review entry '{pair}'.");
            var checks = new[] { Field("faithful"), Field("complete"), Field("correctRefs"), Field("hallucinatedSpec") };
            if (key.Failed ? checks.Any(check => check.Length > 0) : checks.Any(check => check is not ("0" or "1")))
                throw new InvalidDataException($"Invalid ratings for '{pair}' label '{key.Label}'. Use 0 or 1 for each successful answer and blanks for errors.");
            scored.Add(new AssistantReviewScore(key, checks[0] == "1", checks[1] == "1", checks[2] == "1", checks[3] == "1"));
        }
        if (map.Count > 0 || scored.Count == 0) throw new InvalidDataException("The review is incomplete.");

        var summaries = scored.GroupBy(row => row.Key.Provider).Select(provider => new
        {
            Provider = provider.Key,
            All = ReviewTotals(provider),
            Grounded = ReviewTotals(provider.Where(row => row.Key.GroundingComplete)),
            ByGroup = provider.GroupBy(row => row.Key.Group).ToDictionary(group => group.Key, group => ReviewTotals(group))
        }).ToArray();
        await WriteStudyFileAsync(Path.Combine(output, "scores.json"), new
        {
            review.FrozenSha256, review.Set, ReviewSha256 = await FileSha256Async(path),
            ReviewKeySha256 = await FileSha256Async(keyPath), Results = summaries
        });
        Console.WriteLine($"Scored {scored.Count} reviewed observations. Quality criteria are reported among successful replies and joint pass among all observations.");
        return 0;
    }

    private static AssistantReviewTotals ReviewTotals(IEnumerable<AssistantReviewScore> items)
    {
        var rows = items.ToArray();
        var successful = rows.Where(row => !row.Key.Failed).ToArray();
        return new AssistantReviewTotals(rows.Length, successful.Length, rows.Length - successful.Length,
            successful.Count(row => row.Faithful), successful.Count(row => row.Complete),
            successful.Count(row => row.CorrectRefs), successful.Count(row => row.HallucinatedSpec),
            successful.Count(row => row.Faithful && row.Complete && row.CorrectRefs && !row.HallucinatedSpec));
    }

    private sealed record AssistantReviewDocument(int Seed, string FrozenSha256, string Set, IReadOnlyList<AssistantReviewKey> Entries);
    private sealed record AssistantReviewKey(string PairId, string Label, string Provider, string Group, bool GroundingComplete, bool Failed);
    private sealed record AssistantReviewScore(AssistantReviewKey Key, bool Faithful, bool Complete, bool CorrectRefs, bool HallucinatedSpec);
    private sealed record AssistantReviewTotals(int Observations, int Successful, int Failed, int Faithful, int Complete,
        int CorrectRefs, int HallucinatedSpec, int JointPass);
}
