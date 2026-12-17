using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace ShopRag.Infrastructure.Assistant;

internal sealed class SwitchableAssistantChatClient(AssistantProviderSwitch selection, IServiceProvider services, int? maxOutputTokens) : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var provider = selection.Provider;
        return GetClient(provider).GetResponseAsync(messages, ForProvider(options, provider), cancellationToken);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var provider = selection.Provider;
        return GetClient(provider).GetStreamingResponseAsync(messages, ForProvider(options, provider), cancellationToken);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) && serviceKey is null
        ? this
        : GetClient(selection.Provider).GetService(serviceType, serviceKey);

    // The keyed clients are owned by the service container.
    public void Dispose() { }

    private IChatClient GetClient(string provider) => services.GetRequiredKeyedService<IChatClient>(provider);

    private ChatOptions ForProvider(ChatOptions? options, string provider)
    {
        var configured = options?.Clone() ?? new ChatOptions();
        configured.MaxOutputTokens = maxOutputTokens ?? AssistantProviderSwitch.DefaultMaxOutputTokens(provider);
        return configured;
    }
}
