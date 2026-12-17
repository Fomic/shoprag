namespace ShopRag.Infrastructure.Assistant;

public sealed class AssistantProviderSwitch(bool enabled, string defaultProvider, bool canUseGemini)
{
    public const string Ollama = "Ollama";
    public const string Gemini = "Gemini";

    private string _provider = defaultProvider;

    public bool Enabled { get; } = enabled;
    public bool CanUseGemini { get; } = canUseGemini;
    public string Provider => Volatile.Read(ref _provider);

    public bool TrySelect(string provider)
    {
        if (!Enabled || provider is not (Ollama or Gemini) || provider == Gemini && !CanUseGemini)
            return false;
        Volatile.Write(ref _provider, provider);
        return true;
    }

    internal static int DefaultMaxOutputTokens(string provider) => provider == Gemini ? 4096 : 1600;
}
