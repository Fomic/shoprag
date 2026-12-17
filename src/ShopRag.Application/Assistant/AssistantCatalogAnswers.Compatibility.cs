using System.Text.RegularExpressions;

namespace ShopRag.Application.Assistant;

internal static partial class AssistantCatalogAnswers
{
    public static bool IsStorageCompatibilityQuestion(string question) =>
        SlotMention().IsMatch(question) && FitQuestion().IsMatch(question);

    public static AssistantReply? TryAnswerStorageCompatibility(string question, IReadOnlyList<AssistantContextProduct> products)
    {
        if (!IsStorageCompatibilityQuestion(question) || !products.All(product => product.ProductType == "SSD")) return null;
        if (products.Count != 1)
            return new("Уточніть, сумісність якого SSD зі слотом потрібно перевірити.", []);

        var product = products[0];
        var driveInterface = Value(product, "Інтерфейс");
        var driveSize = Value(product, "Форм-фактор");
        var driveProtocols = StorageProtocols(driveInterface ?? "");
        var slotProtocols = StorageProtocols(UnsupportedProtocol().Replace(question, ""));
        var declaredSize = M2Size().Match(question).Value;
        var actualSize = M2Size().Match(driveSize ?? "").Value;

        string result;
        if (driveProtocols.Length == 0 || slotProtocols.Length == 0 || UncertainProtocol().IsMatch(question))
            result = "Бракує даних, щоб підтвердити сумісність. Уточніть, який протокол підтримує слот M.2, SATA чи PCIe/NVMe.";
        else if (!driveProtocols.Intersect(slotProtocols).Any())
            result = $"Цей SSD несумісний із зазначеним слотом за інтерфейсом. У картці SSD вказано {driveInterface}, слот підтримує {string.Join(" та ", slotProtocols)}.";
        else if (declaredSize.Length > 0 && actualSize.Length > 0 && declaredSize != actualSize)
            result = $"Інтерфейс сумісний, але довжина відрізняється. У картці вказано M.2 {actualSize}, у запиті — M.2 {declaredSize}.";
        else
            result = $"За інтерфейсом SSD сумісний із заявленим слотом. У картці вказано {driveInterface}. Для остаточної перевірки звірте розмір і ключ SSD з документацією плати чи ноутбука.";

        return Reply(products, $"{product.Name}. {result}");
    }

    private static string[] StorageProtocols(string text) =>
        StorageProtocol().Matches(text).Select(match => match.Value.Equals("SATA", StringComparison.OrdinalIgnoreCase) ? "SATA" : "PCIe/NVMe")
            .Distinct(StringComparer.Ordinal).ToArray();

    private const RegexOptions CompatibilityOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\b(?:слот\w*|роз['’ʼ]єм\w*|m\s*\.\s*2)\b", CompatibilityOptions)]
    private static partial Regex SlotMention();

    [GeneratedRegex(@"\b(?:суміс\w*|підійд\w*|підход\w*|запрацю\w*|чи\s+(?:він\s+)?(?:стане|влізе))\b", CompatibilityOptions)]
    private static partial Regex FitQuestion();

    [GeneratedRegex(@"\b(?:sata|pcie|nvme)\b", CompatibilityOptions)]
    private static partial Regex StorageProtocol();

    [GeneratedRegex(@"\b(?:не\s+підтриму\w*|без\s+підтримк\w*)\s+(?:m\s*\.\s*2\s+)?(?:sata|pcie(?:\s*/\s*nvme)?|nvme(?:\s*/\s*pcie)?)\b", CompatibilityOptions)]
    private static partial Regex UnsupportedProtocol();

    [GeneratedRegex(@"\b(?:sata|pcie|nvme)\s+(?:або|чи)\s+(?:m\s*\.\s*2\s+)?(?:sata|pcie|nvme)\b", CompatibilityOptions)]
    private static partial Regex UncertainProtocol();

    [GeneratedRegex(@"\b(?:2230|2242|2260|2280|22110)\b", CompatibilityOptions)]
    private static partial Regex M2Size();
}
