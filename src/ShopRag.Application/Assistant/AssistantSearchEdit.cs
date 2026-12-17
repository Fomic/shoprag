using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal sealed partial record AssistantSearchEdit(AssistantRequirements Requirements, IReadOnlyList<string> RemovedFields,
    bool AddsProtocols, HardwarePriority? Priority, bool IsGaming, bool ReplacesProduct, bool ReranksHardware)
{
    public static bool IsEdit(string question) => IsReplacement(question) || Removal().IsMatch(question)
        || WorkloadChange().IsMatch(question) || IsRankingReview(question) || IsRankingInPreviousBudget(question)
        || !AssistantCatalogAnswers.IsStorageCompatibilityQuestion(question)
        && EditLead().IsMatch(question) && AssistantRequirements.Read(question, false).ProductType is null;

    public static bool IsRankingReview(string question) => RankingReview().IsMatch(question);

    private static bool IsRankingInPreviousBudget(string question) => PriorBudget().IsMatch(question)
        && (RankRequest().IsMatch(question) || AssistantHardwareRanking.IsPerformanceQuestion(question))
        && !PreviousShortlist().IsMatch(question)
        && AssistantRequirements.Read(question, false).ProductType is null;

    public static AssistantSearchEdit? Read(string question, string productType)
    {
        if (!IsEdit(question)) return null;
        var workload = WorkloadChange().Match(question);
        var reranks = AssistantHardwareRanking.IsSupported(productType)
            && (IsRankingReview(question) || IsRankingInPreviousBudget(question));
        var priority = workload.Success && AssistantHardwareRanking.IsSupported(productType)
            ? AssistantHardwareRanking.WorkloadPriority(workload.Value, productType) : (HardwarePriority?)null;
        if (reranks && productType == "Ноутбук" && !IsRankingReview(question))
        {
            var requested = AssistantHardwareRanking.WorkloadPriority(question, productType);
            if (requested != HardwarePriority.Balanced) priority = requested;
        }
        var removals = Removal().Matches(question).Select(match => Field(match.Groups["facet"].Value)).Distinct().ToArray();
        var text = Removal().Replace(question, " ");
        var requirements = AssistantRequirements.Read(text, false, productType, includeQuestionConditions: true, inferGamingGraphics: false);
        var replaces = IsReplacement(question);
        if (requirements.Conditions.Count == 0 && removals.Length == 0 && priority is null && !replaces && !reranks) return null;
        return new(requirements, removals, ExtendProtocols().IsMatch(text), priority,
            priority is not null && AssistantRequirements.HasGamingIntent(question), replaces, reranks);
    }

    public static bool IsReplacement(string question) => Replacement().IsMatch(question);

    public AssistantRequirements Apply(AssistantRequirements previous)
    {
        var replaced = Requirements.Conditions.Select(condition => condition.Field).ToHashSet(StringComparer.Ordinal);
        if (AddsProtocols) replaced.Remove("Підтримувані протоколи");
        replaced.UnionWith(RemovedFields);
        return previous with
        {
            RecommendationCount = Requirements.RecommendationCount ?? previous.RecommendationCount,
            Conditions = previous.Conditions.Where(condition => !replaced.Contains(condition.Field))
                .Concat(Requirements.Conditions).Distinct().ToArray()
        };
    }

    private static string Field(string mention)
    {
        var text = mention.ToLowerInvariant();
        if (text.StartsWith("частот", StringComparison.Ordinal) || text.StartsWith("герц", StringComparison.Ordinal))
            return "Частота оновлення";
        if (text.StartsWith("оператив", StringComparison.Ordinal) || text == "ram") return "Оперативна пам’ять";
        if (text.StartsWith("бюджет", StringComparison.Ordinal)) return "Ціна";
        return text switch
        {
            "nfc" => "NFC", "5g" => "5G", "poe" => "Живлення PoE", "anc" => "Активне шумозаглушення (ANC)",
            _ => "Матриця"
        };
    }

    private const string Facet = @"(?<facet>nfc|5g|poe|anc|частот\w*\s+оновленн\w*|герцовк\w*|(?:оперативн\w*\s+пам['’ʼ]ят\w*|ram)|бюджет\w*|матриц\w*)";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:це|то)\s+(?:ти\s+)?(?:(?:вже|дійсно|справді)\s+)?(?:топ|рейтинг)(?:\s+(?:ти\s+)?(?:зроби[вл]\w*|скла[вл]\w*|сформува[вл]\w*|за\s+(?:продуктивн\w*|потужн\w*)))?\s*[?!.]*\s*$"
        + @"|^\s*(?:а\s+)?(?:це|то)\s+(?:ти\s+)?(?:зроби[вл]\w*|скла[вл]\w*|сформува[вл]\w*)\s+(?:топ|рейтинг)\s*[?!.]*\s*$", Options)]
    private static partial Regex RankingReview();

    [GeneratedRegex(@"\b(?:(?:[ув]|за|до)\s+(?:цій|цьому|цю|цей|тій|тому|тієї|цих|попереднь\w*|той\s+же?|тому\s+ж|тій\s+самій|цьому\s+самому|тієї\s+ж|ці)\s+(?:меж\w*|бюджет\w*|сум\w*|ліміт\w*|цін\w*|гроші)|[ув]\s+межах\s+(?:цього|того\s+ж|того\s+самого|попереднього)\s+бюджету)\b", Options)]
    private static partial Regex PriorBudget();

    [GeneratedRegex(@"\b(?:найкращ\w*|топ|рейтинг)\b", Options)]
    private static partial Regex RankRequest();

    [GeneratedRegex(@"\b(?:з|із|серед)\s+(?:них|цих|попередніх|запропонованих|добірки)\b", Options)]
    private static partial Regex PreviousShortlist();

    [GeneratedRegex(@"\b" + Facet + @"\s*[,–—-]?\s*(?:(?:вже|уже|тепер|більше)\s+)?(?:не\s+(?:обов['’ʼ]язков\w*|важлив\w*|потріб\w*|принципов\w*)|необов['’ʼ]язков\w*)\b"
        + @"|\b(?:прибери|зніми|скасуй|ігноруй)\s+(?:(?:вимог\w*|обмеженн\w*|фільтр\w*)\s+(?:(?:до|за|на|щодо)\s+)?)?" + Facet + @"\b",
        Options)]
    private static partial Regex Removal();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:(?:якщо|тепер)\s+)(?:знову\s+)?для\s+(?:ігор|геймінг\w*|компіляц\w*|(?:відео)?монтаж\w*|(?:davinci|premiere)\b|3d\b|локальн\w*\s+(?:модел\w*\s+)?(?:ші|ai))",
        Options)]
    private static partial Regex WorkloadChange();

    [GeneratedRegex(@"^\s*(?:(?:а|і|й|то|тоді)\s+)?(?:(?:тільки|лише)\s+)?(?:якщо\b|(?:тепер\s+|можу\s+витратити\s+)?(?:бюджет\w*\s*:?\s*(?:до\s+)?|(?:до|від|максимум|мінімум|[ув]\s+межах)\s+)\d|(?:тепер\s+)?краще\s+(?:на|з|від|до)\s+\d|(?:тепер|краще|хочу)\s+без\s+(?:nfc|5g|poe|anc)\b|уточнення\b|(?:мій|наш)\s+(?:корпус|слот)\b|(?:у\s+мене\s+)?слот\s+підтримує\b|(?:ще|також)\s+(?:треба|потрібн\w*)\b|(?:треба|потрібн\w*)\s+(?:ще|також)\b|(?:ще|також|додай)\s+(?:rtsp|onvif|https?)\b|(?:rtsp|onvif|https?)\s+залиш\w*\b)",
        Options)]
    private static partial Regex EditLead();

    [GeneratedRegex(@"\b(?:ще|також|додай|залиш\w*)\b", Options)]
    private static partial Regex ExtendProtocols();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:(?:покажи|підбери|запропонуй|дай)\s+(?:мені\s+)?(?:ще\s+)?(?:" + AssistantRequirements.Count + @"\s+)?інш\w*(?:\s+(?:варіант\w*|модел\w*|товар\w*))?\s*[?!.]*$|(?:цей|цю|це|його|її|перш\w*|друг\w*|трет\w*)\s+(?:варіант\w*\s+|модел\w*\s+|товар\w*\s+)?(?:відкинь|відхили|прибери|виключи|не\s+підход\w*)\b[^?]*(?:інш\w*|ще\s+щось)\b|(?:відкинь|відхили|виключи)\s+(?:цей|цю|його|її|перш\w*|друг\w*|трет\w*)\b)",
        Options)]
    private static partial Regex Replacement();
}
