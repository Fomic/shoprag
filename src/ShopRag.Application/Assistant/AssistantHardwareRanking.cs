using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal enum HardwarePriority
{
    Balanced,
    Processor,
    SingleCore,
    Graphics,
    VideoEditing,
    VideoMemory
}

internal static partial class AssistantHardwareRanking
{
    private static readonly Lazy<ReferenceData> Benchmarks = new(LoadBenchmarks);
    private static readonly CultureInfo Ukrainian = CultureInfo.GetCultureInfo("uk-UA");

    public static bool IsSupported(string? type) => type is "Ноутбук" or "Відеокарта";

    public static bool IsPerformanceQuestion(string question) =>
        !OtherMetric().IsMatch(question) && (PerformanceCue().IsMatch(question) || BestForWorkload().IsMatch(question)
            || BestComponent().IsMatch(question) || BestHardware().IsMatch(question) && !BestByAnotherMetric().IsMatch(question));

    public static HardwarePriority? ReadPriority(string question, string? type) =>
        IsSupported(type) && IsPerformanceQuestion(question) ? WorkloadPriority(question, type) : null;

    internal static HardwarePriority WorkloadPriority(string question, string? type)
    {
        if (LocalAi().IsMatch(question)) return HardwarePriority.VideoMemory;
        if (type == "Відеокарта") return HardwarePriority.Graphics;
        if (SingleCore().IsMatch(question)) return HardwarePriority.SingleCore;
        if (ProcessorWork().IsMatch(question)) return HardwarePriority.Processor;
        if (VideoEditing().IsMatch(question)) return HardwarePriority.VideoEditing;
        return GraphicsWork().IsMatch(question) ? HardwarePriority.Graphics : HardwarePriority.Balanced;
    }

    public static int RequestedCount(string question, int? specified) =>
        specified ?? (SingularRequest().IsMatch(question) || !PluralRequest().IsMatch(question) ? 1 : 5);

    public static int? FollowUpCount(string question, int? previous) =>
        SingularRequest().IsMatch(question) || SingularRanking().IsMatch(question) ? 1
        : previous is null or 1 && PluralRequest().IsMatch(question) ? 5 : previous;

    public static bool AsksToCompare(string question) => CompareVerb().IsMatch(question);

    public static IReadOnlyDictionary<Guid, decimal> RelativePerformance(AssistantContextProduct anchor,
        IReadOnlyList<AssistantContextProduct> candidates, string shoppingGoal)
    {
        if (!IsSupported(anchor.ProductType)) return new Dictionary<Guid, decimal>();
        var priority = WorkloadPriority(shoppingGoal, anchor.ProductType);
        var scored = Score([ReadEvidence(anchor), .. candidates.Select(ReadEvidence)], priority);
        if (scored.FirstOrDefault() is not { Score: > 0 } baseline || baseline.Evidence.Product.ProductId != anchor.ProductId)
            return new Dictionary<Guid, decimal>();

        return scored.Skip(1).ToDictionary(row => row.Evidence.Product.ProductId,
            row => row.Score!.Value / baseline.Score!.Value);
    }

    public static AssistantReply CreateReply(IReadOnlyList<AssistantContextProduct> candidates, HardwarePriority priority,
        int count, bool scoped = false, bool comparison = false, bool explain = false)
    {
        var evidence = candidates.Select(ReadEvidence).ToArray();
        var scored = Score(evidence, priority);
        var used = priority;
        if (scored.Length == 0 && priority is HardwarePriority.Balanced or HardwarePriority.VideoEditing)
        {
            used = priority == HardwarePriority.Balanced ? HardwarePriority.Processor : HardwarePriority.Graphics;
            scored = Score(evidence, used);
            if (scored.Length == 0)
            {
                used = used == HardwarePriority.Graphics ? HardwarePriority.Processor : HardwarePriority.Graphics;
                scored = Score(evidence, used);
            }
        }

        if (scored.Length == 0)
            return new("Для цих товарів бракує зіставних даних за потрібним критерієм. Можу порівняти підтверджені характеристики карток.", []);

        var limit = Math.Min(count, AssistantContextBuilder.MaxCards);
        var chosen = Sort(scored, used).Take(limit).ToArray();
        var additional = Array.Empty<Ranked>();
        if (used == HardwarePriority.Balanced && chosen.Length < limit && !comparison)
        {
            var remaining = evidence.Where(row => row.Graphics is null).ToArray();
            additional = Sort(Score(remaining, HardwarePriority.Processor), HardwarePriority.Processor)
                .Take(limit - chosen.Length).ToArray();
        }
        var criteria = used switch
        {
            HardwarePriority.Processor => "багатоядерна продуктивність процесора за Geekbench 6",
            HardwarePriority.SingleCore => "одноядерна продуктивність процесора за Geekbench 6",
            HardwarePriority.Graphics when candidates[0].ProductType == "Відеокарта" =>
                "довідкова швидкодія чипа в іграх при 1440p без трасування променів",
            HardwarePriority.Graphics => "продуктивність графіки за 3DMark Time Spy, далі відеопам’ять і процесор",
            HardwarePriority.VideoEditing => "довідкова продуктивність графіки та процесора для монтажу",
            HardwarePriority.VideoMemory => "підтверджений обсяг відеопам’яті, далі продуктивність графіки",
            _ => "довідкова продуктивність графіки та процесора"
        };
        var scope = scoped ? "У попередній добірці" : "Серед товарів у наявності";
        var total = chosen.Length + additional.Length;
        var heading = total == 1
            ? $"{scope} рекомендую {chosen[0].Evidence.Product.Name}. Критерій — {criteria}."
            : $"{scope} перше місце за цим критерієм посідає {chosen[0].Evidence.Product.Name}. Критерій — {criteria}.";
        if (used != priority)
            heading += " Для спільної оцінки процесора й графіки бракує зіставних результатів.";
        if (scored.Length < candidates.Count)
            heading += " Для частини карток відповідних даних немає.";
        if (!comparison && total < count)
            heading += $" Удалося підтвердити {total} із {count} запитаних варіантів.";
        if (explain && total == 1 && used is HardwarePriority.Balanced or HardwarePriority.Graphics or HardwarePriority.VideoEditing
            && new AssistantRequirement("Тип графіки", "=", "Дискретна").Check(chosen[0].Evidence.Product) == true)
        {
            var integrated = new AssistantRequirement("Тип графіки", "=", "Інтегрована");
            var otherGraphics = candidates.Where(product => integrated.Check(product) == true)
                .Select(product => AssistantRequirement.ReadAttribute(product, "Графічний чип"))
                .OfType<string>().Distinct().ToArray();
            if (otherGraphics.Length > 0)
                heading += $" Для ігор і задач із навантаженням на графіку перевагу дає дискретна відеокарта порівняно з інтегрованою графікою {string.Join(", ", otherGraphics)} у цій добірці.";
        }

        var products = chosen.Concat(additional).Select(row => row.Evidence.Product).ToArray();
        var items = products.Select(DescribeProduct).ToArray();
        var list = string.Join('\n', items.Take(chosen.Length));
        if (additional.Length > 0)
            list += "\n\nДодаткові варіанти за багатоядерною продуктивністю процесора. Для зіставлення їхньої графіки бракує даних.\n\n"
                + string.Join('\n', items.Skip(chosen.Length));
        var note = candidates[0].ProductType == "Ноутбук"
            ? "\n\nРезультати конкретної конфігурації залежать від лімітів живлення, охолодження й програми."
            : "\n\nШвидкодія в окремій грі залежить від налаштувань і решти системи.";
        if (used == HardwarePriority.VideoMemory)
            note = "\n\nДоступний обсяг пам’яті, сумісність і швидкість конкретної моделі ШІ залежать від її розміру, квантування та рушія.";
        return new(AssistantReplyText.LimitLength($"{heading}\n\n{list}{note}"),
            products.Select(product => new AssistantProductLink(product.ProductId, product.Name)).ToArray());
    }

    private static IOrderedEnumerable<Ranked> Sort(Ranked[] scored, HardwarePriority priority) => scored
        .OrderByDescending(row => row.Score)
        .ThenByDescending(row => priority == HardwarePriority.Graphics ? row.Evidence.VideoMemory : row.Evidence.Memory)
        .ThenByDescending(row => row.Evidence.Cpu?.MultiCore)
        .ThenBy(row => row.Evidence.Product.PriceUah)
        .ThenBy(row => row.Evidence.Product.Sku, StringComparer.Ordinal);

    private static string DescribeProduct(AssistantContextProduct product, int index)
    {
        var gpu = AssistantRequirement.ReadAttribute(product, "Графічний чип");
        var ram = AssistantRequirement.ReadAttribute(product, "Оперативна пам’ять");
        var cpu = AssistantRequirement.ReadAttribute(product, "Процесор");
        var vram = AssistantRequirement.ReadAttribute(product, "Відеопам’ять");
        var facts = new[] { cpu, gpu, ram is null ? null : $"{ram} ОЗП", vram is null ? null : $"{vram} відеопам’яті",
            $"{product.PriceUah.ToString("0.##", Ukrainian)} грн" };
        return $"{index + 1}. {product.Name} — {string.Join(" · ", facts.OfType<string>())}.";
    }

    private static Ranked[] Score(Evidence[] items, HardwarePriority priority) => items.Select(evidence => new Ranked(evidence,
        priority switch
        {
            HardwarePriority.Processor => evidence.Cpu?.MultiCore,
            HardwarePriority.SingleCore => evidence.Cpu?.SingleCore,
            HardwarePriority.Graphics => evidence.Graphics,
            HardwarePriority.VideoMemory => evidence.VideoMemory is decimal memory ? memory * 100_000 + (evidence.Graphics ?? 0) : null,
            HardwarePriority.VideoEditing => evidence.Graphics * 0.5m + evidence.Cpu?.MultiCore * 0.5m,
            _ => evidence.Graphics * 0.65m + evidence.Cpu?.MultiCore * 0.35m
        })).Where(row => row.Score is not null).ToArray();

    private static Evidence ReadEvidence(AssistantContextProduct product)
    {
        var data = Benchmarks.Value;
        var cpu = CpuModel(product);
        var gpu = GpuModel(AssistantRequirement.ReadAttribute(product, "Графічний чип") ?? "");
        if (gpu == "arcgraphics")
            gpu = cpu switch
            {
                "intelcoreultra5226v" => "arcgraphics130v",
                "intelcoreultra7256v" or "intelcoreultra7258v" or "intelcoreultra7266v" => "arcgraphics140v",
                _ => gpu
            };
        var vram = ReadSize(product, "Відеопам’ять");
        var graphics = product.ProductType == "Відеокарта" ? data.DesktopGpu : data.LaptopGpu;
        var gpuScore = vram is decimal size ? graphics.GetValueOrDefault($"{gpu}{size.ToString("0", CultureInfo.InvariantCulture)}") : null;
        gpuScore ??= graphics.GetValueOrDefault(gpu);
        if (gpuScore is null && gpu == "rtx3050" && vram is null)
            gpuScore = graphics.GetValueOrDefault("rtx30504");
        return new(product, data.Cpu.GetValueOrDefault(cpu), gpuScore, ReadSize(product, "Оперативна пам’ять"), vram);
    }

    private static decimal? ReadSize(AssistantContextProduct product, string field) =>
        AssistantRequirement.ReadAttribute(product, field) is string value ? AssistantRequirement.NumericAttribute(field, value) : null;

    private static string CpuModel(AssistantContextProduct product)
    {
        var cpu = Key(AssistantRequirement.ReadAttribute(product, "Процесор") ?? "");
        var cores = product.Attributes.GetValueOrDefault("Ядра процесора");
        return cpu switch
        {
            "applem3m3" => "applem3",
            "applem4m4" => $"applem4{cores}core",
            "applem4m4pro" => $"applem4pro{cores}core",
            "applem4m4max" => $"applem4max{cores}core",
            "applem5m5" => $"applem5{cores}core",
            "intel210h210h" => "intelcore5210h",
            "snapdragonsnapdragonxplusx1p64100" => "qualcommsnapdragonxplusx1p64100",
            "snapdragonsnapdragonxplusx1p42" => "qualcommsnapdragonxplusx1p42100",
            "snapdragonsnapdragonxx126100" => "qualcommsnapdragonxx126100",
            _ => cpu
        };
    }

    private static string GpuModel(string text) =>
        Key(GpuPrefix().Replace(GpuSuffix().Replace(text.Trim(), ""), ""));

    private static string Key(string text) => AssistantNamedProducts.Normalize(text).Replace(" ", "", StringComparison.Ordinal);

    private static ReferenceData LoadBenchmarks()
    {
        using var stream = typeof(AssistantHardwareRanking).Assembly
            .GetManifestResourceStream("ShopRag.Application.Assistant.HardwareBenchmarks.json")
            ?? throw new InvalidOperationException("Hardware benchmarks are missing.");
        var raw = JsonSerializer.Deserialize<BenchmarkFile>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Hardware benchmarks could not be loaded.");
        return new(raw.Cpu.ToDictionary(row => Key(row.Key), row => new CpuBenchmark(row.Value[0], row.Value[1])),
            raw.LaptopGpu.ToDictionary(row => Key(row.Key), row => (decimal?)row.Value),
            raw.DesktopGpu.ToDictionary(row => Key(row.Key), row => (decimal?)row.Value));
    }

    private sealed record BenchmarkFile(Dictionary<string, int[]> Cpu, Dictionary<string, decimal> LaptopGpu, Dictionary<string, decimal> DesktopGpu);
    private sealed record ReferenceData(Dictionary<string, CpuBenchmark> Cpu, Dictionary<string, decimal?> LaptopGpu, Dictionary<string, decimal?> DesktopGpu);
    private sealed record CpuBenchmark(int SingleCore, int MultiCore);
    private sealed record Evidence(AssistantContextProduct Product, CpuBenchmark? Cpu, decimal? Graphics, decimal? Memory, decimal? VideoMemory);
    private sealed record Ranked(Evidence Evidence, decimal? Score);

    [GeneratedRegex(@"\b(?:най(?:потуж|продуктив|швидш|сильн)\w*|потужн(?:ий|а|е|і|ого|их|іш\w*)|продуктивн(?:ий|а|і|их|іш\w*)|швидш\w*|сильніш\w*)\b|\b(?:за|по)\s+продуктивн\w*\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PerformanceCue();

    [GeneratedRegex(@"\b(?:най)?швидш\w*\s+(?:швидк\w*\s+|дротов\w*\s+|оперативн\w*\s+)?(?:заряд\w*|накопичувач\w*|ssd|диск\w*|пам['’ʼ]ят\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherMetric();

    [GeneratedRegex(@"\b(?:най)?кращ\w*\b[^.!?]{0,90}\b(?:ігор|геймінг\w*|3d|(?:відео)?монтаж\w*|відеоредагуван\w*|davinci|premiere|рендер\w*|компіляц\w*|віртуальн\w*\s+машин\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BestForWorkload();

    [GeneratedRegex(@"\b(?:най)?кращ\w*\s+(?:процесор\w*|відеокарт\w*|cpu|gpu)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BestComponent();

    [GeneratedRegex(@"\b(?:найкращ\w*\s+(?:(?:ігров\w*|універсальн\w*)\s+)?(?:ноутбук\w*|лептоп\w*)"
        + @"|(?:ноутбук\w*|лептоп\w*)(?:\s+(?:до|максимум)\s+\d+(?:\s+\d{3})*(?:\s*(?:к|k|грн|гривень|тисяч\w*))?)?\s*,?\s+(?:як\w*\s+)?(?:буде\s+)?найкращ\w*"
        + @"|топ(?:[\s-]+\d+)?\s+(?:ноутбук\w*|лептоп\w*|відеокарт\w*))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BestHardware();

    [GeneratedRegex(@"\b(?:за|по)\s+(?:ціною|відгук\w*|автономніст\w*|вагою|екран\w*)\b|\bціна\s*[/–-]\s*якість\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BestByAnotherMetric();

    [GeneratedRegex(@"\b(?:одн(?:о|им)[ -]?ядер\w*|одного\s+ядра|однопоток\w*|single[ -]core)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SingleCore();

    [GeneratedRegex(@"\b(?:компіляц\w*|компілю\w*|віртуальн\w*\s+машин\w*|багатоядер\w*|багатопоток\w*|cpu[ -]рендер\w*)\b|\b(?:за|по)\s+(?:процесор\w*|cpu)\b|\b(?:най)?(?:потужніш|продуктивніш|сильніш|швидш|кращ)\w*\s+(?:процесор\w*|cpu)\b|\b(?:процесор\w*|cpu)\s+(?:потужніш|сильніш|швидш|кращ)\w*\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProcessorWork();

    [GeneratedRegex(@"\b(?:монтаж\w*|відеомонтаж\w*|davinci|premiere|відеоредагуван\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VideoEditing();

    [GeneratedRegex(@"\b(?:ігор|ігров\w*|геймінг\w*|gaming|3d|gpu[ -]рендер\w*|blender|графік\w*|gpu)\b|\b(?:за|по)\s+відеокарт\w*\b|\b(?:най)?(?:потужніш|сильніш|швидш|кращ)\w*\s+відеокарт\w*\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GraphicsWork();

    [GeneratedRegex(@"\b(?:llm|ollama|локальн\w*\s+(?:модел\w*\s+)?(?:ші|ai)|локальн\w*\s+(?:мовн\w*|нейромереж\w*))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LocalAi();

    [GeneratedRegex(@"\b(?:ноутбуки|ноутбуків|лептопи|лептопів|відеокарти|відеокарт|варіанти|варіантів|найпотужніші|найпродуктивніші|найкращі)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PluralRequest();

    [GeneratedRegex(@"^\s*(?:(?:а|то)\s+)?(?:який|яка|яке|котрий|котра|що)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SingularRequest();

    [GeneratedRegex(@"\bнай(?:кращ|потужніш|продуктивніш)(?:ий|а)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SingularRanking();

    [GeneratedRegex(@"\b(?:порівня\w*|зістав\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompareVerb();

    [GeneratedRegex(@"\bчому\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    internal static partial Regex AsksWhy();

    [GeneratedRegex(@"^(?:(?:nvidia|amd|intel|geforce|radeon)\s+)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GpuPrefix();

    [GeneratedRegex(@"\s+(?:laptop(?:\s+gpu)?|mobile)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GpuSuffix();
}
