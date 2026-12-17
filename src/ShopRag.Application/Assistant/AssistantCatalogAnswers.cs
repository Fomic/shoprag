using System.Globalization;
using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

/// <summary>Answers unambiguous questions directly from identified catalog cards.</summary>
internal static partial class AssistantCatalogAnswers
{
    private static readonly CultureInfo Ukrainian = CultureInfo.GetCultureInfo("uk-UA");
    private static readonly string[] ComparisonPriority =
    [
        "Відеокарта", "Графічний чип", "Тип графіки", "Процесор", "Оперативна пам’ять", "Тип оперативної пам’яті", "Накопичувач",
        "Місткість", "Вбудована пам’ять", "Матриця", "Частота оновлення", "Роздільна здатність", "Активне шумозаглушення (ANC)",
        "Заявлена максимальна автономність", "NFC", "5G", "Живлення PoE", "Інтерфейс", "Відеопам’ять", "Вага"
    ];
    private static readonly Field[] Fields =
    [
        new("Діагональ", @"діагонал\w*", "дюймів"),
        new("Матриця", @"матриц\w*"),
        new("Процесор", @"процесор\w*"),
        new("Ядра процесора", @"(?:скільки\s+)?ядер(?:\s+процесор\w*)?|кількіс\w*\s+ядер", "ядер"),
        new("Частота оновлення", @"(?:частот\w*(?:\s+(?:оновленн\w*|екран\w*))?|герцовк\w*|герц\w*)", "Гц"),
        new("Роздільна здатність", @"роздільн\w*\s+здатніст\w*"),
        new("Ступінь захисту", @"(?:ступін\w*|клас|рівен\w*)\s+(?:захист\w*(?:\s+ip)?|ip)|ip\s*[-‑]?\s*захист\w*|захист\w*"),
        new("Вандалозахист", @"(?:клас\s+)?(?:вандалозахист\w*|ik)"),
        new("Вага", @"ваг\w*|важить|(?:най)?(?:важч|легш)\w*", "г"),
        new("Довжина", @"довжин\w*|(?:най)?(?:коротш|довш)\w*", "мм"),
        new("Графічний чип", @"відеокарт\w*|графічн\w*\s+чип\w*|gpu"),
        new("TGP", @"tgp(?:\s+відеокарт\w*)?|(?:ліміт\w*|потужніст\w*)\s+(?:живленн\w*\s+)?(?:відеокарт\w*|gpu)", "Вт"),
        new("Відеопам’ять", @"відеопам['’ʼ]ят\w*", "ГБ"),
        new("Тип оперативної пам’яті", @"тип\w*\s+оперативн\w*\s+пам['’ʼ]ят\w*"),
        new("Оперативна пам’ять", @"(?:оперативн\w*\s+пам['’ʼ]ят\w*|ram|озп)", "ГБ"),
        new("Тип вбудованої пам’яті", @"тип\w*\s+вбудован\w*\s+пам['’ʼ]ят\w*"),
        new("Вбудована пам’ять", @"вбудован\w*\s+пам['’ʼ]ят\w*", "ГБ"),
        new("Місткість", @"місткіс\w*", "ГБ"),
        new("Акумулятор", @"акумулятор\w*|батаре\w*", "мА·год"),
        new("Інтерфейс", @"інтерфейс\w*"),
        new("Кеш накопичувача", @"(?:обсяг\w*\s+)?кеш\w*(?:\s+накопичувач\w*)?"),
        new("Форм-фактор", @"форм[\s-]фактор\w*"),
        new("Ціна", @"цін\w*|вартіст\w*|кошту\w*|(?:най)?(?:дешевш\w*|дорожч\w*)", "грн"),
        new("Наявність", @"(?:у|в)\s+наявност\w*|залишк\w*"),
        new("Пікова яскравість", @"піков\w*\s+яскравіст\w*"),
        new("USB-C Power Delivery", @"usb[\s-]c\s+power\s+delivery"),
        new("Заявлена максимальна автономність", @"(?:заявлен\w*\s+)?(?:максимальн\w*\s+)?автономн\w*", "год"),
        new("Швидка дротова зарядка", @"(?:потужніст\w*\s+)?(?:швидк\w*\s+)?дротов\w*\s+заряд\w*", "Вт"),
        new("Активне шумозаглушення (ANC)", @"anc|активн\w*\s+шумозаглушенн\w*"),
        new("Підключення до двох пристроїв", @"(?:одночасн\w*\s+)?підключенн\w*\s+до\s+двох\s+пристроїв"),
        new("Підключення", @"підключенн\w*|bluetooth"),
        new("Підтримувані протоколи", @"(?:підтримуван\w*\s+)?протокол\w*"),
        new("Живлення PoE", @"(?:живленн\w*\s+(?:через\s+)?)?poe"),
        new("Мікрофон", @"мікрофон\w*"),
        new("Тип клавіатури", @"тип\w*\s+клавіатур\w*|механічн\w*\s+клавіатур\w*"),
        new("Підсвічування клавіатури", @"підсвічуван\w*\s+клавіатур\w*"),
        new("NFC", @"nfc"),
        new("5G", @"5g")
    ];

    public static AssistantReply? TryCreate(string question, IReadOnlyList<AssistantContextProduct> products, bool selectedPage)
    {
        if (products.Count is < 1 or > 4) return null;
        if (TryAnswerStorageCompatibility(question, products) is { } compatibility) return compatibility;
        var text = question.ToLowerInvariant();
        if (NegativeQuestion().IsMatch(text)) return null;
        var fields = ReadFields(text);
        var conditions = AssistantRequirements.Read(text, true, products[0].ProductType, includeQuestionConditions: true);
        if (conditions.RecommendationCount is not null) return null;

        if (ProductsQuestion().IsMatch(text) && (selectedPage || NamedScope().IsMatch(text))
            && conditions.Conditions.Count > 0 && !Disjunction().IsMatch(text[(text.LastIndexOf('§') + 1)..]))
        {
            var checkedFields = conditions.Conditions.Select(condition => condition.Field).Distinct().ToArray();
            if (!ContainsOnlySupportedWording(text, fields, conditions.Conditions)
                || fields.Any(field => !checkedFields.Contains(field.Name))) return null;
            return CheckConditions(products, conditions, checkedFields);
        }

        if (!FactsQuestion().IsMatch(text) || fields.Length == 0 || conditions.Conditions.Any(condition => condition.NumericValue is not null)
            || !ContainsOnlySupportedWording(text, fields, [])) return null;

        var names = fields.Select(field => field.Name).ToArray();
        var direction = Direction().Match(text);
        if (!direction.Success)
        {
            var facts = Describe(products, names);
            var differences = products.Count == 2 && DifferencesQuestion().IsMatch(text)
                ? DescribeDifferences(products, fields) : "";
            return Reply(products, differences.Length == 0 ? facts : $"{differences}\n\n{facts}");
        }
        if (products.Count != 2) return null;
        var numeric = FindDirectionalField(fields, direction.Value);
        return numeric is null ? null : Compare(products, names, numeric, direction.Value);
    }

    public static AssistantReply CompareShortlist(IReadOnlyList<AssistantContextProduct> products)
    {
        var fields = ShortlistAttributes(products)
            .Where(field => products.Select(product => Value(product, field)).OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any())
            .Take(5).Prepend("Ціна").ToArray();
        var heading = products.Count == 1
            ? "У добірці є один доступний у каталозі варіант."
            : "Ось ціни й відмінності, які підтверджують картки товарів.";
        return Reply(products, $"{heading}\n\n{Describe(products, fields)}");
    }

    public static AssistantReply DescribeShortlistDifferences(IReadOnlyList<AssistantContextProduct> products, int maxFields = 6)
    {
        if (products.Count < 2)
            return Reply(products, "У добірці є лише одна картка. Для порівняння потрібні щонайменше дві.");

        var names = products.GroupBy(product => product.Name.Split(" · ", 2)[0], StringComparer.OrdinalIgnoreCase)
            .SelectMany(group =>
            {
                var unique = group.Count() == 1;
                return group.Select(product => (product.ProductId, Name: unique ? group.Key : product.Name));
            })
            .ToDictionary(item => item.ProductId, item => item.Name);
        var differences = ShortlistAttributes(products).Prepend("Ціна").Select(field =>
        {
            var groups = products.Select(product => (product.ProductId, Value: Value(product, field)))
                .Where(item => item.Value is not null)
                .GroupBy(item => AssistantRequirement.NumericAttribute(field, item.Value!)?.ToString("G29", CultureInfo.InvariantCulture)
                    ?? item.Value!, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (groups.Length < 2) return null;
            var values = groups.Select(group => $"{group.First().Value} ({string.Join(", ", group.Select(item => names[item.ProductId]))})");
            return $"- **{field}** — {string.Join(" · ", values)}.";
        }).OfType<string>().Take(maxFields).ToArray();
        var text = differences.Length == 0
            ? "У цій добірці немає підтверджених відмінностей за даними карток."
            : string.Join('\n', differences);
        return Reply(products, AssistantReplyText.LimitLength(text));
    }

    public static AssistantReply DescribeShortlistCommonAttributes(IReadOnlyList<AssistantContextProduct> products)
    {
        if (products.Count < 2)
            return Reply(products, "Для зіставлення спільних характеристик потрібні щонайменше дві картки.");
        var shared = ShortlistAttributes(products).Select(field =>
        {
            var first = Value(products[0], field);
            return first is not null && products.Skip(1).All(product => EqualValues(field, first, Value(product, field)))
                ? $"- **{field}** — {first}." : null;
        }).OfType<string>().ToArray();
        return Reply(products, shared.Length == 0
            ? "У картках добірки немає підтверджених спільних характеристик."
            : AssistantReplyText.LimitLength(string.Join('\n', shared)));
    }

    public static bool IsShortlistFactQuestion(string question) => ReadShortlistQuestion(question, null).Length > 0;

    public static bool AsksForUnqualifiedMemory(string question) =>
        MemoryQuantity().IsMatch(question) && ReadFields(question.ToLowerInvariant()).Length == 0;

    public static string ReuseMemoryField(string question, string previousQuestion) =>
        ReadShortlistQuestion(previousQuestion, null) is
            [{ Name: "Оперативна пам’ять" or "Відеопам’ять" or "Вбудована пам’ять" or "Місткість" } field]
            ? BareMemory().Replace(question, field.Name)
            : question;

    public static bool IsShortlistFilterRequest(string question) =>
        ShortlistFilterPrefix().IsMatch(question.ToLowerInvariant());

    public static bool IsShortlistFilterQuestion(string question, string? productType) =>
        ReadShortlistFilter(question, productType) is not null;

    public static AssistantReply? TryFilterShortlist(string question, IReadOnlyList<AssistantContextProduct> products)
    {
        var requirements = ReadShortlistFilter(question, products[0].ProductType);
        if (requirements is null) return null;
        var checkedFields = requirements.Conditions.Select(condition => condition.Field).Distinct().ToArray();
        var matches = products.Where(product => requirements.Check(product) == "matches").ToArray();
        var related = Array.Empty<AssistantContextProduct>();
        var text = AssistantRequirements.NormalizePanelTerms(question.ToLowerInvariant());
        if (InvertedPanelFilter().IsMatch(text) && !EmphasisWord().IsMatch(text)
            && requirements.Conditions is [{ Field: "Матриця", Operator: "=", Value: "ips" }])
        {
            var ipsLevel = new AssistantRequirement("Матриця", "=", "ips-рівня");
            related = products.Where(product => ipsLevel.Check(product) == true).ToArray();
        }
        if (related.Length > 0)
        {
            var exact = matches.Length > 0 ? $"IPS.\n{Describe(matches, checkedFields)}\n\n" : "";
            return Reply([.. matches, .. related],
                AssistantReplyText.LimitLength($"{exact}Окремо в каталозі позначено IPS-рівень.\n{Describe(related, checkedFields)}"));
        }
        if (matches.Length == 0)
            return new("У попередній добірці немає товарів, для яких каталог підтверджує всі ці умови.", []);
        var lcd = requirements.Conditions is [{ Field: "Матриця", Operator: "=", Value: "lcd" }]
            ? " До LCD належать, зокрема, матриці IPS, VA і TN. Нижче наведено точні позначення з карток." : "";
        return Reply(matches, AssistantReplyText.LimitLength($"Підтверджені варіанти з попередньої добірки.{lcd}\n\n{Describe(matches, checkedFields)}"));
    }

    private static AssistantRequirements? ReadShortlistFilter(string question, string? productType)
    {
        var text = AssistantRequirements.NormalizePanelTerms(question.Trim().ToLowerInvariant());
        var prefix = ShortlistFilterPrefix().Match(text);
        var inverted = prefix.Success ? Match.Empty : InvertedPanelFilter().Match(text);
        if (!prefix.Success && !inverted.Success) return null;
        var conditionsText = prefix.Success ? text[prefix.Length..] : inverted.Groups["panel"].Value;
        if (Disjunction().IsMatch(conditionsText)) return null;
        var requirements = AssistantRequirements.Read(text, false, productType, includeQuestionConditions: true);
        var fields = ReadFields(conditionsText);
        var checkedFields = requirements.Conditions.Select(condition => condition.Field).ToHashSet();
        return requirements.RecommendationCount is null && checkedFields.Count > 0
            && fields.All(field => checkedFields.Contains(field.Name)
                || field.Name == "Графічний чип" && checkedFields.Contains("Тип графіки"))
            && ContainsOnlySupportedWording(conditionsText, fields, requirements.Conditions) ? requirements : null;
    }

    public static AssistantReply DescribeSelection(IReadOnlyList<AssistantContextProduct> products, int? requested)
    {
        var heading = requested > products.Count ? $"У поточній добірці є лише {products.Count}." : "Вибрані товари з попередньої добірки.";
        return Reply(products, AssistantReplyText.LimitLength($"{heading}\n\n{Describe(products, ["Ціна"])}"));
    }

    public static AssistantReply DescribeProduct(AssistantContextProduct product) =>
        Reply([product], Describe([product], ["Ціна", "Наявність"]));

    public static AssistantReply DescribeCheaperAlternatives(AssistantContextProduct anchor,
        IReadOnlyList<AssistantContextProduct> candidates, string shoppingGoal, int count, bool fromShortlist, bool explicitlyRequested)
    {
        var reference = $"{anchor.Name} за {Value(anchor, "Ціна")}";
        if (candidates.Count == 0)
            return new(fromShortlist
                ? $"У цій добірці немає дешевшої альтернативи для {reference} за заданими умовами."
                : $"Дешевшої альтернативи для {reference} за заданими умовами зараз немає в наявності.", []);

        var fields = ShortlistAttributes([anchor]).Take(12).ToArray();
        var performance = AssistantHardwareRanking.RelativePerformance(anchor, candidates, shoppingGoal);
        IEnumerable<AssistantContextProduct> ordered = fromShortlist ? candidates
            : candidates.OrderByDescending(product => Math.Min(performance.GetValueOrDefault(product.ProductId), 1m))
            .ThenByDescending(product => Similarity(anchor, product, fields))
            .ThenBy(product => product.PriceUah)
            .ThenBy(product => product.Sku, StringComparer.Ordinal);
        var products = ordered.Take(count).ToArray();
        var shownFields = anchor.ProductType switch
        {
            "Ноутбук" => new[] { "Процесор", "Графічний чип", "Оперативна пам’ять", "Відеопам’ять", "Накопичувач" },
            "Відеокарта" => ["Графічний чип", "Відеопам’ять", "Довжина"],
            _ => fields.Take(4).ToArray()
        };
        var items = products.Select(product =>
        {
            var details = shownFields.Select(field => (Field: field, Value: Value(product, field)))
                .Where(row => row.Value is not null).Select(row =>
                {
                    var before = Value(anchor, row.Field);
                    var difference = products.Length == 1 && before is not null && !EqualValues(row.Field, before, row.Value)
                        ? $" (у попередньому — {before})" : "";
                    return $"{row.Field} — {row.Value}{difference}";
                });
            var cheaper = (anchor.PriceUah - product.PriceUah).ToString("0.##", Ukrainian);
            return $"- {product.Name}. {string.Join(" · ", details.Prepend($"{Value(product, "Ціна")} · дешевше на {cheaper} грн"))}.";
        });
        var note = performance.TryGetValue(products[0].ProductId, out var retained)
            ? retained switch
            {
                < 0.85m => "\n\nНавіть найближчий дешевший варіант має нижчу довідкову оцінку продуктивності.",
                > 1.15m => "\n\nЗа довідковими тестами перший варіант має вищу оцінку продуктивності.",
                _ => "\n\nЗа довідковими тестами перший варіант близький за продуктивністю."
            }
            : "";
        var heading = products.Length == 1 ? "Є дешевший варіант" : "Є дешевші варіанти";
        if (fromShortlist) heading += " з добірки";
        var shortfall = explicitlyRequested && products.Length < count
            ? $" Знайдено {products.Length} із {count} запитаних."
            : "";
        return Reply(products, AssistantReplyText.LimitLength($"{heading} відносно {reference}.{shortfall}\n\n{string.Join('\n', items)}{note}"));
    }

    public static AssistantReply DescribeBrandAlternatives(AssistantContextProduct anchor, string brand,
        IReadOnlyList<AssistantContextProduct> candidates, string shoppingGoal, int count, decimal? budget, decimal? exceededBudget)
    {
        if (candidates.Count == 0)
        {
            var limit = budget is decimal amount ? $" у межах {amount.ToString("0.##", Ukrainian)} грн" : "";
            return new($"Серед товарів {brand} у наявності немає підтвердженого аналога {anchor.Name}{limit} за цими умовами.", []);
        }

        var fields = anchor.ProductType == "Ноутбук"
            ? new[] { "Графічний чип", "Процесор", "Оперативна пам’ять", "Накопичувач" }
            : ShortlistAttributes([anchor]).Take(4).ToArray();
        var performance = AssistantHardwareRanking.RelativePerformance(anchor, candidates, shoppingGoal);
        var graphics = AssistantHardwareRanking.RelativePerformance(anchor, candidates, "графіка");
        var products = candidates.OrderBy(product => exceededBudget is not null ? product.PriceUah : 0)
            .ThenByDescending(product => Math.Min(performance.GetValueOrDefault(product.ProductId), 1m))
            .ThenByDescending(product => Similarity(anchor, product, fields))
            .ThenBy(product => product.PriceUah)
            .ThenBy(product => product.Sku, StringComparer.Ordinal)
            .Take(count).ToArray();
        var aboveBudget = products.Length == 1 ? "Найближчий за ціною варіант понад цей бюджет." : "Найближчі за ціною варіанти понад цей бюджет.";
        var heading = exceededBudget is decimal maximum
            ? $"У межах {maximum.ToString("0.##", Ukrainian)} грн підтвердженого аналога {anchor.Name} від {brand} немає. {aboveBudget}"
            : $"Для {anchor.Name} є такі альтернативи від {brand}.";
        var items = products.Select(product =>
        {
            var price = Value(product, "Ціна");
            if (exceededBudget is decimal cap)
                price += $" · на {(product.PriceUah - cap).ToString("0.##", Ukrainian)} грн понад бюджет";
            var differences = fields.Select(field =>
            {
                var candidate = Value(product, field);
                var original = Value(anchor, field);
                if (candidate is null) return null;
                return original is null || EqualValues(field, original, candidate)
                    ? $"{field} — {candidate}" : $"{field} — {candidate} (у вихідній моделі — {original})";
            });
            var note = graphics.TryGetValue(product.ProductId, out var graphicsRatio) && graphicsRatio < 0.85m
                ? " За довідковими тестами графіка слабша."
                : performance.TryGetValue(product.ProductId, out var ratio) && ratio < 0.85m
                    ? " За довідковою оцінкою продуктивність нижча." : "";
            return $"- {product.Name}. {string.Join(" · ", differences.Prepend(price).OfType<string>())}.{note}";
        });
        return Reply(products, AssistantReplyText.LimitLength($"{heading}\n\n{string.Join('\n', items)}"));
    }

    private static decimal Similarity(AssistantContextProduct anchor, AssistantContextProduct candidate, string[] fields) =>
        fields.Sum(field =>
        {
            var reference = Value(anchor, field);
            var actual = Value(candidate, field);
            if (reference is null || actual is null) return 0m;
            if (EqualValues(field, reference, actual)) return 1m;
            var left = AssistantRequirement.NumericAttribute(field, reference);
            var right = AssistantRequirement.NumericAttribute(field, actual);
            return left is > 0 && right is > 0 ? Math.Min(left.Value, right.Value) / Math.Max(left.Value, right.Value) : 0m;
        });

    public static AssistantReply? TryAnswerShortlistFact(string question, IReadOnlyList<AssistantContextProduct> products)
    {
        if (products is [{ Brand: { Length: > 0 } brand }])
            question = Regex.Replace(question, $@"(\b(?:цей|ця|цю|цього|цієї)\s+){Regex.Escape(brand)}\b", "$1",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var fields = ReadShortlistQuestion(question, products[0].ProductType, allowBareField: true);
        if (fields.Length == 0) return null;
        var names = fields.Select(field => field.Name).ToArray();
        var direction = ShortlistDirection().Match(question.ToLowerInvariant());
        if (direction.Success && FindDirectionalField(fields, direction.Value) is Field ranked)
        {
            var cards = products.Select(product => (Product: product, Number: Number(product, ranked)))
                .Where(item => item.Number.HasValue).ToArray();
            if (cards.Length == 0)
                return new($"У попередніх картках бракує даних за параметром «{ranked.Name}».", []);

            var lower = LowerDirection().IsMatch(direction.Value);
            var winner = lower ? cards.MinBy(item => item.Number) : cards.MaxBy(item => item.Number);
            var label = (lower, ranked.Name) switch
            {
                (true, "Ціна") => "Найнижча підтверджена ціна в цій добірці",
                (false, "Ціна") => "Найвища підтверджена ціна в цій добірці",
                (true, _) => $"Найменше підтверджене значення параметра «{ranked.Name}»",
                _ => $"Найбільше підтверджене значення параметра «{ranked.Name}»"
            };
            return Reply([winner.Product], $"{label} — {Value(winner.Product, ranked.Name)} у {winner.Product.Name}.");
        }

        var facts = Describe(products, names);
        if (fields is [var field] && field.Unit is not null && DifferenceTerm().IsMatch(question))
        {
            var values = products.Select(product => Number(product, field)).OfType<decimal>().ToArray();
            if (values.Length == products.Count && values.Length > 1)
            {
                var difference = (values.Max() - values.Min()).ToString("0.##", Ukrainian);
                facts = $"Різниця між крайніми значеннями — {difference} {field.Unit}.\n\n{facts}";
            }
        }
        return Reply(products, AssistantReplyText.LimitLength(facts));
    }

    private static Field[] ReadShortlistQuestion(string question, string? type, bool allowBareField = false)
    {
        var text = FactualResponseRequest().Replace(AssistantShortlistReference.StripReferences(question).ToLowerInvariant(), "").Trim();
        if (!allowBareField && !ShortlistFactPrefix().IsMatch(text) && !AssistantShortlistReference.Read(question).HasScope) return [];
        if (type == "SSD") text = BareMemory().Replace(text, "місткість");
        var fields = ReadFields(text);
        if (fields.Length == 0) return [];
        var remaining = ShortlistWords().Replace(ShortlistDirection().Replace(text, " "), " ");
        return ContainsOnlySupportedWording(remaining, fields, []) ? fields : [];
    }

    private static bool EqualValues(string field, string first, string? other) =>
        other is not null && (first.Equals(other, StringComparison.OrdinalIgnoreCase)
            || AssistantRequirement.NumericAttribute(field, first) is decimal number
            && number == AssistantRequirement.NumericAttribute(field, other));

    public static IEnumerable<string> ShortlistAttributes(IReadOnlyList<AssistantContextProduct> products)
    {
        var known = products.SelectMany(product => product.Attributes.Keys).ToHashSet(StringComparer.Ordinal);
        known.Remove("Ціна");
        return ComparisonPriority.Concat(known.Order(StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).Where(known.Contains);
    }

    private static Field[] ReadFields(string text)
    {
        var matches = Fields.SelectMany(field => field.Term.Matches(text).Select(match => (Field: field, Match: match)))
            .OrderByDescending(item => item.Match.Length).ThenBy(item => item.Match.Index);
        var accepted = new List<(Field Field, Match Match)>();
        foreach (var match in matches)
            if (!accepted.Any(item => item.Match.Index < match.Match.Index + match.Match.Length
                && match.Match.Index < item.Match.Index + item.Match.Length))
                accepted.Add(match);
        return accepted.OrderBy(item => item.Match.Index).Select(item => item.Field).Distinct().ToArray();
    }

    private static bool ContainsOnlySupportedWording(string text, IReadOnlyList<Field> fields, IReadOnlyList<AssistantRequirement> conditions)
    {
        foreach (var condition in conditions)
            text = text.Replace(condition.Value, " ", StringComparison.OrdinalIgnoreCase);
        if (conditions.Any(condition => condition.Field == "Тип графіки"))
            text = GraphicsTypeWording().Replace(text, " ");
        foreach (var field in fields)
            text = field.Term.Replace(text, " ");
        text = EmphasisWord().Replace(text, " ");
        text = Direction().Replace(text, " ");
        text = SupportedWords().Replace(text, " ");
        return !text.Any(char.IsLetterOrDigit);
    }

    private static AssistantReply CheckConditions(IReadOnlyList<AssistantContextProduct> products, AssistantRequirements conditions,
        IReadOnlyList<string> fields)
    {
        var outcomes = products.Select(product => (Product: product, Status: conditions.Check(product))).ToArray();
        var matching = outcomes.Where(row => row.Status == "matches").Select(row => row.Product.Name).ToArray();
        var unknown = outcomes.Where(row => row.Status == "unconfirmed").Select(row => row.Product.Name).ToArray();
        var opening = matching.Length > 0 ? $"Заданим умовам відповідають {string.Join(", ", matching)}."
            : unknown.Length == 0 ? "Жоден із зазначених товарів не відповідає заданим умовам."
            : "Серед зазначених товарів немає варіанта з підтвердженою відповідністю всім умовам.";
        if (unknown.Length > 0)
            opening += $" Бракує даних для перевірки {string.Join(", ", unknown)}.";
        return Reply(products, $"{opening}\n\n{Describe(products, fields)}");
    }

    private static Field? FindDirectionalField(IReadOnlyList<Field> fields, string direction)
    {
        if (direction.StartsWith("най", StringComparison.Ordinal)) direction = direction[3..];
        var namedField = direction switch
        {
            var d when d.StartsWith("легш", StringComparison.Ordinal) || d.StartsWith("важч", StringComparison.Ordinal) => "Вага",
            var d when d.StartsWith("коротш", StringComparison.Ordinal) || d.StartsWith("довш", StringComparison.Ordinal) => "Довжина",
            var d when d.StartsWith("дешевш", StringComparison.Ordinal) || d.StartsWith("дорожч", StringComparison.Ordinal) => "Ціна",
            _ => null
        };
        var candidates = fields.Where(field => field.Unit is not null && (namedField is null || field.Name == namedField)).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    private static AssistantReply Compare(IReadOnlyList<AssistantContextProduct> products, IReadOnlyList<string> fields,
        Field field, string direction)
    {
        var first = Number(products[0], field);
        var second = Number(products[1], field);
        var opening = $"За параметром «{field.Name}» в каталозі бракує підтверджених числових значень для порівняння.";
        if (first is decimal x && second is decimal y)
        {
            if (x == y) opening = $"За параметром «{field.Name}» значення однакові.";
            else
            {
                var smaller = LowerDirection().IsMatch(direction);
                var winner = (smaller ? x < y : x > y) ? products[0] : products[1];
                var delta = Math.Abs(x - y).ToString("0.##", Ukrainian);
                opening = $"{winner.Name} має {(smaller ? "менше" : "більше")} значення параметра «{field.Name}». Різниця — {delta} {field.Unit}.";
            }
        }
        return Reply(products, $"{opening}\n\n{Describe(products, fields)}");
    }

    private static decimal? Number(AssistantContextProduct product, Field field) => field.Name == "Ціна"
        ? product.PriceUah
        : Value(product, field.Name) is string raw ? AssistantRequirement.NumericAttribute(field.Name, raw) : null;

    private static string Describe(IReadOnlyList<AssistantContextProduct> products, IReadOnlyList<string> fields) =>
        string.Join('\n', products.Select(product => $"- {product.Name}. " +
            string.Join(" · ", fields.Select(field => $"{field} — {Value(product, field) ?? "у каталозі не вказано"}")) + "."));

    private static string DescribeDifferences(IReadOnlyList<AssistantContextProduct> products, IEnumerable<Field> fields) =>
        string.Join(' ', fields.Select(field =>
        {
            var first = Value(products[0], field.Name);
            var second = Value(products[1], field.Name);
            if (first is null || second is null) return "";
            var x = Number(products[0], field);
            var y = Number(products[1], field);
            if (first.Equals(second, StringComparison.OrdinalIgnoreCase) || x is not null && x == y)
                return $"За параметром «{field.Name}» значення однакові.";
            return x is not decimal left || y is not decimal right ? ""
                : $"{(left > right ? products[0].Name : products[1].Name)} має більше значення параметра «{field.Name}».";
        }).Where(line => line.Length > 0));

    private static string? Value(AssistantContextProduct product, string field) => field switch
    {
        "Ціна" => $"{product.PriceUah.ToString("0.##", Ukrainian)} грн",
        "Наявність" => $"{product.StockQuantity} шт",
        _ => AssistantRequirement.ReadAttribute(product, field) is { } value && !string.IsNullOrWhiteSpace(value) ? value : null
    };

    private static AssistantReply Reply(IReadOnlyList<AssistantContextProduct> products, string text) =>
        new(text, products.Select(product => new AssistantProductLink(product.ProductId, product.Name)).ToArray());

    private sealed record Field(string Name, string Pattern, string? Unit = null)
    {
        public Regex Term { get; } = new(@"\b(?:" + Pattern + @")\b", RegexOptions.CultureInvariant);
    }

    [GeneratedRegex(@"^\s*(?:чи|що\s+(?:підійд\w*|підход\w*|обрат\w*|взят\w*)|як\w*\s+(?:з|із|серед))\b", RegexOptions.CultureInvariant)]
    private static partial Regex ProductsQuestion();

    [GeneratedRegex(@"\b(?:з|із|серед|між)\s+§|\b(?:один|одна|обидва|обидві)\s+(?:з|із|серед)\s+§", RegexOptions.CultureInvariant)]
    private static partial Regex NamedScope();

    [GeneratedRegex(@"\b(?:або|чи)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Disjunction();

    private const string FilterGroup = @"(?:з|із|зі|серед)\s+(?:них|(?:початкової\s+)?добірки|запропонованих(?:\s+(?:варіантів|моделей))?|(?:цих|тих)\s+(?:варіантів|моделей|" + AssistantRequirements.Count + @"))\b";
    private const string FilterQuestionWord = @"(?:(?:[ув]\s+)?(?:як\w*|котр\w*)|[ув]\s+кого|хто)\b";

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:" + FilterQuestionWord + @"\s+" + FilterGroup
        + @"|" + FilterGroup + @"\s+" + FilterQuestionWord
        + @"|(?:(?:з|із|серед)\s+них\s+)?(?:залиши?|покажи|відбери|знайди)\s+(?:(?:з|із|серед)\s+них\s+)?(?:(?:тільки|лише)\s+)?ті\s*,?\s*що\b)",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShortlistFilterPrefix();

    [GeneratedRegex(@"^\s*(?:а\s+)?(?:з|із|зі)\s+(?:(?:саме|матрицею)\s+)*(?<panel>ips(?:[‑–-]рівня| black)?|lcd|oled|amoled|va|tn)\s*,?\s+(?:які|який|яка)\s+(?:з|із|зі|серед)\s+них[\s.!?]*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex InvertedPanelFilter();

    [GeneratedRegex(@"\b(?:дискретн\w*|інтегрован\w*|вбудован\w*|графік\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex GraphicsTypeWording();

    [GeneratedRegex(@"^\s*чи\s+не\b", RegexOptions.CultureInvariant)]
    private static partial Regex NegativeQuestion();

    [GeneratedRegex(@"^\s*чим\s+відрізня\w*\b", RegexOptions.CultureInvariant)]
    private static partial Regex DifferencesQuestion();

    [GeneratedRegex(@"^\s*(?:як(?:ий|а|і|у|е|ого)|у\s+кого|хто|чи|порівняй\w*|назви|покажи|скільки|чим\s+відрізня\w*)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex FactsQuestion();

    [GeneratedRegex(@"\b(?:вищ\w*|нижч\w*|більш\w*|менш\w*|легш\w*|важч\w*|коротш\w*|довш\w*|дешевш\w*|дорожч\w*|швидш\w*)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex Direction();

    [GeneratedRegex(@"\bсаме\b", RegexOptions.CultureInvariant)]
    private static partial Regex EmphasisWord();

    [GeneratedRegex(@"^(?:най)?(?:нижч|менш|легш|коротш|дешевш)", RegexOptions.CultureInvariant)]
    private static partial Regex LowerDirection();

    [GeneratedRegex(@"^\s*(?:(?:а|і|й|та|тоді|тепер)\s+)?(?:як\w*|котр\w*|що|скільки|чи|пока[зж]\w*|назв\w*|порівняй|зістав|чим|вкаж\w*|скаж\w*|[ув]|вони|його|її|цей|ця)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShortlistFactPrefix();

    [GeneratedRegex(@"(?:[.!?]\s*|[,\s]+)(?:(?:дай|скажи|назви|вкажи)\s+)?(?:тільки|лише)\s+підтверджен\w*\s+(?:числ\w*|значенн\w*|факт\w*|дан\w*)[.!?]*\s*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex FactualResponseRequest();

    [GeneratedRegex(@"\b(?:най(?:вищ|нижч|більш|менш|легш|важч|коротш|довш|дешевш|дорожч|швидш)\w*|(?:вищ|нижч|більш|менш|легш|важч|коротш|довш|дешевш|дорожч)\w*)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShortlistDirection();

    [GeneratedRegex(@"\b(?:а|він|вона|вони|нього|неї|ньому|ній|них|ними|їх|його|її|цей|ця|цієї|цього|цій|цьому|цю|тоді|тепер|там|ще|кожн\w*|обсяг\w*|варіант\w*|модел\w*|добірк\w*|запропонован\w*|щодо|про|їхн\w*|скаж\w*|зістав\w*|котр\w*|усієї|всієї|пар[аиіу]|ноутбук\w*|лептоп\w*|смартфон\w*|монітор\w*|(?:ip[ -])?камер\w*|підтриму\w*|записан\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ShortlistWords();

    [GeneratedRegex(@"\bпам[’'ʼ]ят\w*\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BareMemory();

    [GeneratedRegex(@"\b(?:скільки|обсяг\w*)\s+пам[’'ʼ]ят\w*\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MemoryQuantity();

    [GeneratedRegex(@"\bрізниц\w*\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DifferenceTerm();

    [GeneratedRegex(@"\b(?:який|яка|які|яку|яке|якого|у|в|від|до|під|з|із|серед|між|кого|хто|чи|і|й|та|або|що|обох|обидва|обидві|хоча|б|один|одна|потрібн\w*|підход\w*|підійд\w*|має|мають|є|якщо|не|мінімум|максимум|принаймні|щонайменше|понад|також|їхн\w*|тип\w*|пока[зж]\w*|зафіксован\w*|вказан\w*|зазначен\w*|підтвердж\w*|катало[гз]\w*|картц\w*|картк\w*|за|по|для|скільки|назви|порівняй\w*|чим|відрізня\w*|різниц\w*|вкажи|на|два|двох|цих|відеокарт\w*|навушник\w*|ssd|ссд|накопичувач\w*|грам\w*|міліметр\w*|ват\w*|заповнен\w*|поле)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex SupportedWords();
}
