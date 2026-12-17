using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShopRag.Api.Controllers;
using ShopRag.Application.Assistant;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.IntegrationTests;

public sealed partial class StoreApiIntegrationTests
{
    private const string ConversationPath = "/api/assistant/conversation";
    private const string AskPath = "/api/assistant/ask";

    [Fact]
    public async Task AssistantCatalog_FindsAnExistingProductTypeRegardlessOfLetterCase()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var type = new ProductType(_categoryId, "смартфон");
        db.Add(type);
        var product = await db.Products.SingleAsync(item => item.Id == _productId);
        product.AssignProductType(type.Id);
        await db.SaveChangesAsync();

        var catalog = scope.ServiceProvider.GetRequiredService<IAssistantCatalog>();

        Assert.Equal(_productId, Assert.Single(await catalog.GetProductsOfTypeAsync("Смартфон", default)).Id);
        Assert.Empty(await catalog.GetProductsOfTypeAsync("Ноутбук", default));
    }

    [Fact]
    public async Task AssistantHistory_IsScopedToGuestOrAccount_AndReplaysAnExchangeWithoutGeneratingAgain()
    {
        var model = new TestAssistant((_, _) => Task.FromResult(
            new AssistantReply($"Є такий товар ({_productId}).", [new AssistantProductLink(_productId, "Test product")])));
        await using var factory = AssistantApp(model, 2);
        using var buyer = factory.CreateClient();
        using var stranger = factory.CreateClient();

        using var emptyResponse = await buyer.GetAsync(ConversationPath);
        Assert.True(emptyResponse.Headers.CacheControl?.NoStore);
        Assert.Contains(emptyResponse.Headers.GetValues("Set-Cookie"), cookie =>
            cookie.StartsWith("ShopRag.AssistantGuest=", StringComparison.Ordinal)
            && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        var empty = await emptyResponse.Content.ReadFromJsonAsync<AssistantHistory>();
        Assert.True(empty!.IsGuest);
        Assert.Null(empty.ConversationId);

        var guestId = await OpenAssistantChatAsync(buyer);
        var ask = new AssistantAskRequest(guestId, Guid.NewGuid(), "Які є товари?");
        using var first = await buyer.PostAsJsonAsync(AskPath, ask);
        first.EnsureSuccessStatusCode();
        using var retry = await buyer.PostAsJsonAsync(AskPath, ask);
        retry.EnsureSuccessStatusCode();
        var firstAnswer = await first.Content.ReadFromJsonAsync<AssistantAskResponse>();
        var replay = await retry.Content.ReadFromJsonAsync<AssistantAskResponse>();
        Assert.Equal(firstAnswer!.Exchange.Reply.Id, replay!.Exchange.Reply.Id);
        Assert.Equal("Є такий товар.", firstAnswer.Answer);
        Assert.Equal(firstAnswer.Answer, replay.Answer);

        var restored = (await buyer.GetFromJsonAsync<AssistantHistory>(ConversationPath))!;
        Assert.Equal(guestId, restored.ConversationId);
        Assert.Collection(restored.Messages,
            question => Assert.Equal("Які є товари?", question.Content),
            reply =>
            {
                Assert.Equal("Є такий товар.", reply.Content);
                Assert.Equal(new AssistantProductLink(_productId, "Test product"), Assert.Single(reply.Products));
            });
        Assert.Equal(1, model.Calls);

        Assert.Null((await stranger.GetFromJsonAsync<AssistantHistory>(ConversationPath))!.ConversationId);
        using var forbiddenAsk = await stranger.PostAsJsonAsync(AskPath, ask);
        Assert.Equal(HttpStatusCode.NotFound, forbiddenAsk.StatusCode);
        using var forgedDelete = await stranger.DeleteAsync($"{ConversationPath}/{guestId}");
        Assert.Equal(HttpStatusCode.NoContent, forgedDelete.StatusCode);
        Assert.Equal(guestId, (await buyer.GetFromJsonAsync<AssistantHistory>(ConversationPath))!.ConversationId);
        Assert.Equal(1, model.Calls);

        const string email = "assistant-owner@example.test";
        const string password = "Assistant-test-password";
        using var register = await buyer.PostAsJsonAsync("/api/account/register", new { name = "Покупець", email, password });
        register.EnsureSuccessStatusCode();
        var accountHistory = (await buyer.GetFromJsonAsync<AssistantHistory>(ConversationPath))!;
        Assert.False(accountHistory.IsGuest);
        Assert.Empty(accountHistory.Messages);
        var accountId = await OpenAssistantChatAsync(buyer);
        Assert.NotEqual(guestId, accountId);

        using var askAsAccount = await buyer.PostAsJsonAsync(AskPath,
            new AssistantAskRequest(accountId, Guid.NewGuid(), "Питання з акаунта"));
        askAsAccount.EnsureSuccessStatusCode();
        using var signInOnAnotherBrowser = await stranger.PostAsJsonAsync("/api/account/login", new { email, password });
        signInOnAnotherBrowser.EnsureSuccessStatusCode();
        var otherBrowserHistory = (await stranger.GetFromJsonAsync<AssistantHistory>(ConversationPath))!;
        Assert.Equal(accountId, otherBrowserHistory.ConversationId);
        Assert.Equal("Питання з акаунта", otherBrowserHistory.Messages[0].Content);

        using var signOut = await buyer.PostAsync("/api/account/logout", null);
        signOut.EnsureSuccessStatusCode();
        Assert.Equal(guestId, (await buyer.GetFromJsonAsync<AssistantHistory>(ConversationPath))!.ConversationId);
        using var delete = await buyer.DeleteAsync($"{ConversationPath}/{guestId}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Empty((await buyer.GetFromJsonAsync<AssistantHistory>(ConversationPath))!.Messages);
        Assert.Equal(2, model.Calls);
        Assert.NotEqual(guestId, await OpenAssistantChatAsync(buyer));

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        Assert.False(await database.ConversationMessages.AnyAsync(message => message.ConversationId == guestId));
    }

    [Fact]
    public async Task AssistantHistory_DeletionDuringGeneration_PreventsAnAnswerFromRecreatingTheChat()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<AssistantReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = new TestAssistant((_, token) =>
        {
            started.TrySetResult();
            return finish.Task.WaitAsync(token);
        });
        await using var factory = AssistantApp(model, 2);
        using var buyer = factory.CreateClient();
        (await buyer.GetAsync(ConversationPath)).Dispose();
        var id = await OpenAssistantChatAsync(buyer);
        var ask = buyer.PostAsJsonAsync(AskPath, new AssistantAskRequest(id, Guid.NewGuid(), "Перше питання"));
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var concurrent = await buyer.PostAsJsonAsync(AskPath, new AssistantAskRequest(id, Guid.NewGuid(), "Друге питання"));
            Assert.Equal(HttpStatusCode.Conflict, concurrent.StatusCode);
            Assert.Equal(1, model.Calls);

            using var delete = await buyer.DeleteAsync($"{ConversationPath}/{id}");
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }
        finally
        {
            finish.TrySetResult(new AssistantReply("Відповідь приходить після видалення", []));
        }

        using var response = await ask.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null((await buyer.GetFromJsonAsync<AssistantHistory>(ConversationPath))!.ConversationId);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        Assert.False(await database.ConversationMessages.AnyAsync(message => message.ConversationId == id));
    }

    [Fact]
    public async Task AssistantHistory_RemainsAvailableWhenTheGenerationLimitIsReached()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<AssistantReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = new TestAssistant((_, token) =>
        {
            started.TrySetResult();
            return finish.Task.WaitAsync(token);
        });
        await using var factory = AssistantApp(model, 1);
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        (await first.GetAsync(ConversationPath)).Dispose();
        (await second.GetAsync(ConversationPath)).Dispose();
        var firstId = await OpenAssistantChatAsync(first);
        var secondId = await OpenAssistantChatAsync(second);
        var generation = first.PostAsJsonAsync(AskPath, new AssistantAskRequest(firstId, Guid.NewGuid(), "Перше питання"));
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var overloaded = await second.PostAsJsonAsync(AskPath,
                new AssistantAskRequest(secondId, Guid.NewGuid(), "Ще одне питання")).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(HttpStatusCode.TooManyRequests, overloaded.StatusCode);
            Assert.Equal(secondId, (await second.GetFromJsonAsync<AssistantHistory>(ConversationPath))!.ConversationId);
            Assert.Equal(1, model.Calls);
        }
        finally
        {
            finish.TrySetResult(new AssistantReply("Готово", []));
        }
        using var response = await generation.WaitAsync(TimeSpan.FromSeconds(10));
        response.EnsureSuccessStatusCode();
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> AssistantApp(TestAssistant model, int concurrency) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Assistant:MaxConcurrentRequests"] = concurrency.ToString(System.Globalization.CultureInfo.InvariantCulture)
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAssistantService>();
                services.AddSingleton<IAssistantService>(model);
            });
        });

    private static async Task<Guid> OpenAssistantChatAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync(ConversationPath, new { });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AssistantHistory>())!.ConversationId
            ?? throw new InvalidOperationException("A chat ID was expected.");
    }

    private sealed class TestAssistant(Func<string, CancellationToken, Task<AssistantReply>> reply) : IAssistantService
    {
        private int calls;
        public int Calls => Volatile.Read(ref calls);

        public Task<AssistantReply> AskAsync(Guid conversationId, string userMessage, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref calls);
            return reply(userMessage, cancellationToken);
        }
    }
}
