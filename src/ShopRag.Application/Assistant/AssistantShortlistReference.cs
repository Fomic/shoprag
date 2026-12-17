using System.Globalization;
using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal sealed partial record AssistantShortlistReference(
    int[] Positions, int? ExpectedCount, int? Limit, bool Entire, bool Selection, bool Comparison, bool Filtered, bool Ranked)
{
    private const string Position = @"(?:[№#]\s*(?<index>[1-9][0-9]*)\b|\b(?<index>[1-9][0-9]*)[-‑](?:й|а|я|е|у|ю|го|ї|му|им|ій)\b"
        + @"|\b(?:перш|друг|трет|четверт|п['’ʼ]ят|шост|сьом|восьм|дев['’ʼ]ят|десят|(?:перед)?останн)"
        + @"(?:ий|а|я|е|є|у|ю|ого|ього|ої|ьої|ому|ьому|им|ім|ою|ьою|ій)\b)";
    private const string Count = AssistantRequirements.Count;
    private const string GroupNoun = @"(?:варіант|модел|товар|ноутбук|лептоп|смартфон|телефон|монітор|навушник|відеокарт|камер|накопичувач|ssd)\w*";
    private const string PositionedCard = Position + @"(?:\s+" + GroupNoun + @")?";
    private const string Group = @"\b(?:(?:ці|ті|цих|тих|цими|тими|всі|усі|всіх|усіх)\s+" + Count
        + @"|(?:з|із|зі|серед|між)\s+(?:(?:цих|тих|усіх|всіх)\s+)?" + Count
        + @"\b(?!\s*(?:грн|гб|тб|гц|мм|кг|год|вт)\b)|(?<both>обидва|обидві|обох|обома))\b";

    public bool HasScope => Positions.Length > 0 || ExpectedCount is not null || Entire || Filtered || Selection || Ranked;

    public static AssistantShortlistReference Read(string question)
    {
        var scope = StripEntireGroup(question);
        var positions = Ordinal().Matches(scope).Select(ReadPosition).Distinct().ToArray();
        var selectionText = SelectionScope().Replace(scope, " ");
        var selection = SelectCards().Match(selectionText.Trim());
        var group = CountedGroup().Match(scope);
        var ranked = RankedGroup().Match(question);
        var restored = RestoreRanking().Match(question);
        var recalled = IsRecall(question);
        var entire = scope != question;
        var filtered = FilteredGroup().IsMatch(question) || CurrentGroup().IsMatch(question);
        var selectionRequested = recalled || restored.Success || selection.Success && (!selection.Groups["count"].Success
            || ExplicitTrim().IsMatch(question) || AssistantRequirements.Read(question, false).ProductType is null);
        var count = group.Groups["both"].Success ? 2 : AssistantRequirements.ParseCount(group.Groups["count"].Value);
        count ??= ranked.Groups["five"].Success ? 5 : AssistantRequirements.ParseCount(ranked.Groups["count"].Value);
        if (restored.Groups["three"].Success) count = 3;
        if (restored.Groups["five"].Success) count = 5;
        return new(positions, count, selectionRequested ? AssistantRequirements.ParseCount(selection.Groups["count"].Value) : null,
            entire, selectionRequested, CompareCards().IsMatch(question) && (positions.Length > 0 || group.Success || entire || filtered || ranked.Success),
            filtered, ranked.Success || restored.Success || recalled);
    }

    public static bool IsRecall(string question) => RecalledRecommendations().IsMatch(question);

    public static bool RefersToEarlierCount(string question) => EarlierCountedGroup().IsMatch(question);

    public static string StripReferences(string question)
    {
        var text = StripEntireGroup(question);
        text = RankedGroup().Replace(text, " ");
        text = CountedGroupWithNoun().Replace(text, " ");
        text = CurrentGroup().Replace(text, " ");
        text = PositionWithNoun().Replace(text, " ");
        return text.Trim();
    }

    private static string StripEntireGroup(string question) =>
        EntireGroup().Replace(ReturnToGroup().Replace(question, ""), " ");

    public static bool IsComparisonOverview(string question) => Read(question).Comparison
        && ComparisonRequest().IsMatch(FilteredGroup().Replace(StripReferences(question), " "));

    public static bool IsBarePositionQuestion(string question) =>
        Ordinal().IsMatch(question) && BarePosition().IsMatch(StripReferences(question));

    private static int ReadPosition(Match match)
    {
        if (match.Groups["index"] is { Success: true } index)
            return int.TryParse(index.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? value : int.MaxValue;
        var text = match.Value.ToLowerInvariant();
        if (text.StartsWith("передостанн", StringComparison.Ordinal)) return -2;
        return text[..3] switch
        {
            "пер" => 1, "дру" => 2, "тре" => 3, "чет" => 4, "п'я" or "п’я" or "пʼя" => 5,
            "шос" => 6, "сьо" => 7, "вос" => 8, "дев" => 9, "дес" => 10, _ => -1
        };
    }

    [GeneratedRegex(Position, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ordinal();

    [GeneratedRegex(Group, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountedGroup();

    [GeneratedRegex(@"\b(?:(?:(?:з|із|зі|серед|для)\s+)?(?:(?:усієї|всієї|усю|всю)\s+(?:(?:перш|початков)\w*\s+)?|(?:перш|початков)\w*\s+)добірк\w*|(?:з|із|зі|серед)\s+(?:усіх|всіх)\s+початков\w*(?:\s+" + GroupNoun + @")?)\b|\b(?:всі|усі)\s+(?=" + Count + @"\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EntireGroup();

    [GeneratedRegex(@"^\s*(?:а\s+)?поверн\w*\s+до\s+(?:(?:усієї|всієї)\s+)?(?:початкової\s+)?добірки\s*[,.:;–-]+\s*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReturnToGroup();

    [GeneratedRegex(@"\b(?:з|із|зі|серед)\s+(?:них|цих\s+" + Count + @"(?:\s+" + GroupNoun + @")?|(?:цієї|поточної)\s+добірки)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelectionScope();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:тепер\s+)?(?:покажи|залиши?|виведи|дай|вибери|обери)\s+(?:(?:лише|тільки)\s+)?(?:(?:перші\s+)?"
        + Count + @"(?:\s+перші)?(?:\s+" + GroupNoun + @")?|" + PositionedCard
        + @"(?:(?:\s*[,/]\s*|\s+(?:і|й|та)\s+)" + PositionedCard + @")*)(?:\s+(?:з|із)\s+них)?\s*[.!?]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelectCards();

    [GeneratedRegex(@"\b(?:з|із|зі|серед)\s+(?:(?:цієї|тієї|поточної)\s+)?добірки\b|\b(?:з|із|зі|серед)\s+(?:цієї|поточної)\s+пари\b|\b(?:з|із|зі|серед)\s+(?:цього|того|поточного)\s+списку\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CurrentGroup();

    [GeneratedRegex(@"\b(?:з|із|зі|серед|до|[ув])\s+(?:(?:цього|цьому|того(?:\s+самого)?|тому|(?:попереднь|початков|перш)(?:ого|ому))\s+)?(?:топ(?:у|а|і)?(?:[\s\-‑]+" + Count
        + @")?|рейтинг(?:у|ові|і))\b|\b(?:з|із|зі|серед|до|[ув])\s+(?:(?:цієї|цій|тієї|тій|(?:попередн|початков)(?:ьої|ої|ій))\s+)?(?<five>п['’ʼ]ятір(?:ки|ці))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RankedGroup();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:поверни|віднови|покажи\s+знову)\s+(?:(?:попередню|початкову|першу)\s+(?:добірку|(?<three>трійку)|(?<five>п['’ʼ]ятірку))|(?:попередній|початковий|перший)\s+(?:список|рейтинг|топ))\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RestoreRanking();

    [GeneratedRegex(@"\b(?:з|із|зі|серед)\s+тих\s+" + Count + @"\b(?!\s*(?:грн|гб|тб|гц|мм|кг|год|вт)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EarlierCountedGroup();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:це\s+)?(?:ті|тих)\s+" + GroupNoun
        + @"\s*,?\s+(?:які|яких|що)\s+(?:ти\s+)?(?:радив|рекомендував|показував|пропонував)\s*(?:до\s+\d[\d\s]*(?:грн)?)?\s*[?!.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RecalledRecommendations();

    [GeneratedRegex(@"\b(?:порівняй|зістав|відрізня\w*|різня\w*)\b|\bрізниц\w*\s+між\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompareCards();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:тепер\s+)?(?:порівняй|зістав|чим\s+(?:саме\s+)?(?:від)?різня\w*|яка\s+різниця(?:\s+між)?|між\s+яка\s+різниця)\b(?:[\s,]+(?:і|й|та|між|собою|їх)\b)*[\s?!.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComparisonRequest();

    [GeneratedRegex(@"\b(?:ці|ті)\s+варіант\w*\b|\b(?:ті|тих)\s*,?\s+що\s+(?:підійш\w*|підход\w*|залишил\w*|відповіда\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FilteredGroup();

    [GeneratedRegex(Group + @"(?:\s+" + GroupNoun + @")?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountedGroupWithNoun();

    [GeneratedRegex(PositionedCard, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PositionWithNoun();

    [GeneratedRegex(@"\b(?:тільки|лише|перші|залиши?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitTrim();

    [GeneratedRegex(@"^\s*(?:а\s*)?(?:[ув]\s*)?[?!.]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BarePosition();
}
