using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal sealed record AssistantNamedQuery(IReadOnlyList<AssistantCatalogIdentity[]> Groups, string QuestionWithoutProducts);

internal static partial class AssistantNamedProducts
{
    public static string[] SearchTerms(string question) => Words().Matches(question)
        .Select(match => match.Value.ToLowerInvariant()).Where(word => word.Length >= 3)
        .Distinct(StringComparer.Ordinal).OrderByDescending(word => word.Any(char.IsAsciiDigit))
        .ThenByDescending(word => word.Length).Take(32).ToArray();

    public static IReadOnlyList<AssistantCatalogIdentity[]> Match(string question, IReadOnlyList<AssistantCatalogIdentity> identities) =>
        Read(question, identities).Groups;

    public static bool IsLookup(string questionWithoutProducts, string productName)
    {
        var match = Lookup().Match(questionWithoutProducts);
        if (!match.Success) return false;
        var prefix = Normalize(match.Groups["prefix"].Value);
        return prefix.Length == 0 || Normalize(productName).StartsWith(prefix + " ", StringComparison.Ordinal);
    }

    public static AssistantNamedQuery Read(string question, IReadOnlyList<AssistantCatalogIdentity> identities)
    {
        var words = Words().Matches(question).ToArray();
        var normalizedWords = words.Select(word => word.Value.ToLowerInvariant()).ToArray();
        var text = $" {string.Join(' ', normalizedWords)} ";
        var chips = GpuChip().Matches(text).Select(match => match.Groups["chip"].Value).Distinct(StringComparer.Ordinal).ToArray();
        var hits = identities.SelectMany(product => FindMatches(text, product))
            .GroupBy(hit => (hit.Start, hit.Length))
            .OrderByDescending(group => group.Key.Length).ThenBy(group => group.Key.Start);

        var matches = new List<(int Start, int Length, AssistantCatalogIdentity[] Products)>();
        foreach (var group in hits)
        {
            var (start, length) = group.Key;
            if (matches.Any(match => start < match.Start + match.Length && match.Start < start + length)) continue;
            var products = group.Select(hit => hit.Product).DistinctBy(product => product.Id).ToArray();
            if (products.Length > 1 && chips.Length == 1)
            {
                var narrowed = products.Where(product => GpuChip().Matches(Normalize(product.Name))
                    .Any(match => match.Groups["chip"].Value == chips[0])).ToArray();
                if (narrowed.Length > 0) products = narrowed;
            }
            var remaining = text[(start + length + 1)..];
            var qualifier = NoiseQualifier().Match(remaining);
            if (qualifier.Success)
            {
                var asksForAnc = qualifier.Groups["present"].Success;
                var preferred = products.Where(product => NoiseVariantSuffix().IsMatch(Normalize(product.Name)) == asksForAnc).ToArray();
                if (preferred.Length > 0) products = preferred;
                length += qualifier.Length;
            }
            var variant = CapacitySuffix().Match(remaining);
            var refined = RefineVariant(variant, products);
            if (refined != products) length += variant.Length;
            matches.Add((start, length, refined));
        }

        var ordered = matches.OrderBy(match => match.Start).ToArray();
        if (ordered.Length == 0) return new AssistantNamedQuery([], question);

        var wordStarts = new int[words.Length];
        for (var i = 0; i < words.Length; i++)
            wordStarts[i] = i == 0 ? 1 : wordStarts[i - 1] + normalizedWords[i - 1].Length + 1;
        var masked = new System.Text.StringBuilder();
        var cursor = 0;
        foreach (var span in ordered)
        {
            var first = Array.BinarySearch(wordStarts, span.Start + 1);
            var last = Array.FindLastIndex(wordStarts, start => start <= span.Start + span.Length);
            if (words[first].Index < cursor) continue;
            masked.Append(question.AsSpan(cursor, words[first].Index - cursor)).Append(" § ");
            cursor = words[last].Index + words[last].Length;
        }
        masked.Append(question.AsSpan(cursor));
        return new AssistantNamedQuery(ordered.Select(match => match.Products).ToArray(), masked.ToString());
    }

    public static string Normalize(string text) => string.Join(' ', Words().Matches(text)
        .Select(match => match.Value.ToLowerInvariant()));

    [GeneratedRegex(@"^\s*(?:покажи|знайди|надай)\b(?<prefix>[^§]*)§\s*[.!?]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lookup();

    private static IEnumerable<string> Aliases(AssistantCatalogIdentity product)
    {
        var model = product.Name.Split(" · ", 2, StringSplitOptions.None)[0];
        var name = Normalize(model);
        var brand = Normalize(product.Brand ?? string.Empty);
        if (name.Length >= 6) yield return name;
        var gpu = GpuChip().Match(name);
        if (gpu.Success && gpu.Index > 8) yield return name[..gpu.Index].TrimEnd();
        if (brand.Length > 0 && name.StartsWith(brand + " ", StringComparison.Ordinal))
        {
            var shortName = name[(brand.Length + 1)..];
            if (shortName.Length >= 8 && shortName.Contains(' ')) yield return shortName;
        }
        foreach (Match code in ModelCodes().Matches(model))
        {
            // Require both letters and digits, excluding short component names such as M.2 or 5G.
            if (code.Value.Any(char.IsAsciiLetter) && code.Value.Any(char.IsAsciiDigit)) yield return Normalize(code.Value);
        }
        if (!string.IsNullOrWhiteSpace(product.Sku)) yield return Normalize(product.Sku);
    }

    private static IEnumerable<MatchSpan> FindMatches(string text, AssistantCatalogIdentity product)
    {
        foreach (var alias in Aliases(product))
            foreach (var start in Find(text, alias))
                yield return new MatchSpan(start, alias.Length, product);

        // Some sources put the ANC variant label after the family name in another language.
        var model = Normalize(product.Name.Split(" · ", 2, StringSplitOptions.None)[0]);
        var suffix = NoiseVariantSuffix().Match(model);
        if (!suffix.Success || suffix.Index < 8) yield break;
        var family = model[..suffix.Index];
        foreach (var start in Find(text, family))
            if (NoiseQualifier().Match(text[(start + family.Length + 1)..]).Groups["present"].Success)
                yield return new MatchSpan(start, family.Length, product);
    }

    private static IEnumerable<int> Find(string text, string phrase)
    {
        if (phrase.Length == 0) yield break;
        var pattern = $" {phrase} ";
        for (var start = 0; start < text.Length;)
        {
            var found = text.IndexOf(pattern, start, StringComparison.Ordinal);
            if (found < 0) yield break;
            yield return found;
            start = found + pattern.Length - 1;
        }
    }

    private static AssistantCatalogIdentity[] RefineVariant(Match variant, AssistantCatalogIdentity[] products)
    {
        if (!variant.Success || products.All(product => !product.Name.Contains(" · ", StringComparison.Ordinal))) return products;
        var capacity = variant.Groups["last"].Value;
        if (variant.Groups["unit"].Value is "тб" or "tb" && int.TryParse(capacity, out var tb) && tb <= 64)
            return Prefer(products, value => value.EndsWith($" {tb * 1000} гб", StringComparison.Ordinal)
                || value.EndsWith($" {tb * 1024} гб", StringComparison.Ordinal)
                || value == $"{tb * 1000} гб" || value == $"{tb * 1024} гб");

        var first = variant.Groups["first"].Value;
        return Prefer(products, value => first.Length > 0 ? value == $"{first} гб {capacity} гб" : value == $"{capacity} гб");
    }

    private static AssistantCatalogIdentity[] Prefer(AssistantCatalogIdentity[] products, Func<string, bool> match)
    {
        var variants = products.Where(product => product.Name.Contains(" · ", StringComparison.Ordinal)
            && match(Normalize(product.Name.Split(" · ", 2, StringSplitOptions.None)[1]))).ToArray();
        return variants.Length > 0 ? variants : products;
    }

    private sealed record MatchSpan(int Start, int Length, AssistantCatalogIdentity Product);

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])[a-zA-Z0-9][a-zA-Z0-9.\-]{5,}(?![\p{L}\p{N}])", RegexOptions.CultureInvariant)]
    private static partial Regex ModelCodes();

    [GeneratedRegex(@"^\s*(?:на )?(?:(?<first>\d+) )?(?<last>\d+) (?<unit>гб|gb|тб|tb)\b", RegexOptions.CultureInvariant)]
    private static partial Regex CapacitySuffix();

    [GeneratedRegex(@"^\s*(?:(?<present>з|із|with)|без|without)\s+(?:активн\w*\s+шумозаглушенн\w*|anc|active noise cancella?tion)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex NoiseQualifier();

    [GeneratedRegex(@"\s+(?:con cancelación activa de ruido|with active noise cancellation|з активним шумозаглушенням|anc)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex NoiseVariantSuffix();

    [GeneratedRegex(@"\b(?:(?:geforce|radeon) )?(?<chip>(?:rtx|gtx|rx) \d{3,4}(?: (?:ti(?: super)?|super|xtx?))?)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex GpuChip();
}
