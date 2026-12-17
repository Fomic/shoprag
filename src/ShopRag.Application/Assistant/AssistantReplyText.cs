using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace ShopRag.Application.Assistant;

public static partial class AssistantReplyText
{
    public static JsonElement StructuredSchema { get; } = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type": "object",
          "properties": {
            "answer": { "type": "string" },
            "productNumbers": { "type": "array", "items": { "type": "integer" } }
          },
          "required": ["answer", "productNumbers"],
          "additionalProperties": false
        }
        """);
    public static ChatResponseFormat StructuredFormat { get; } = ChatResponseFormat.ForJsonSchema(StructuredSchema, "catalog_reply");

    private const string Uuid = @"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}";
    private const string Label = @"(?:(?:product[ _-]?id|id)[ \t]*[:=][ \t]*)?";
    private const string InternalId = $@"(?:\([ \t]*{Label}{Uuid}[ \t]*\)|\[[ \t]*{Label}{Uuid}[ \t]*\]|\{{{Uuid}\}}|`{Uuid}`|(?<![\w-]){Uuid}(?![\w-]))";

    public static AssistantReply Parse(string? response, IReadOnlyList<AssistantContextProduct> products)
    {
        var raw = response?.Trim() ?? string.Empty;
        var byId = products.ToDictionary(product => product.ProductId);
        var match = ReferenceLineRegex().Match(raw);
        var references = match.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty && byId.ContainsKey(id))
            .Distinct()
            .Select(id => new AssistantProductLink(id, byId[id].Name)).ToArray();

        var answer = RemoveInternalIds(ReferenceLineRegex().Replace(raw, string.Empty)).Trim();
        if (string.IsNullOrWhiteSpace(answer)) answer = "not found";
        return new AssistantReply(LimitLength(answer), references);
    }

    public static AssistantReply? ParseStructured(string? response, IReadOnlyList<AssistantContextProduct> products,
        AssistantRecommendation? recommendation = null)
    {
        return ReadStructured(response, products, recommendation)
            ?? (recommendation is { VerifiedCatalog: true, EligibleProductNumbers.Count: > 0 }
                ? FormatRecommendations(products, [], recommendation)
                : null);
    }

    private static AssistantReply? ReadStructured(string? response, IReadOnlyList<AssistantContextProduct> products,
        AssistantRecommendation? recommendation)
    {
        if (string.IsNullOrWhiteSpace(response)) return null;
        // Some clients wrap otherwise valid JSON in a Markdown code fence.
        var raw = response.Trim();
        if (raw.StartsWith("```", StringComparison.Ordinal) && raw.EndsWith("```", StringComparison.Ordinal)
            && raw.IndexOf('\n') is var newline && newline >= 0)
            raw = raw[(newline + 1)..^3].Trim();

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("answer", out var body)
                || body.ValueKind != JsonValueKind.String || !root.TryGetProperty("productNumbers", out var numbers)
                || numbers.ValueKind != JsonValueKind.Array) return null;
            var cardNumbers = numbers.EnumerateArray().Where(number => number.ValueKind == JsonValueKind.Number)
                .Select(number => number.TryGetInt32(out var n) ? n : 0)
                .Where(number => number > 0 && number <= products.Count).Distinct().ToArray();
            if (recommendation is not null)
                return FormatRecommendations(products, cardNumbers, recommendation);

            var answer = RemoveInternalIds(ReferenceLineRegex().Replace(body.GetString()!, string.Empty)).Trim();
            if (answer.Length == 0) return null;
            var byNumber = cardNumbers.Select(number => products[number - 1].ProductId);
            var mentioned = AssistantNamedProducts.Match(answer, products.Select(product =>
                    new AssistantCatalogIdentity(product.ProductId, product.Sku, product.Name, product.Brand)).ToArray())
                .Where(group => group.Length == 1).Select(group => group[0].Id);
            var byId = products.ToDictionary(product => product.ProductId);
            var references = byNumber.Concat(mentioned).Distinct().Select(id => new AssistantProductLink(id, byId[id].Name)).ToArray();
            return new AssistantReply(LimitLength(answer), references);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static AssistantReply FormatRecommendations(IReadOnlyList<AssistantContextProduct> products,
        IReadOnlyList<int> cardNumbers, AssistantRecommendation recommendation)
    {
        var limit = Math.Min(recommendation.RequestedCount, AssistantContextBuilder.MaxCards);
        var numbers = cardNumbers.Where(recommendation.EligibleProductNumbers.Contains).Distinct().Take(limit).ToArray();
        var required = recommendation.ExplicitCount ? limit : 1;
        var useCatalog = recommendation.VerifiedCatalog
            && numbers.Length < Math.Min(required, recommendation.EligibleProductNumbers.Count);
        if (useCatalog)
            numbers = numbers.Concat(recommendation.EligibleProductNumbers).Distinct().Take(limit).ToArray();
        var selected = numbers.Select(number => products[number - 1]).ToArray();
        if (selected.Length == 0)
            return new AssistantReply("Серед знайдених карток не вдалося підтвердити товар, який відповідає вашим умовам.", []);

        var header = recommendation.ExplicitCount && selected.Length < recommendation.RequestedCount
            ? $"У цій добірці знайдено {selected.Length} із {recommendation.RequestedCount} запитаних варіантів."
            : "Рекомендую:";
        if (useCatalog)
        {
            header = recommendation.ExplicitCount && selected.Length < recommendation.RequestedCount
                ? $"За підтвердженими параметрами каталогу знайдено {selected.Length} із {recommendation.RequestedCount} варіантів."
                : "Варіанти за параметрами, які підтверджує каталог.";
        }
        if (recommendation.RequestedCount > AssistantContextBuilder.MaxCards)
            header += $" За один запит можна показати до {AssistantContextBuilder.MaxCards} товарів.";

        var items = selected.Select((product, index) =>
        {
            var price = product.PriceUah.ToString("0.##", CultureInfo.GetCultureInfo("uk-UA"));
            var details = recommendation.VerifiedFields.Select(field => (Field: field, Value: AssistantRequirement.ReadAttribute(product, field)))
                .Where(detail => detail.Value is not null).Select(detail => $"{detail.Field} — {detail.Value}");
            return $"{index + 1}. {product.Name} — {string.Join(", ", details.Prepend($"{price} грн"))}.";
        });
        return new AssistantReply(LimitLength(header + "\n\n" + string.Join('\n', items)),
            selected.Select(product => new AssistantProductLink(product.ProductId, product.Name)).ToArray());
    }

    public static string RemoveInternalIds(string text)
    {
        var cleaned = DanglingIdLabelRegex().Replace(InternalIdRegex().Replace(text, string.Empty), string.Empty);
        return cleaned.Length == text.Length ? text : cleaned.Trim();
    }

    internal static string LimitLength(string text) => text.Length > 12000
        ? text[..(char.IsHighSurrogate(text[11999]) ? 11999 : 12000)] : text;

    [GeneratedRegex($@"[ \t]+{InternalId}(?=\s|[.,!?;:)\]]|$)|{InternalId}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InternalIdRegex();

    [GeneratedRegex("(?im)^\\s*PRODUCT_REFERENCES:\\s*(.*?)\\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ReferenceLineRegex();

    [GeneratedRegex(@"[ \t]*[\[(]\s*(?:product[ _-]?id|id)\s*[:=]\s*[\])]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DanglingIdLabelRegex();
}
