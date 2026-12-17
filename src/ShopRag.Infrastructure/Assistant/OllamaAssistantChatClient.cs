using System.Text.Json;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models;
using OllamaSharp.Models.Exceptions;

namespace ShopRag.Infrastructure.Assistant;

internal sealed class OllamaAssistantChatClient(IChatClient inner, int context, int batch, bool think) : DelegatingChatClient(inner)
{
    private const string IncompleteChatResponse = "IAsyncEnumerable<ChatResponseStream> did not yield an item with Done=true.";

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var configured = Configure(options);
        try
        {
            return await base.GetResponseAsync(messages, configured, cancellationToken);
        }
        catch (Exception error) when (error is OllamaException or JsonException
            || error is InvalidOperationException && error.Message.StartsWith(IncompleteChatResponse, StringComparison.Ordinal))
        {
            throw new HttpRequestException("Ollama did not return a valid chat response.", error);
        }
    }

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        base.GetStreamingResponseAsync(messages, Configure(options), cancellationToken);

    private ChatOptions Configure(ChatOptions? original)
    {
        var options = original?.Clone() ?? new ChatOptions();
        options.AddOllamaOption(OllamaOption.NumCtx, context);
        options.AddOllamaOption(OllamaOption.NumBatch, batch);
        options.Reasoning ??= new ReasoningOptions { Effort = think ? ReasoningEffort.Medium : ReasoningEffort.None };
        return options;
    }
}
