using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal sealed record AssistantRefinement(string SearchText, AssistantRequirements Requirements, HardwarePriority? Priority,
    IReadOnlySet<Guid> ExcludedProducts, bool NeedsReference);
internal sealed record AssistantAlternative(Guid? ProductId, Guid? OpeningProductId, string ShoppingGoal,
    IReadOnlyList<string> Revisions, IReadOnlySet<Guid> ExcludedProducts, string Question,
    IReadOnlyList<Guid>? Shortlist, bool? PreviousReplyWithinShortlist, string? Brand = null);

internal static partial class AssistantFollowUp
{
    public static string NormalizeRequest(string question)
    {
        var normalized = PoliteLead().Replace(TransitionLead().Replace(PoliteMarker().Replace(question, " "), ""), "");
        normalized = RepeatedGroupPreposition().Replace(normalized, "$1").Trim();
        return normalized.Length == 0 ? question : normalized;
    }

    public static IReadOnlyList<Guid>? FindProductIds(string question, IReadOnlyList<ConversationTurn> history) =>
        FindProductIds(question, history, AssistantShortlistReference.Read(question));

    private static IReadOnlyList<Guid>? FindProductIds(string question, IReadOnlyList<ConversationTurn> history,
        AssistantShortlistReference reference)
    {
        var isGroupRequest = IsGroupReference(question, reference);
        if (!isGroupRequest && !IsFocusedReference(question)) return null;
        var compatibility = AssistantCatalogAnswers.IsStorageCompatibilityQuestion(question);
        var refersToGroup = isGroupRequest && !AsksForShorterAnswer(question)
            && (!compatibility || reference.HasScope || GroupReference().IsMatch(question));

        // Scope the follow-up to the most recent shopping request and its dependent exchanges.
        var start = FindScopeStart(history);
        if (start == history.Count) return [];
        if (AssistantShortlistReference.IsRecall(question) && !MatchesRecalledGoal(question, history[start].Content))
            return [];
        if (reference.Ranked)
            return ResolveCards(FindRankedCards(history, start, history.Count, reference.ExpectedCount, reference.Selection), reference);

        var earlierCount = AssistantShortlistReference.RefersToEarlierCount(question);
        var goalStart = start;
        var foundShoppingRequest = !IsContinuation(history[start].Content);
        var productType = AssistantRequirements.Read(history[start].Content, false).ProductType;
        for (var i = start + 2; i < history.Count; i += 2)
        {
            var previous = history[i].Content;
            var previousReference = AssistantShortlistReference.Read(previous);
            var hasProducts = history[i + 1].Products.Count > 0;
            if (hasProducts && (IsScopeCorrection(previous) || previousReference.Ranked && previousReference.Selection))
            {
                start = i;
                foundShoppingRequest = true;
                continue;
            }
            if (ReadAlternativeBrand(previous) is not null)
            {
                if (hasProducts) start = i;
                continue;
            }
            if (IsCheaperAlternative(previous))
            {
                var scoped = RefersToAlternativeScope(previous, previousReference);
                var returnedToRanking = false;
                if (hasProducts && previousReference.Ranked && IsCheaperAlternative(history[start].Content))
                {
                    var ranking = FindRankedCards(history, goalStart, i, previousReference.ExpectedCount);
                    returnedToRanking = history[i + 1].Products.All(product => ranking.Contains(product.ProductId));
                }
                if (hasProducts && (!scoped || returnedToRanking))
                {
                    start = i;
                    foundShoppingRequest = true;
                }
                continue;
            }
            if (productType is null || ReadChanges(history[i].Content, productType) is null) continue;
            // A revised search starts a new shortlist even when its answer had no matches.
            start = i;
            foundShoppingRequest = true;
        }

        var opening = history[start + 1].Products.Select(product => product.ProductId).Distinct().ToArray();
        if (foundShoppingRequest && opening.Length == 0) return ResolveGroup(opening);
        if (reference.Entire)
            return ResolveCards(opening, reference);
        var original = opening.ToHashSet();
        Guid[] mostRecent = [];
        for (var i = history.Count - 1; i > start; i -= 2)
        {
            var products = history[i].Products.Select(product => product.ProductId).Distinct().ToArray();
            // Older replies may contain links from a fresh search that misread the follow-up.
            if (original.Count > 0 && !products.All(original.Contains)) continue;
            var previous = NormalizeRequest(history[i - 1].Content);
            var previousReference = AssistantShortlistReference.Read(previous);
            var narrowed = i > start + 1 && (previousReference.Selection || previousReference.Positions.Length > 1
                || AssistantCatalogAnswers.IsShortlistFilterQuestion(previous, productType));
            if (narrowed && products.Length == 0) return ResolveGroup(products);
            if (products.Length > 0 && !refersToGroup)
                return SingularReference().IsMatch(question) && products.Length != 1 ? [] : products;
            if (products.Length > 1 || narrowed && products.Length == 1)
                return ResolveGroup(products);
            if (mostRecent.Length == 0) mostRecent = products;
        }

        return ResolveGroup(mostRecent);

        IReadOnlyList<Guid> ResolveGroup(Guid[] products) =>
            earlierCount && reference.ExpectedCount != products.Length
                ? ResolveCards(FindRankedCards(history, goalStart, history.Count, reference.ExpectedCount), reference)
                : ResolveCards(products, reference);
    }

    public static AssistantAlternative? ReadAlternative(string question, IReadOnlyList<ConversationTurn> history)
    {
        var reference = AssistantShortlistReference.Read(question);
        var scoped = RefersToAlternativeScope(question, reference);
        var correction = scoped && IsScopeCorrection(question);
        var brand = ReadAlternativeBrand(question);
        if (brand is null && !IsCheaperAlternative(question) && !correction) return null;
        var start = FindScopeStart(history);
        var before = history.Count;
        if (correction)
        {
            while (before > start + 2 && !IsCheaperAlternative(history[before - 2].Content)) before -= 2;
            if (before <= start + 2) return null;
            before -= 2;
        }
        if (brand is not null)
        {
            // A rephrased brand request refers to the product that prompted the first search.
            while (before > start + 2 && ReadAlternativeBrand(history[before - 2].Content) is not null) before -= 2;
        }
        var searchQuestion = correction ? NormalizeRequest(history[before].Content) : question;
        if (start == history.Count)
            return new(null, null, "", [], new HashSet<Guid>(), searchQuestion, scoped ? Array.Empty<Guid>() : null, null, brand);

        IReadOnlyList<Guid>? shortlist = null;
        if (reference.Ranked)
            shortlist = FindRankedCards(history, start, before, reference.ExpectedCount);
        else if (scoped)
            shortlist = FindProductIds(question, correction ? history.Take(before).ToArray() : history,
                reference with { Positions = [], Limit = null }) ?? [];

        var anchorReference = correction ? AssistantShortlistReference.Read(searchQuestion) : reference;
        var allowed = shortlist?.ToHashSet();
        Guid? productId;
        if (shortlist is not null && anchorReference.Positions.Length > 0)
            productId = ResolveCards(shortlist.ToArray(), anchorReference with { ExpectedCount = null }) is [var positioned] ? positioned : null;
        else
            productId = FindReferencedProduct(shortlist is null ? anchorReference : anchorReference with { ExpectedCount = null },
                history, start, before, allowed);
        if (productId is null && reference.Ranked && anchorReference.Positions.Length == 0 && shortlist is { Count: > 0 })
            productId = shortlist[0];

        var revisions = new List<string>();
        var excluded = new HashSet<Guid>();
        for (var i = start + 2; i < before; i += 2)
        {
            var text = history[i].Content;
            if (ReadAlternativeBrand(text) is null && (!IsCheaperAlternative(text) || history[i + 1].Products.Count > 0)) revisions.Add(text);
            if (AssistantSearchEdit.IsReplacement(NormalizeRequest(text))
                && FindReferencedProduct(AssistantShortlistReference.Read(text), history, start, i) is Guid id)
                excluded.Add(id);
        }
        if (brand is not null)
        {
            for (var i = before; i < history.Count; i += 2)
                if (string.Equals(ReadAlternativeBrand(history[i].Content), brand, StringComparison.OrdinalIgnoreCase))
                    revisions.Add(history[i].Content);
        }
        var opening = history[start + 1].Products;
        var openingId = !scoped && reference.Positions.Length == 0 && opening.Count == 1 ? opening[0].ProductId : (Guid?)null;
        bool? priorWithinShortlist = correction && history[^1].Products.Count > 0 && allowed is { Count: > 0 }
            ? history[^1].Products.All(product => allowed.Contains(product.ProductId))
            : null;
        return new(productId, openingId, history[start].Content, revisions, excluded, searchQuestion, shortlist, priorWithinShortlist, brand);
    }

    private static bool MatchesRecalledGoal(string recall, string goal)
    {
        var requested = AssistantRequirements.Read(recall, false, includeQuestionConditions: true);
        var opening = AssistantRequirements.Read(goal, false, includeQuestionConditions: true);
        return (requested.ProductType is null || requested.ProductType == opening.ProductType)
            && requested.Conditions.Where(condition => condition.Field == "Ціна").All(condition =>
                opening.Conditions.Any(original => original.Field == condition.Field
                    && original.Operator == condition.Operator && original.NumericValue == condition.NumericValue));
    }

    private static bool RefersToAlternativeScope(string question, AssistantShortlistReference reference) =>
        reference.Ranked || reference.Entire || reference.Filtered || reference.ExpectedCount is not null || GroupReference().IsMatch(question);

    private static Guid[] FindRankedCards(IReadOnlyList<ConversationTurn> history, int start, int before, int? expectedCount, bool skipEmpty = false)
    {
        var type = AssistantRequirements.Read(history[start].Content, false).ProductType;
        for (var i = before - 2; i >= start; i -= 2)
        {
            var question = history[i].Content;
            if (i != start && (type is null || IsCheaperAlternative(question)
                || ReadAlternativeBrand(question) is not null || ReadChanges(question, type) is null)) continue;
            var ids = history[i + 1].Products.Select(link => link.ProductId).Distinct().ToArray();
            if (skipEmpty && ids.Length == 0) continue;
            if (expectedCount is null || ids.Length == expectedCount) return ids;
        }
        return [];
    }

    public static AssistantReply? CheckRankingMembership(string question, IReadOnlyList<ConversationTurn> history)
    {
        if (!RankingMembership().IsMatch(question) || !AssistantShortlistReference.Read(question).Ranked) return null;
        var group = FindProductIds(question, history);
        var previous = history.LastOrDefault(turn => turn.Role == "assistant" && turn.Products.Count > 0);
        if (group is not { Count: > 0 } || previous?.Products is not [var product])
            return new("Уточніть, який товар і яку попередню добірку потрібно звірити.", []);

        var text = group.Contains(product.ProductId)
            ? $"Так, модель {product.Name} була в цій добірці."
            : $"Модель {product.Name} була поза добіркою.";
        return new(text, [product]);
    }

    public static (AssistantRequirements Requirements, string RankingQuestion) ReadAlternativeRequirements(
        AssistantAlternative alternative, string question, string productType)
    {
        var requirements = AssistantRequirements.Read(alternative.ShoppingGoal, false, productType,
            includeQuestionConditions: true, inferGamingGraphics: false);
        if (!requirements.Recommends && AssistantHardwareRanking.ReadPriority(alternative.ShoppingGoal, productType) is null)
            requirements = requirements with { Conditions = [] };
        var rankingQuestion = alternative.ShoppingGoal;
        foreach (var revision in alternative.Revisions)
        {
            if (IsCheaperAlternative(revision) || ReadAlternativeBrand(revision) is not null)
            {
                requirements = ApplyChanges(requirements, AssistantRequirements.Read(revision, false, productType, includeQuestionConditions: true));
                continue;
            }
            if (ReadChanges(revision, productType) is not { } edit) continue;
            requirements = edit.Apply(requirements);
            if (edit.Priority is not null) rankingQuestion = revision;
        }
        var current = AssistantRequirements.Read(question, false, productType, includeQuestionConditions: true);
        requirements = ApplyChanges(requirements, current) with { RecommendationCount = current.RecommendationCount };
        return (RequireGamingGraphics(requirements, AssistantRequirements.HasGamingIntent(rankingQuestion)), rankingQuestion);
    }

    private static IReadOnlyList<Guid> ResolveCards(Guid[] products, AssistantShortlistReference reference)
    {
        if (reference.ExpectedCount is int count && products.Length != count) return [];
        if (reference.Positions.Length > 0)
        {
            if (reference.Positions.Any(position => Math.Abs(position) > products.Length)) return [];
            return reference.Positions.Select(position => products[position < 0 ? products.Length + position : position - 1]).Distinct().ToArray();
        }
        return reference.Limit is int limit ? products.Take(limit).ToArray() : products;
    }
    public static AssistantRefinement? ReadRefinement(string question, IReadOnlyList<ConversationTurn> history)
    {
        if (!AssistantSearchEdit.IsEdit(question)) return null;
        var start = FindScopeStart(history);
        if (start == history.Count) return null;

        var original = history[start].Content;
        var performance = AssistantHardwareRanking.IsPerformanceQuestion(original);
        var requirements = AssistantRequirements.Read(original, false, includeQuestionConditions: performance, inferGamingGraphics: false);
        if (requirements.ProductType is not string productType || !requirements.Recommends
            && AssistantHardwareRanking.ReadPriority(original, productType) is null) return null;
        var current = ReadChanges(question, productType);
        if (current is null) return null;

        var priority = AssistantHardwareRanking.ReadPriority(original, productType);
        var gaming = AssistantRequirements.HasGamingIntent(original);
        var excluded = new HashSet<Guid>();
        for (var i = start + 2; i < history.Count; i += 2)
        {
            var text = NormalizeRequest(history[i].Content);
            if (IsCheaperAlternative(text) && history[i + 1].Products.Count == 0) continue;
            if (ReadChanges(text, productType) is { } previous) ApplyEdit(text, i, previous);
            if (AssistantShortlistReference.Read(text).Limit is int limit && history[i + 1].Products.Count > 0)
                requirements = requirements with { RecommendationCount = limit };
        }
        var hasReference = ApplyEdit(question, history.Count, current);
        return new($"{original}\n{question}", RequireGamingGraphics(requirements, gaming), priority, excluded, !hasReference);

        bool ApplyEdit(string text, int before, AssistantSearchEdit edit)
        {
            requirements = edit.Apply(requirements);
            if (edit.Priority is { } updated)
            {
                priority = updated;
                gaming = edit.IsGaming;
            }
            if (edit.ReranksHardware)
            {
                priority ??= AssistantHardwareRanking.WorkloadPriority(original, productType);
                if (edit.Requirements.RecommendationCount is null && !AssistantSearchEdit.IsRankingReview(text))
                    requirements = requirements with
                    {
                        RecommendationCount = AssistantHardwareRanking.FollowUpCount(text, requirements.RecommendationCount)
                    };
            }
            if (!edit.ReplacesProduct) return true;
            if (FindReferencedProduct(AssistantShortlistReference.Read(text), history, start, before) is not Guid id) return false;
            excluded.Add(id);
            return true;
        }
    }

    private static Guid? FindReferencedProduct(AssistantShortlistReference reference,
        IReadOnlyList<ConversationTurn> history, int start, int before, IReadOnlySet<Guid>? allowed = null)
    {
        for (var i = before - 1; i > start; i -= 2)
        {
            var ids = history[i].Products.Select(link => link.ProductId).Distinct().ToArray();
            if (ids.Length == 0 || allowed is not null && !ids.All(allowed.Contains)
                || reference.Positions.Length > 0 && ids.Length == 1 && i > start + 1) continue;
            var resolved = ResolveCards(ids, reference);
            return resolved.Count == 1 ? resolved[0] : null;
        }
        return null;
    }

    private static AssistantRequirements RequireGamingGraphics(AssistantRequirements requirements, bool gaming) =>
        gaming && requirements.ProductType == "Ноутбук" && !requirements.Conditions.Any(condition => condition.Field == "Тип графіки")
            ? requirements with { Conditions = [.. requirements.Conditions, new("Тип графіки", "=", "Дискретна")] }
            : requirements;

    private static AssistantRequirements ApplyChanges(AssistantRequirements requirements, AssistantRequirements changes)
    {
        var changedFields = changes.Conditions.Select(condition => condition.Field).ToHashSet(StringComparer.Ordinal);
        return requirements with
        {
            RecommendationCount = changes.RecommendationCount ?? requirements.RecommendationCount,
            Conditions = requirements.Conditions.Where(condition => !changedFields.Contains(condition.Field))
                .Concat(changes.Conditions).ToArray()
        };
    }

    private static AssistantSearchEdit? ReadChanges(string question, string productType) =>
        AssistantSearchEdit.Read(NormalizeRequest(question), productType);

    private static int FindScopeStart(IReadOnlyList<ConversationTurn> history)
    {
        var start = history.Count;
        while (start >= 2 && history[start - 1].Role == "assistant" && history[start - 2].Role == "user")
        {
            start -= 2;
            if (!IsContinuation(history[start].Content)) break;
        }
        return start;
    }

    public static bool AsksForComparisonOverview(string question) =>
        ComparisonOverview().IsMatch(question) || AssistantShortlistReference.IsComparisonOverview(question);

    public static bool AsksForDifferencesOnly(string question) => DifferencesOnly().IsMatch(question);

    public static bool AsksForSingleChoice(string question)
    {
        if (SingleChoice().IsMatch(question) || StrongerChoice().IsMatch(question)) return true;
        var stripped = AssistantShortlistReference.StripReferences(question);
        return SingleChoice().IsMatch(stripped)
            || AssistantShortlistReference.Read(question).Ranked && RankedTypedChoice().IsMatch(stripped);
    }

    public static bool AsksForCommonAttributes(string question) => CommonAttributes().IsMatch(question);

    public static bool AsksForShorterAnswer(string question) => ShorterAnswer().IsMatch(question);

    private static bool IsGroupReference(string question, AssistantShortlistReference reference) =>
        GroupReference().IsMatch(question) || AssistantCatalogAnswers.IsShortlistFilterRequest(question)
        || reference.HasScope && (reference.Selection || reference.Comparison || reference.Filtered || reference.Entire || reference.Ranked
            || !AssistantRequirements.Read(question, false).Recommends)
        || AsksForComparisonOverview(question) || AsksForDifferencesOnly(question)
        || AsksForSingleChoice(question) || AsksForCommonAttributes(question) || AsksForShorterAnswer(question)
        || AssistantSearchEdit.IsEdit(question) || AssistantCatalogAnswers.IsStorageCompatibilityQuestion(question)
        || AssistantHardwareRanking.IsPerformanceQuestion(question) && AssistantRequirements.Read(question, false).ProductType is null
        || GroupFactCue().IsMatch(question) && AssistantCatalogAnswers.IsShortlistFactQuestion(question);

    private static bool IsFocusedReference(string question) =>
        ShortReference().IsMatch(question) || SingularReference().IsMatch(question) || AssistantCatalogAnswers.IsShortlistFactQuestion(question);

    private static bool IsContinuation(string question)
    {
        var normalized = NormalizeRequest(question);
        return IsAcknowledgement(normalized) || IsCheaperAlternative(normalized) || ReadAlternativeBrand(normalized) is not null
            || IsGroupReference(normalized, AssistantShortlistReference.Read(normalized))
            || IsFocusedReference(normalized);
    }

    private static bool IsCheaperAlternative(string question) =>
        CheaperCue().IsMatch(question) && !PriceComparisonCue().IsMatch(question)
        && (SimilarCue().IsMatch(question) || AlternativeLead().IsMatch(question)
            && (RefersToAlternativeScope(question, AssistantShortlistReference.Read(question))
                || AssistantRequirements.Read(question, false) is { ProductType: null } or { Recommends: false }));

    public static int AlternativeCount(string question, int? specified) =>
        specified ?? (PluralAlternative().IsMatch(question) ? 3 : 1);

    public static bool RequestsLowerPrice(string question) => CheaperCue().IsMatch(question);

    public static bool HasStrictBudget(string question) => StrictBudget().IsMatch(question);

    [GeneratedRegex(@"\b(?:строго|суворо|тільки|лише)\s+(?:до|максимум|[ву]\s+межах|не\s+дорожче)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StrictBudget();

    internal static string? ReadAlternativeBrand(string question)
    {
        if (!SimilarCue().IsMatch(question) && !SimilarSpecifications().IsMatch(question)) return null;
        var brand = AlternativeBrand().Match(question).Groups["brand"].Value;
        return brand.ToLowerInvariant() switch
        {
            "" => null,
            "асер" or "ацер" or "ейсер" => "Acer",
            "асус" => "Asus",
            "леново" => "Lenovo",
            "делл" => "Dell",
            "ейч пі" or "нр" => "HP",
            "самсунг" => "Samsung",
            "епл" or "ейпл" => "Apple",
            _ => brand
        };
    }

    [GeneratedRegex(@"\b(?:від(?:\s+(?:бренд\w*|виробник\w*|компані\w*))?|бренд\w*|виробник\w*)\s+(?<brand>асер|ацер|ейсер|асус|леново|делл|ейч пі|нр|самсунг|епл|ейпл|[a-z][a-z0-9-]{1,24})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlternativeBrand();

    [GeneratedRegex(@"\b(?:зхож|схож|подібн)\w*\s+характерист\w*\b|\bтакими\s+(?:ж|самими)\s+характерист\w*\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SimilarSpecifications();

    [GeneratedRegex(@"\b(?:дешевш\w*|доступніш\w*|бюджетніш\w*|кошту\w*\s+менше|(?:нижч|менш)\w*\s+цін\w*|менш\s+дорог\w*|дешев\w*\s+за)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CheaperCue();

    [GeneratedRegex(@"\b(?:схож\w*|подібн\w*|аналог\w*|альтернатив\w*|таки[йх]\s+сам\w*|так[еіа]\s+(?:ж|сам\w*))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SimilarCue();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:(?:тепер|тоді)\s+)?(?:(?:чи\s+)?(?:є|можна|можеш|знайди|підбери|покажи|запропонуй|дай|надай|порадь)\b|(?:якщо|ще|трохи|щось|щось\s+інше|дешевш\w*)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlternativeLead();

    [GeneratedRegex(@"\b(?:найдешевш\w*|різниц\w*\s+в\s+цін\w*|на\s+скільки|наскільки)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PriceComparisonCue();

    public static bool IsScopeCorrection(string question) => ScopeCorrection().IsMatch(question);

    [GeneratedRegex(@"^\s*(?:але\s+|так\s*,\s*)?(?:(?:цей|ця|це|він|вона|воно)(?:\s+(?:ноутбук|лептоп|модел|товар|варіант|відеокарт)\w*)?\s+)?(?:ж\s+)?(?:не\s+(?:(?:вход\w*|був|була|було)\s+)?(?:з|із|зі|до|у|в)|поза)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScopeCorrection();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:цей|ця|це|він|вона|воно)(?:\s+(?:ноутбук|лептоп|модел|товар|варіант|відеокарт)\w*)?\s+(?:був|була|було|є|вход\w*)\s+(?:[ув]|до)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RankingMembership();

    [GeneratedRegex(@"\b(?:дешевші|схожі|подібні|аналоги|альтернативи|варіанти)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PluralAlternative();

    public static bool IsAcknowledgement(string question) => Acknowledgement().IsMatch(question);

    [GeneratedRegex(@"(?:,\s*)?\bбудь\s+ласка\b(?:\s*,)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PoliteMarker();

    [GeneratedRegex(@"^\s*(?:підкажи(?:те)?|скажи|скажіть)\b[\s,.:]+(?=(?:який|яка|яке|які|скільки|чи|що|чим|у|в)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PoliteLead();

    [GeneratedRegex(@"^\s*(?:(?:гаразд|окей|зрозуміло|ясно|добре)\s*[,!.]\s*|(?:окей|ну)\s+)(?=\p{L})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TransitionLead();

    [GeneratedRegex(@"(\b(?:з|із|зі|серед)\s+(?:тих|цих)\s+)(?:з|із)\s+(?=" + AssistantRequirements.Count + @"\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RepeatedGroupPreposition();

    [GeneratedRegex(@"^\s*(?:(?:дуже\s+)?(?:дякую|спасибі)(?:\s+за\s+допомогу)?(?:[\s,!.]+(?:зрозуміло|ясно|супер))?|(?:зрозуміло|ясно|добре))\s*[!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Acknowledgement();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:що\s+(?:в\s+них\s+|у\s+них\s+)?спільного|(?:назви|покажи|які)\s+спільні\s+характеристики)(?:\s+між\s+ними)?\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommonAttributes();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:можна\s+)?(?:коротше|стисло|скороти|підсумуй|коротко)\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShorterAnswer();

    [GeneratedRegex(@"\b(?:[ув]\s+(?:них|кого|якого)|хто|вони|їхн\w*|між\s+ними|най(?:дешевш|дорожч|вищ|нижч|більш|менш)\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GroupFactCue();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:(?:можеш|можна)\s+(?:сказати|пояснити)\s*,?\s*)?(?:чим\s+(?:саме\s+)?(?:вони\s+(?:від)?різняються|(?:від)?різняються(?:\s+вони)?)|яка\s+(?:різниця\s+між\s+ними|між\s+ними\s+різниця)|порівняй\s+(?:їх|ці\s+(?:моделі|ноутбуки)))(?:\s*[,–-]?\s+щоб\s+(?:я|ми)\s+(?:вже\s+)?(?:з\s+(?:того|цих|них)\s+)?(?:вибрав|вибрала|обрав|обрала|обрати|вибрати))?\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComparisonOverview();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:(?:як\w*|скільки|що|чи|[ув]|пока[зж]\w*|назв\w*)\b[^.!?]*\b(?:[ув]\s+(?:нього|неї|ньому|ній|цій|цьому)|його|її|цей|ця|цю|цього|цієї)\b|(?:[ув]\s+(?:нього|неї|ньому|ній|цій|цьому)|його|її|цей|ця|цю|цього|цієї)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SingularReference();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:тепер\s+)?(?:будь\s+ласка\s*,?\s*|(?:можеш|можна)\s+)?"
        + @"(?:(?:дай|вка[зж]|назв|пока[зж]|переліч|(?:на)?пи[сш]|ска[зж]|виділ|залиш|вивед)\w*\s+)?"
        + @"(?:(?:(?:тільки|лише|виключно)\s+)?(?:відмінност\w*|різниц\w*)(?:\s+між\s+ними)?"
        + @"|(?:тільки|лише)\s+те\s*,?\s*чим\s+(?:вони\s+)?(?:від)?різня\w*"
        + @"|без\s+(?:спільних|однакових)\s+(?:характеристик|параметрів|полів))\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DifferencesOnly();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:який|яка|яке|котр\w*|що)\s+(?:(?:варіант|модель)\s+)?(?:(?:з|із|зі|серед)\s+(?:них|цих(?:\s+(?:варіантів|моделей|ноутбуків|лептопів|відеокарт))?)\s+)?(?:най)?кращ\w*(?:\s+(?:взяти|обрати))?\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SingleChoice();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:який|яка|котр\w*)\s+(?:з|із|зі|серед)\s+(?:них|цих|тих)\s+(?:най)?(?:потужніш|продуктивніш)\w*(?:\s*[,]?\s+(?:і\s+)?чому)?\s*[?!.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StrongerChoice();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:який|яка|котр\w*)\s+(?:ноутбук|лептоп|відеокарта)\s+(?:най)?кращ\w*\s*[?!.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RankedTypedChoice();

    [GeneratedRegex(@"\b(?:(?:з|із|зі|серед)\s+(?:них|цих|тих|запропонованих|попередніх)|(?:порівня\w*|зістав\w*)\s+(?:їх|ці)|(?:різниц\w*|відмінност\w*)\s+між\s+(?:ними|цими|запропонованими|попередніми)|(?:чим|як)\s+(?:саме\s+)?(?:вони\s+(?:від)?різня\w*|(?:від)?різня\w*\s+вони))\b|^\s*(?:а\s+)?чим\s+відрізняються\s*[?!.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GroupReference();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:(?:(?:який|яка|яке|які|скільки|що|чи\s+є)\s+(?:[\p{L}-]+\s+){0,4})?(?:у|в)\s+(?:нього|неї|ньому)\b|(?:який|яка|яке|які|що)\s+(?:най)?(?:кращ\w*|дешевш\w*|потужніш\w*|вигідніш\w*)(?:\s+(?:взяти|обрати))?[\s?.!]*$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShortReference();
}
