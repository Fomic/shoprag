using Google.GenAI.Types;
using Microsoft.Extensions.AI;

internal static partial class EvaluationRunner
{
    private static readonly GeminiTariff HydrogenStandard = new(
        "gemini-4-hydrogen", "standard", "USD", 1.50m, 0.075m, 7.50m, "2026-12-08",
        "https://ai.google.dev/gemini-api/docs/pricing#gemini-4-hydrogen");

    private static GeminiTariff? TariffFor(string model) =>
        model == HydrogenStandard.Model ? HydrogenStandard : null;

    private static GeminiMetering ReadGeminiMetering(ChatResponse response, GeminiTariff? tariff)
    {
        var raw = (response.RawRepresentation as GenerateContentResponse)?.UsageMetadata;
        var sdk = response.Usage;
        long? input = raw?.PromptTokenCount ?? sdk?.InputTokenCount;
        long? cached = raw is null ? sdk?.CachedInputTokenCount : raw.CachedContentTokenCount ?? 0;
        long? thoughts = raw is null ? sdk?.ReasoningTokenCount : raw.ThoughtsTokenCount ?? 0;
        long? billedOutput = raw is null ? sdk?.OutputTokenCount :
            raw.CandidatesTokenCount is null && raw.ThoughtsTokenCount is null
                && raw.TotalTokenCount is null ? null : (raw.CandidatesTokenCount ?? 0L) + (raw.ThoughtsTokenCount ?? 0L);
        long? visible = raw is not null ? raw.CandidatesTokenCount ?? 0
            : sdk?.OutputTokenCount is { } output && thoughts is { } reasoning ? output - reasoning : null;
        long? total = raw?.TotalTokenCount ?? sdk?.TotalTokenCount;
        var toolInput = raw?.ToolUsePromptTokenCount;
        var traffic = raw?.TrafficType?.ToString();
        var billedCache = cached ?? 0;
        var usageMatches = input is >= 0 && billedOutput is >= 0 && billedCache >= 0 && billedCache <= input
            && toolInput is null or 0 && (total is null || total == input + billedOutput);
        var cost = tariff is not null && usageMatches
            ? ((input!.Value - billedCache) * tariff.InputUsdPerMillion + billedCache * tariff.CachedInputUsdPerMillion
                + billedOutput!.Value * tariff.OutputUsdPerMillion) / 1_000_000m
            : (decimal?)null;
        return new GeminiMetering(raw is null ? (sdk is null ? "unavailable" : "sdk") : "provider",
            input, cached, visible, thoughts, billedOutput, total, toolInput, traffic, cost);
    }

    private static AssistantUsageTotals SummarizeUsage(IEnumerable<AssistantStudyRow> rows, bool hasCloudTariff)
    {
        var entries = rows.Where(row => row.AnswerSource != "catalog").ToArray();
        var usage = entries.Select(row => row.Generation).OfType<AssistantGeneration>().ToArray();
        var withTokenCounts = usage.Where(row => row.InputTokens is not null && row.OutputTokens is not null).ToArray();
        var estimated = usage.Select(row => row.Gemini?.EstimatedUsd).OfType<decimal>().ToArray();
        return new AssistantUsageTotals(entries.Length, withTokenCounts.Length,
            SumKnown(usage.Select(row => row.InputTokens)), SumKnown(usage.Select(row => row.OutputTokens)),
            SumKnown(usage.Select(row => row.CachedInputTokens)), SumKnown(usage.Select(row => row.Gemini?.VisibleOutputTokens)),
            SumKnown(usage.Select(row => row.Gemini?.ThinkingTokens)),
            SumKnown(usage.Select(row => row.Gemini?.TotalTokens ?? (row.InputTokens + row.OutputTokens))),
            SumKnown(usage.Select(row => row.Gemini?.TotalTokens)), estimated.Length,
            hasCloudTariff && estimated.Length > 0 ? estimated.Sum() : null,
            hasCloudTariff && entries.Length > 0 && estimated.Length == entries.Length);
    }

    private static long? SumKnown(IEnumerable<long?> values)
    {
        var known = values.OfType<long>().ToArray();
        return known.Length == 0 ? null : known.Sum();
    }

    private sealed record GeminiTariff(string Model, string Tier, string Currency, decimal InputUsdPerMillion,
        decimal CachedInputUsdPerMillion, decimal OutputUsdPerMillion, string CheckedOn, string Source);
    private sealed record GeminiMetering(string UsageSource, long? PromptTokens, long? CachedPromptTokens,
        long? VisibleOutputTokens, long? ThinkingTokens, long? BillableOutputTokens, long? TotalTokens,
        long? ToolPromptTokens, string? TrafficType, decimal? EstimatedUsd);
    private sealed record AssistantUsageTotals(int Requests, int RequestsWithTokens, long? InputTokens,
        long? OutputTokens, long? CachedInputTokens, long? VisibleOutputTokens, long? ThinkingTokens,
        long? TotalTokens, long? ProviderTotalTokens,
        int RequestsWithEstimatedCost, decimal? EstimatedUsd, bool CompleteCostEstimate);
    private sealed record AssistantRunUsage(AssistantUsageTotals All, AssistantUsageTotals Warmup, AssistantUsageTotals Measured);
}
