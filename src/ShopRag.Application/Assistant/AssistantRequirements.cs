using System.Globalization;
using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal sealed partial record AssistantRequirements(string? ProductType, bool Recommends, int? RecommendationCount,
    IReadOnlyList<AssistantRequirement> Conditions)
{
    private static readonly Dictionary<string, int> CountWords = new(StringComparer.Ordinal)
    {
        ["один"] = 1, ["одну"] = 1, ["одне"] = 1, ["одні"] = 1, ["одна"] = 1,
        ["два"] = 2, ["дві"] = 2, ["три"] = 3, ["чотири"] = 4, ["п'ять"] = 5, ["шість"] = 6,
        ["двох"] = 2, ["двома"] = 2, ["трьох"] = 3, ["трьома"] = 3, ["чотирьох"] = 4, ["чотирма"] = 4,
        ["п'яти"] = 5, ["п'ятьох"] = 5, ["п'ятьма"] = 5,
        ["сім"] = 7, ["вісім"] = 8, ["дев'ять"] = 9, ["десять"] = 10, ["одинадцять"] = 11,
        ["дванадцять"] = 12, ["тринадцять"] = 13, ["чотирнадцять"] = 14, ["п'ятнадцять"] = 15,
        ["шістнадцять"] = 16, ["сімнадцять"] = 17, ["вісімнадцять"] = 18, ["дев'ятнадцять"] = 19, ["двадцять"] = 20
    };
    internal const string Count = @"(?<count>[1-9][0-9]*|один|одну|одне|одні|одна|два|дві|двох|двома|три|трьох|трьома|чотири|чотирьох|чотирма|п['’ʼ]ять(?:ох|ма)?|п['’ʼ]яти|шість|сім|вісім|дев['’ʼ]ять|десять|одинадцять|дванадцять|тринадцять|чотирнадцять|п['’ʼ]ятнадцять|шістнадцять|сімнадцять|вісімнадцять|дев['’ʼ]ятнадцять|двадцять)";
    private const string RecommendationVerb = @"(?:порад\w*|порекоменду\w*|обери|вибери|рекомендуй|підбер\w*|покажи|знайди|запропонуй|дай|надай)";
    private const string CountedProduct = @"(?:товар\w*|варіант\w*|модел\w*|рекомендаці\w*|навушник\w*|ноутбук\w*|смартфон\w*|телефон\w*|монітор\w*|відеокарт\w*|radeon|geforce|камер\w*|ssd|ссд|накопичувач\w*)";
    internal const string GpuNumber = @"\d{3,4}(?:\s+(?:ti(?: super)?|super|xtx?))?";
    internal const string GpuChip = @"(?:rtx|gtx|rx)\s*" + GpuNumber;
    private const string GpuLabel = @"(?:відеокарт\w*|графічн\w*\s+чип\w*|gpu)";
    private const string GpuShorthand = @"(?:" + GpuLabel + @"\s*[:=]?\s+" + GpuNumber
        + @"\b(?!\s*(?:грн|uah|гб|gb|гц|hz|мгц|mhz|вт|w)\b)|" + GpuNumber + @"\s+" + GpuLabel + ")";

    private static readonly (string Type, string Pattern)[] ProductTypes =
    [
        ("Ноутбук", @"\b(?:ноутбук|лептоп)\w*\b"), ("Смартфон", @"\b(?:смартфон|телефон)\w*\b"),
        ("Монітор", @"\bмонітор\w*\b"), ("Навушники", @"\b(?:(?:навушник|гарнітур)\w*|tws)\b"),
        ("Відеокарта", @"\b(?:відеокарт\w*|radeon|geforce)\b"),
        ("IP-камера", @"\b(?:ip[ -]камер\w*|камер\w*)\b"), ("SSD", @"\b(?:ssd|ссд|накопичувач\w*)\b")
    ];

    internal static string? CanonicalProductType(string? name) =>
        ProductTypes.FirstOrDefault(entry => string.Equals(entry.Type, name, StringComparison.OrdinalIgnoreCase)).Type ?? name;

    public static AssistantRequirements Read(string question, bool hasNamedProducts, string? namedType = null,
        bool includeQuestionConditions = false, bool inferGamingGraphics = true)
    {
        var text = NormalizePanelTerms(question.ToLowerInvariant().Replace('\u00A0', ' ').Replace('\u202F', ' '));
        var type = namedType ?? ReadProductType(text);
        text = Thousands().Replace(text, match => TryDecimal(match.Groups["amount"].Value, out var amount)
            ? $"{(amount * 1000).ToString(CultureInfo.InvariantCulture)} грн" : match.Value);
        if (!hasNamedProducts && type is not null)
        {
            text = ShortBudget().Replace(text, match =>
                $"{match.Groups["bound"].Value}{match.Groups["amount"].Value}{(match.Groups["thousands"].Success ? "000" : "")} грн");
        }
        var recommendationCount = ReadRecommendationCount(text);
        var recommends = recommendationCount is not null || Recommendation().IsMatch(text)
            || !hasNamedProducts && type is not null && ProductLookup().IsMatch(text);
        if (!recommends && !includeQuestionConditions) return new(type, false, null, []);
        var conditions = new List<AssistantRequirement>();
        var previousQuantityEnd = 0;
        var quantities = Quantity().Matches(text).ToArray();
        for (var index = 0; index < quantities.Length; index++)
        {
            var quantity = quantities[index];
            var before = text[Math.Max(0, quantity.Index - 44)..quantity.Index];
            var after = text[(quantity.Index + quantity.Length)..];
            var unit = quantity.Groups["unit"].Value;
            var withoutSpace = quantity.Groups["unit"].Index == quantity.Groups["number"].Index + quantity.Groups["number"].Length;
            if (unit == "g" && withoutSpace && !before.Contains("ваг", StringComparison.Ordinal)) continue;
            var operation = OperationBefore(before);
            var field = unit switch
            {
                "грн" or "uah" or "гривня" or "гривні" or "гривень" or "гривню" => "Ціна",
                "мм" or "mm" or "см" or "cm" when type == "Відеокарта" => "Довжина",
                "мм" or "mm" when type is null => "Довжина",
                "кг" or "kg" or "г" or "g" => "Вага",
                "гц" or "hz" when type is "Ноутбук" or "Смартфон" or "Монітор" or null => "Частота оновлення",
                "год" or "годин" or "години" or "h" when type is "Навушники" or null => "Заявлена максимальна автономність",
                "мс" or "ms" when type == "Монітор" => "Час відгуку GtG",
                "вт" or "w" when type == "Смартфон" => "Швидка дротова зарядка",
                "вт" or "w" when type == "Монітор" && Regex.IsMatch(before, @"usb[\s-]*c|power\s+delivery|\bpd\b") => "USB-C Power Delivery",
                "ма·год" or "мач" or "mah" when type == "Смартфон" => "Акумулятор",
                "мп" or "mp" when type == "Смартфон" => before.Contains("фронтал", StringComparison.Ordinal) ? "Фронтальна камера" : "Основна камера",
                "дюйм" or "дюйми" or "дюймів" or "дюймовий" or "дюймова" or "дюймові" or "″" or "\"" => "Діагональ",
                _ => MemoryField(text, quantity, type, hasNamedProducts, operation,
                    index + 1 < quantities.Length ? quantities[index + 1] : null)
            };
            if (field is null || !TryDecimal(quantity.Groups["number"].Value, out var value)) continue;
            var normalized = unit switch { "кг" or "kg" or "тб" or "tb" => value * 1000, "см" or "cm" => value * 10, _ => value };
            if (operation == "=" && Regex.IsMatch(after, @"^\s*(?:і|та|або)\s+(?:більше|вище)\b")) operation = ">=";
            var condition = new AssistantRequirement(field, operation, quantity.Value.Replace("-дюйм", " дюйм", StringComparison.Ordinal), normalized,
                unit is "тб" or "tb" && operation == "=" ? value * 1024 : null);
            if (!hasNamedProducts && conditions.LastOrDefault() is { Operator: "=", NumericValue: not null } previous
                && condition.Operator == "=" && previous.Field == condition.Field
                && Alternative().IsMatch(text[previousQuantityEnd..quantity.Index]))
            {
                conditions[^1] = previous with
                {
                    Value = $"{previous.Value} або {condition.Value}",
                    NumericOptions = previous.ExactNumbers().Concat(condition.ExactNumbers()).Distinct().ToArray()
                };
            }
            else conditions.Add(condition);
            previousQuantityEnd = quantity.Index + quantity.Length;
        }

        if (type == "Ноутбук")
        {
            var graphics = AddToken("Тип графіки", @"\b(?:дискретн\w*|інтегрован\w*|вбудован\w*(?=\s+(?:відеокарт\w*|графік\w*|gpu\b)))",
                value => value.StartsWith("дискретн", StringComparison.Ordinal) ? "Дискретна" : "Інтегрована");
            if (inferGamingGraphics && !graphics && HasGamingIntent(text))
                conditions.Add(new("Тип графіки", "=", "Дискретна"));
            AddToken("Тип накопичувача", @"\b(?:ssd|emmc)\b");
            AddToken("Операційна система", @"\b(?:windows|mac|macos|linux|dos)\b",
                value => value == "macos" ? "Mac" : value);
        }

        AddToken("Матриця", @"(?<![\w‑–-])(?:qd[‑–-]oled|woled|ips black|ips[‑–-]рівня|oled|amoled|ips|lcd|va|tn)(?!\w)(?![‑–-](?!(?:монітор|ноутбук|екран|матриц|диспле|панел|смартфон)\w*\b))",
            value => value.Replace('‑', '-').Replace('–', '-'));
        if (type is "Ноутбук" or "Монітор" or "IP-камера" or "Смартфон")
            AddToken("Роздільна здатність", @"\b(?:\d{3,4}\s*[×xх]\s*\d{3,4}|4k|qhd|(?:full\s*hd|fhd))\b",
                value => value switch { "4k" => "3840 × 2160", "qhd" => "2560 × 1440",
                    "full hd" or "fullhd" or "fhd" => "1920 × 1080", _ => value });
        AddToken("Ступінь захисту", @"\bip[0-9x]{2}\b");
        const string pcie = @"pcie\s*[345](?:\.0)?(?:\s*[xх]\s*[1248])?";
        AddToken("Інтерфейс", type == "SSD" ? $@"\b(?:{pcie}|sata)\b" : $@"\b{pcie}\b");
        if (type is "Ноутбук" or "Відеокарта")
            AddToken("Графічний чип", $@"\b(?:{GpuChip}|{GpuShorthand})\b",
                value => Regex.Match(value, $@"\b(?:{GpuChip}|{GpuNumber})\b", RegexOptions.CultureInvariant).Value);
        else
            AddToken("Графічний чип", $@"\b{GpuChip}\b");
        if (Regex.IsMatch(text, @"\bm\s*\.\s*2\s*[- ]?\s*2280\b")) conditions.Add(new("Форм-фактор", "=", "M.2-2280"));
        if (type == "SSD")
        {
            AddFlag("Радіатор", @"\bрадіатор\w*\b");
        }
        if (type == "Монітор")
            AddToken("Форма екрана", @"\b(?:вигнут\w*|плоск\w*)\b",
                value => value.StartsWith("вигнут", StringComparison.Ordinal) ? "Вигнутий" : "Плоский");
        AddToken("Формат", @"\b(?:tws|повнорозмірн\w*|накладн\w*)\b", value => value.StartsWith("повнорозмірн", StringComparison.Ordinal)
            ? "Повнорозмірні" : value.StartsWith("накладн", StringComparison.Ordinal) ? "Накладні" : value);
        AddToken("Кодеки", @"\bldac\b");
        AddToken("Процесор", @"\bryzen(?:\s+[3579](?:\s+\d{4}[a-z]{0,3})?)?\b");
        if (type == "Ноутбук")
            AddToken("Wi-Fi", @"\bwi[\s-]?fi\s*[567](?:e)?\b");
        else
            AddToken("Підключення", @"\bwi[\s-]?fi\b");
        AddFlag("Активне шумозаглушення (ANC)", @"\b(?:anc|(?:активн\w*\s+)?шумозаглушенн\w*|шумоподав\w*)\b");
        AddFlag("Живлення PoE", @"\bpoe\b");
        AddFlag("Сенсорний екран", @"\bсенсорн\w*\b");
        if (type == "Навушники")
        {
            AddFlag("Мікрофон", @"\bмікрофон\w*\b|\bдля\s+(?:відео)?дзвінк\w*\b");
            AddFlag("Підключення до двох пристроїв", @"\b(?:multipoint|мультипойнт)\b|підключенн\w*\s+до\s+двох\s+пристроїв");
            AddToken("Підключення", @"\b(?:дротов\w*|bluetooth|блютуз\w*)\b",
                value => value.StartsWith("дротов", StringComparison.Ordinal) ? "Дротове" : "Bluetooth");
        }
        if (type == "IP-камера")
        {
            AddToken("Встановлення", @"\b(?:вуличн\w*|на\s+вулиц\w*|для\s+вулиц\w*|для\s+приміщенн\w*|у\s+приміщенн\w*)\b",
                value => value.Contains("вулиц", StringComparison.Ordinal) || value.StartsWith("вуличн", StringComparison.Ordinal)
                    ? "На вулиці" : "У приміщенні");
            AddToken("Підтримувані протоколи", @"\b(?:rtsp|onvif|https?)\b", allowMultiple: true);
        }
        AddFlag("NFC", @"\bnfc\b");
        if (type == "Смартфон")
        {
            AddFlag("5G", @"\b5g\b");
            AddFlag("Бездротова зарядка", @"\bбездротов\w*\s+заряд\w*\b");
        }
        AddFlag("Двостороннє аудіо", @"двосторонн\w*\s+аудіо");
        return new(type, recommends, recommendationCount, conditions.Distinct().ToArray());

        bool AddToken(string field, string pattern, Func<string, string>? format = null, bool allowMultiple = false)
        {
            var matches = Regex.Matches(text, pattern, RegexOptions.CultureInvariant).ToArray();
            if (matches.Length == 0) return false;
            string Format(Match match) => format?.Invoke(match.Value) ?? match.Value;
            var values = matches.Select(Format).Distinct(StringComparer.Ordinal).ToArray();
            if (values.Length == 1)
            {
                conditions.Add(new(field, NegatedBefore(text, matches[0].Index) ? "!=" : "=", values[0]));
            }
            else if (!hasNamedProducts && matches.Zip(matches.Skip(1), (first, next) =>
                         Alternative().IsMatch(text[(first.Index + first.Length)..next.Index])).All(joined => joined))
            {
                conditions.Add(new(field, "=", string.Join(" або ", values), Options: values));
            }
            else if (allowMultiple)
            {
                foreach (var match in matches)
                    conditions.Add(new(field, NegatedBefore(text, match.Index) ? "!=" : "=", Format(match)));
            }
            return true;
        }

        void AddFlag(string field, string pattern)
        {
            var values = Regex.Matches(text, pattern, RegexOptions.CultureInvariant)
                .Select(match => NegatedBefore(text, match.Index)).Distinct().ToArray();
            if (values.Length == 1) conditions.Add(new(field, "=", values[0] ? "Ні" : "Так"));
        }
    }

    internal static bool HasGamingIntent(string question) =>
        GamingLaptop().Match(question.ToLowerInvariant()) is { Success: true } match && !match.Groups["negated"].Success;

    private static string? ReadProductType(string text)
    {
        var mentions = ProductTypes.Select(item => (item.Type, Match: Regex.Match(text, item.Pattern, RegexOptions.CultureInvariant)))
            .Where(item => item.Match.Success).OrderBy(item => item.Match.Index).ToArray();
        if (mentions.Length == 0) return null;
        var (type, first) = mentions[0];
        if (mentions.Length == 1) return type;
        var second = mentions[1];
        var join = text[(first.Index + first.Length)..second.Match.Index];
        if (Alternative().IsMatch(join)) return null;
        return Regex.IsMatch(text[..first.Index], @"\bдля\s*$") ? second.Type : type;
    }

    public string Check(AssistantContextProduct product)
    {
        var results = Conditions.Select(condition => condition.Check(product)).ToArray();
        return results.Contains(false) ? "fails" : results.Contains(null) ? "unconfirmed" : "matches";
    }

    private static int? ReadRecommendationCount(string text)
    {
        var match = CountAfterVerb().Match(text);
        if (!match.Success) match = TopCount().Match(text);
        if (!match.Success && (Recommendation().IsMatch(text) || ProductLookup().IsMatch(text)))
        {
            match = CountAfterRankingModifier().Match(text);
            if (!match.Success) match = CountBeforeProduct().Match(text);
            if (!match.Success) match = CountInSeparatePhrase().Match(text);
        }
        return ParseCount(match.Groups["count"].Value);
    }

    internal static int? ParseCount(string value)
    {
        if (value.Length == 0) return null;
        var count = value.ToLowerInvariant().Replace('’', '\'').Replace('ʼ', '\'');
        if (CountWords.TryGetValue(count, out var spelled)) return spelled;
        return int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : int.MaxValue;
    }

    private static string OperationBefore(string text)
    {
        var match = Bound().Match(text);
        return match.Value.Trim() switch
        {
            "до" or "максимум" or "в межах" or "у межах" or "≤" or "<=" => "<=",
            "менше" or "<" => "<",
            "від" or "мінімум" or "щонайменше" or "принаймні" or "хоча б" or "≥" or ">=" => ">=",
            "понад" or "більше" or ">" => ">",
            var value when LowerComparison().IsMatch(value) => "<",
            var value when HigherComparison().IsMatch(value) => ">",
            var value when value.StartsWith("не більш", StringComparison.Ordinal) => "<=",
            var value when value.StartsWith("не менш", StringComparison.Ordinal) => ">=",
            var value when value.StartsWith("бюджет", StringComparison.Ordinal) => "<=",
            _ => "="
        };
    }

    private static string? MemoryField(string text, Match quantity, string? type, bool named, string operation, Match? next = null)
    {
        if (quantity.Groups["unit"].Value is not ("гб" or "gb" or "тб" or "tb")) return null;
        var start = Math.Max(0, quantity.Index - 38);
        var end = Math.Min(text.Length, quantity.Index + quantity.Length + 27);
        var nearby = text[start..end];
        if (nearby.Contains("microsd", StringComparison.Ordinal) || nearby.Contains("micro sd", StringComparison.Ordinal))
            return "Карта пам’яті microSD";
        var left = text[start..quantity.Index];
        var right = text[(quantity.Index + quantity.Length)..end];
        // Bind each quantity to its own clause so "8 GB RAM, 256 GB storage" cannot become two RAM constraints.
        left = ClauseDivider().Split(left)[^1];
        right = ClauseDivider().Split(right)[0].TrimStart();
        var followingLabel = MemoryLabels().Match(right);
        var label = followingLabel is { Success: true, Index: 0 }
            ? followingLabel.Value : MemoryLabels().Matches(left).LastOrDefault()?.Value;
        if (label is not null)
        {
            if (label.StartsWith("відеопам", StringComparison.Ordinal)) return "Відеопам’ять";
            if (label is "ram" or "озп" || label.StartsWith("оператив", StringComparison.Ordinal)) return "Оперативна пам’ять";
            if (label.StartsWith("вбудован", StringComparison.Ordinal)) return "Вбудована пам’ять";
            if (!named || operation != "=") return type == "Ноутбук" ? "Накопичувач" : "Місткість";
        }
        if (type == "SSD" && (!named || operation != "=")) return "Місткість";
        if (type == "Відеокарта" && !named) return "Відеопам’ять";
        return !named && next is not null && Alternative().IsMatch(text[(quantity.Index + quantity.Length)..next.Index])
            ? MemoryField(text, next, type, named, operation) : null;
    }

    internal static bool TryDecimal(string text, out decimal value) => decimal.TryParse(text.Replace('\u00A0', ' ')
        .Replace('\u202F', ' ').Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'),
        NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    private static bool NegatedBefore(string text, int index) => Regex.IsMatch(text[Math.Max(0, index - 24)..index], @"\b(?:без|не)\s*$");

    [GeneratedRegex(@"^\s*(?:або|чи|or|/)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Alternative();

    [GeneratedRegex(@"^\s*(?:(?:мені|нам)\s+)?(?:шукаю|потріб(?:ен|на|ні|но)|цікав(?:ить|лять)|хочу|знайди|покажи|надай|чи\s+є)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ProductLookup();

    [GeneratedRegex(@"(?<![\w.,])(?<amount>\d{1,5}(?:[.,]\d{1,2})?)\s*(?:тис(?:яч[іау]?)?\.?(?!\p{L})(?:\s*(?:грн|гривень|uah)\b)?|[кk]\s*(?:грн|uah)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex Thousands();

    [GeneratedRegex(@"\b(?<bound>(?:до|максимум|[ув]\s+межах)\s+)(?:(?<amount>\d{2,3})(?<thousands>[кk])|(?<amount>\d{1,3}(?: \d{3})+|\d{4,7}))(?=\s*(?:[.!?,;]|$|\b(?:для|але|і|й|та|із|з)\s|найкращ\w*\b))",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShortBudget();

    [GeneratedRegex(@"\b(?:порад\w*|порекоменду\w*|обери|вибери|рекомендуй|підбер\w*|запропонуй)\b|\b(?:що|який|які|яку)\b.{0,160}\b(?:обр\w*|вибрат\w*|підійд\w*|підход\w*|взяти)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Recommendation();

    [GeneratedRegex(@"\b" + RecommendationVerb + @"[\s,]+(?:(?:мені|нам|будь\s+ласка|рівно|тільки|лише|топ)[\s,\-]+)*" + Count
        + @"\b(?![.,/\-]\d|\s+\d{3}\b|\s+(?:чи|або)\s|\s*(?:грн|грив\w*|uah|гб|gb|тб|tb|гц|hz|мм|mm|см|cm|кг|kg|г|g|вт|w|ма|mah|м|год\w*|дюйм\w*)\b)(?!\s+(?:\p{L}+\s+)?(?:характеристик\w*|параметр\w*|причин\w*|переваг\w*)\b)(?=\s|[.!?]|$)",
        RegexOptions.CultureInvariant)]
    private static partial Regex CountAfterVerb();

    [GeneratedRegex(@"\bнай(?:потужн|продуктивн|кращ|швидш|сильн|дешевш)\w*\s+" + Count + @"\s+" + CountedProduct + @"\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex CountAfterRankingModifier();

    [GeneratedRegex(@"\b(?:які|яких|яку|який)[\s\-]+" + Count + @"\s+(?:[\p{L}][\p{L}\-]*\s+){0,3}" + CountedProduct + @"\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex CountBeforeProduct();

    [GeneratedRegex(@"[,.;!?]\s*(?:рівно\s+)?" + Count + @"\s+" + CountedProduct + @"\b", RegexOptions.CultureInvariant)]
    private static partial Regex CountInSeparatePhrase();

    [GeneratedRegex(@"^\s*топ[\s\-]+" + Count + @"\s+(?:\p{L}+\s+){0,3}" + CountedProduct + @"\b", RegexOptions.CultureInvariant)]
    private static partial Regex TopCount();

    [GeneratedRegex(@"(?<![\p{L}\d/.,])(?<number>\d{1,8}(?: \d{3})*(?:[.,]\d+)?)\s*-?\s*(?<unit>дюймовий|дюймова|дюймові|дюймів|дюйми|дюйм|″|""|гб|gb|тб|tb|мм|mm|см|cm|кг|kg|гц|hz|грн|uah|гривня|гривні|гривень|гривню|години|годин|год|ма·год|мач|mah|вт|w|мс|ms|мп|mp|г|g|h)(?![\p{L}\d])", RegexOptions.CultureInvariant)]
    private static partial Regex Quantity();

    [GeneratedRegex(@"(?:\b(?:не більш\w*(?: за)?|не менш\w*(?: за)?|(?:(?:легш|коротш|дешевш|нижч|важч|довш|дорожч|вищ)\w*)\s+за|до|від|мінімум|максимум|[ув]\s+межах|щонайменше|принаймні|хоча б|понад|більше|менше|бюджет\w*)\b\s*:?|[<>]=?|[≤≥])\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Bound();

    [GeneratedRegex(@"^(?:легш|коротш|дешевш|нижч)", RegexOptions.CultureInvariant)]
    private static partial Regex LowerComparison();

    [GeneratedRegex(@"^(?:важч|довш|дорожч|вищ)", RegexOptions.CultureInvariant)]
    private static partial Regex HigherComparison();

    [GeneratedRegex(@"відеопам[’']ят\w*|оператив(?:н|к)\w*|\b(?:ram|озп)\b|вбудован\w*|накопичувач\w*|\bssd\b|місткіс\w*", RegexOptions.CultureInvariant)]
    private static partial Regex MemoryLabels();

    [GeneratedRegex(@"[.;!?,]|\b(?:і|й|та|або|чи)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ClauseDivider();

    internal static string NormalizePanelTerms(string text) => PanelAlias().Replace(text,
        match => match.Value is "іпс" or "ипс" ? "ips" : "lcd");

    [GeneratedRegex(@"\b(?:іпс|ипс|лсд|лцд)\b", RegexOptions.CultureInvariant)]
    private static partial Regex PanelAlias();

    [GeneratedRegex(@"\b(?<negated>не\s+(?:ігров|геймерськ)\w*|без\s+ігор)\b|\b(?:ігров\w*|геймерськ\w*|gaming)\b|\bдля\s+(?:\p{L}+\s+){0,2}(?:(?:відео)?ігор|геймінгу)\b", RegexOptions.CultureInvariant)]
    private static partial Regex GamingLaptop();
}

internal sealed record AssistantRequirement(string Field, string Operator, string Value,
    decimal? NumericValue = null, decimal? AlternativeValue = null, IReadOnlyList<string>? Options = null,
    IReadOnlyList<decimal>? NumericOptions = null)
{
    public bool? Check(AssistantContextProduct product)
    {
        if (Field == "Ціна") return Compare(product.PriceUah);
        var actual = ReadAttribute(product, Field);
        if (actual is null) return null;
        if (NumericValue is not null)
            return NumericAttribute(Field, actual) is decimal number ? Compare(number) : null;
        var matched = Options is not null ? Options.Any(option => MatchToken(actual, option)) : MatchToken(actual, Value);
        return Operator == "!=" ? !matched : matched;
    }

    private bool MatchToken(string actual, string expected)
    {
        var value = AssistantNamedProducts.Normalize(expected);
        var normalized = AssistantNamedProducts.Normalize(actual);
        if (Field == "Матриця" && value == "oled") return normalized is "oled" or "qd oled" or "woled" or "amoled";
        if (Field == "Матриця" && value == "lcd")
            return normalized is "lcd" or "tft lcd" or "ips" or "ips рівня" or "ips black" or "va" or "tn";
        if (Field == "Графічний чип")
        {
            var chip = GpuModel(actual);
            var candidate = char.IsAsciiDigit(value.FirstOrDefault())
                ? Regex.Match(chip, AssistantRequirements.GpuNumber, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Value
                : chip;
            return candidate.Length > 0 && Compact(candidate) == Compact(expected);
        }
        if (Field == "Бездротова зарядка" && value == "так") return normalized == "так" || NumericAttribute("Швидка дротова зарядка", actual) > 0;
        if (Field == "Інтерфейс")
            return NormalizeInterface(actual).Contains(NormalizeInterface(expected), StringComparison.Ordinal);
        if (Field is "Роздільна здатність" or "Підключення" or "Wi-Fi")
            return Compact(actual).Contains(Compact(expected), StringComparison.Ordinal);
        return Field is "Кодеки" or "Процесор" or "Встановлення" or "Ступінь захисту" or "Підтримувані протоколи"
            ? $" {normalized} ".Contains($" {value} ", StringComparison.Ordinal) : normalized == value;
    }

    public static string? ReadAttribute(AssistantContextProduct product, string field) =>
        product.Attributes.TryGetValue(field, out var value) ? value
        : field switch
        {
            "Інтерфейс" => product.Attributes.GetValueOrDefault("Інтерфейс накопичувача"),
            "Графічний чип" => product.Attributes.GetValueOrDefault("Відеокарта"),
            _ => null
        };

    private static string GpuModel(string actual) => Regex.Match(actual, $@"\b{AssistantRequirements.GpuChip}\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Value;

    public static decimal? NumericAttribute(string field, string value)
    {
        var match = Regex.Match(value, @"^\s*(\d+(?:[ \u00a0\u202f]\d{3})*(?:[.,]\d+)?)", RegexOptions.CultureInvariant);
        if (!match.Success || !AssistantRequirements.TryDecimal(match.Groups[1].Value, out var number)) return null;
        var unit = value[match.Length..].Trim().ToLowerInvariant();
        return field switch
        {
            "Ядра процесора" when unit.Length == 0 => number,
            "Вага" when unit is "кг" or "kg" => number * 1000,
            "Вага" when unit is "г" or "g" => number,
            "Довжина" when unit is "см" or "cm" => number * 10,
            "Довжина" when unit is "мм" or "mm" => number,
            "Частота оновлення" when unit is "гц" or "hz" => number,
            "Швидка дротова зарядка" or "USB-C Power Delivery" when unit is "вт" or "w" => number,
            "Акумулятор" when unit is "ма·год" or "мач" or "mah" => number,
            "Час відгуку GtG" when unit is "мс" or "ms" => number,
            "Основна камера" or "Фронтальна камера" when unit is "мп" or "mp" => number,
            "Заявлена максимальна автономність" when unit is "год" or "години" or "годин" or "h" => number,
            "Діагональ" when unit is "′′" or "″" or "\"" or "дюймів" or "дюйми" => number,
            "Оперативна пам’ять" or "Відеопам’ять" or "Вбудована пам’ять" or "Накопичувач" or "Місткість" or "Карта пам’яті microSD"
                when unit is "гб" or "gb" => number,
            "Оперативна пам’ять" or "Відеопам’ять" or "Вбудована пам’ять" or "Накопичувач" or "Місткість" or "Карта пам’яті microSD"
                when unit is "тб" or "tb" => number * 1000,
            _ => null
        };
    }

    private bool Compare(decimal number) => Operator switch
    {
        "<=" => number <= NumericValue, "<" => number < NumericValue,
        ">=" => number >= NumericValue, ">" => number > NumericValue,
        _ => NumericOptions?.Contains(number) ?? (number == NumericValue || number == AlternativeValue)
    };

    public IEnumerable<decimal> ExactNumbers() => NumericOptions ?? (NumericValue is not decimal number ? []
        : AlternativeValue is decimal alternative ? [number, alternative] : [number]);

    private static string Compact(string value) => AssistantNamedProducts.Normalize(value.Replace('×', 'x').Replace('х', 'x'))
        .Replace(" ", "", StringComparison.Ordinal);

    private static string NormalizeInterface(string value) => Compact(Regex.Replace(value, @"\bpcie\s*(?:gen\s*)?([345])(?:\.0)?",
        "pcie $1", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase));
}
