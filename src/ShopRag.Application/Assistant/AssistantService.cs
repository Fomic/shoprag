using System.Text;
using Microsoft.Extensions.AI;

namespace ShopRag.Application.Assistant;

/// <summary>Builds grounded prompts and invokes the configured chat client.</summary>
public sealed class AssistantService(
    IChatClient chatClient,
    AssistantContextBuilder contextBuilder,
    IConversationRepository conversationRepository,
    AssistantOptions options) : IAssistantService
{
    private const int CatalogHistoryMessageCount = 40;
    private static readonly TimeSpan VerifiedSelectionTimeout = TimeSpan.FromSeconds(25);

    /// <inheritdoc />
    public async Task<AssistantReply> AskAsync(Guid conversationId, string userMessage, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new ArgumentException("Conversation ID is required.", nameof(conversationId));
        ArgumentException.ThrowIfNullOrWhiteSpace(userMessage);

        var settings = options;
        var useCatalog = settings.SearchEngine.Equals(AssistantContextBuilder.CatalogSearchEngine, StringComparison.OrdinalIgnoreCase);
        // The resolver can read older selections without adding those messages to the model prompt.
        var historyCount = useCatalog ? Math.Max(settings.HistoryMessageCount, CatalogHistoryMessageCount) : settings.HistoryMessageCount;
        var history = settings.HistoryMessageCount <= 0 || settings.HistoryUtf8ByteLimit <= 0
            ? Array.Empty<ConversationTurn>()
            : await conversationRepository.GetRecentMessagesAsync(conversationId, historyCount, cancellationToken);
        var catalogQuestion = useCatalog ? AssistantFollowUp.NormalizeRequest(userMessage) : userMessage;
        if (useCatalog && AssistantFollowUp.IsAcknowledgement(catalogQuestion))
            return new("Будь ласка. Можу допомогти з наступним уточненням.", []);
        if (useCatalog && AssistantFollowUp.CheckRankingMembership(catalogQuestion, history) is { } membership)
            return membership;
        if (useCatalog && AssistantFollowUp.ReadAlternative(catalogQuestion, history) is { } alternative)
            return await contextBuilder.PrepareAlternativeAsync(alternative, cancellationToken);
        var refinement = useCatalog ? AssistantFollowUp.ReadRefinement(catalogQuestion, history) : null;
        var contextQuestion = useCatalog ? ResolveContextQuestion(catalogQuestion, history) : catalogQuestion;
        var context = refinement is null
            ? await contextBuilder.PrepareAsync(contextQuestion, settings.SearchEngine, settings.RetrievalTopK, cancellationToken,
                previousProductIds: useCatalog ? AssistantFollowUp.FindProductIds(catalogQuestion, history) : null)
            : await contextBuilder.PrepareRefinementAsync(refinement, settings.RetrievalTopK, cancellationToken);
        if (context.CatalogReply is { } catalogReply)
        {
            if (refinement?.Priority is not null && AssistantSearchEdit.IsRankingReview(catalogQuestion) && catalogReply.Products.Count > 0)
            {
                var previous = history.LastOrDefault(turn => turn.Role == "assistant" && turn.Products.Count > 0);
                var sameOrder = previous is not null
                    && previous.Products.Select(product => product.ProductId)
                        .SequenceEqual(catalogReply.Products.Select(product => product.ProductId));
                var status = sameOrder ? "Так, попередній порядок відповідає цьому рейтингу."
                    : "Перевірив порядок і оновив рейтинг за попередніми умовами.";
                return catalogReply with { Content = $"{status}\n\n{catalogReply.Content}" };
            }
            return catalogReply;
        }

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, context.SystemMessage)
        };
        messages.AddRange(FitRecentHistory(history.TakeLast(settings.HistoryMessageCount).ToArray(), settings.HistoryUtf8ByteLimit).Select(turn => new ChatMessage(
            turn.Role == "assistant" ? ChatRole.Assistant : ChatRole.User,
            turn.Content)));
        messages.Add(new ChatMessage(ChatRole.User, userMessage.Trim()));

        var chatOptions = new ChatOptions
        {
            MaxOutputTokens = settings.MaxOutputTokens,
            ResponseFormat = context.StructuredReply ? AssistantReplyText.StructuredFormat : null
        };
        // Leave time to save an already verified shortlist if optional model ranking stalls.
        var verifiedSelection = context.Recommendation is { VerifiedCatalog: true, EligibleProductNumbers.Count: > 0 } verified
            ? verified : null;
        using var selectionDeadline = verifiedSelection is null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        selectionDeadline?.CancelAfter(VerifiedSelectionTimeout);
        ChatResponse response;
        try
        {
            response = await chatClient.GetResponseAsync(messages, chatOptions, selectionDeadline?.Token ?? cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested
            && verifiedSelection is not null
            && error is HttpRequestException or IOException or OperationCanceledException)
        {
            // The eligible cards were checked before generation and can be saved with the dialogue.
            return AssistantReplyText.FormatRecommendations(context.Products, [], verifiedSelection);
        }

        return context.StructuredReply ? AssistantReplyText.ParseStructured(response.Text, context.Products, context.Recommendation)
            ?? new AssistantReply("Не вдалося сформувати відповідь за картками товарів. Спробуйте уточнити запит.", [])
            : AssistantReplyText.Parse(response.Text, context.Products);
    }

    private static string ResolveContextQuestion(string question, IReadOnlyList<ConversationTurn> history)
    {
        if (AssistantShortlistReference.IsRecall(question)
            && history.Count >= 2 && history[^2].Role == "user")
        {
            var requestedFilter = AssistantFollowUp.NormalizeRequest(history[^2].Content);
            if (AssistantCatalogAnswers.IsShortlistFilterRequest(requestedFilter)) return requestedFilter;
        }
        var alternativePosition = AssistantShortlistReference.IsBarePositionQuestion(question);
        var carriesMemoryField = AssistantCatalogAnswers.AsksForUnqualifiedMemory(question)
            && AssistantShortlistReference.Read(question).HasScope;
        if (!alternativePosition && !carriesMemoryField && !AssistantFollowUp.AsksForShorterAnswer(question)) return question;
        var previous = history.Reverse().Where(turn => turn.Role == "user")
            .Select(turn => AssistantFollowUp.NormalizeRequest(turn.Content))
            .FirstOrDefault(text => !AssistantFollowUp.AsksForShorterAnswer(text)
                && !AssistantFollowUp.IsAcknowledgement(text)
                && !(AssistantCatalogAnswers.AsksForUnqualifiedMemory(text) && AssistantShortlistReference.Read(text).HasScope)
                && !AssistantShortlistReference.IsBarePositionQuestion(text));
        if (carriesMemoryField)
            return previous is null ? question : AssistantCatalogAnswers.ReuseMemoryField(question, previous);
        if (alternativePosition)
            return previous is not null && AssistantCatalogAnswers.IsShortlistFactQuestion(previous)
                ? AssistantShortlistReference.StripReferences(previous) : question;
        return previous is not null && AssistantCatalogAnswers.IsShortlistFactQuestion(previous) ? previous : question;
    }

    private static IEnumerable<ConversationTurn> FitRecentHistory(IReadOnlyList<ConversationTurn> history, int remainingBytes)
    {
        // Preserve complete exchanges and a contiguous suffix of the transcript.
        var start = history.Count;
        while (start >= 2 && history[start - 2].Role == "user" && history[start - 1].Role == "assistant")
        {
            var size = Encoding.UTF8.GetByteCount(history[start - 2].Content) + Encoding.UTF8.GetByteCount(history[start - 1].Content);
            if (size > remainingBytes) break;
            remainingBytes -= size;
            start -= 2;
        }
        return history.Skip(start);
    }
}
