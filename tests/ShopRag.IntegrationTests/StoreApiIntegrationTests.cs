using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.AI;
using Pgvector.EntityFrameworkCore;
using ShopRag.Application.Store;
using ShopRag.Application.Accounts;
using ShopRag.Application.Search;
using ShopRag.Application.Assistant;
using ShopRag.Api.Controllers;
using ShopRag.Api.Delivery;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Assistant;
using ShopRag.Infrastructure.Persistence;
using ShopRag.Infrastructure.Search;
using ShopRag.IntegrationTests.Fakes;
using Testcontainers.PostgreSql;

namespace ShopRag.IntegrationTests;

public sealed partial class StoreApiIntegrationTests : IAsyncLifetime
{
    [Fact]
    public async Task AdminAssistantSwitch_ChangesChatClientAndOutputLimitForNewRequests()
    {
        var ollama = new ComparisonChatClient();
        var gemini = new ComparisonChatClient();
        await using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Llm:Provider"] = "Ollama",
                ["Llm:Gemini:ApiKey"] = "configured-for-test",
                ["Assistant:MaxOutputTokens"] = null
            }));
            builder.ConfigureServices(services =>
            {
                services.AddKeyedSingleton<IChatClient>(AssistantProviderSwitch.Ollama, ollama);
                services.AddKeyedSingleton<IChatClient>(AssistantProviderSwitch.Gemini, gemini);
            });
        });
        using var client = factory.CreateClient();
        const string url = "/api/admin/assistant/provider";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(url, new AssistantProviderRequest("Gemini"))).StatusCode);
        client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        Assert.Equal(new AssistantProviderResponse("Ollama", true), await client.GetFromJsonAsync<AssistantProviderResponse>(url));

        var chat = factory.Services.GetRequiredService<IChatClient>();
        ChatMessage[] messages = [new(ChatRole.System, "Compare the selected products.")];
        var options = new ChatOptions { MaxOutputTokens = 1600, ResponseFormat = AssistantReplyText.StructuredFormat };
        await chat.GetResponseAsync(messages, options);
        Assert.Equal(1600, ollama.LastMaxOutputTokens);

        var changed = await client.PutAsJsonAsync(url, new AssistantProviderRequest("Gemini"));
        changed.EnsureSuccessStatusCode();
        Assert.Equal(new AssistantProviderResponse("Gemini", true), await changed.Content.ReadFromJsonAsync<AssistantProviderResponse>());
        await chat.GetResponseAsync(messages, options);
        Assert.Equal(4096, gemini.LastMaxOutputTokens);
        Assert.Equal(1600, options.MaxOutputTokens);

        (await client.PutAsJsonAsync(url, new AssistantProviderRequest("Ollama"))).EnsureSuccessStatusCode();
        await chat.GetResponseAsync(messages, options);
        Assert.Equal(2, ollama.Calls);
        Assert.Equal(1, gemini.Calls);
    }

    [Fact]
    public async Task ProductImageUpload_CanBeSavedOnAnExistingProductWithAttributes()
    {
        var type = new ProductType(_categoryId, "Mugs");
        type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, "Capacity", true, true));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            var product = await db.Products.SingleAsync(item => item.Id == _productId);
            product.AssignProductType(type.Id);
            db.ProductAttributes.AddRange(product.ReplaceAttributes([("Capacity", "300 ml")]));
            product.SetEmbedding(Enumerable.Repeat(0.01f, 1024).ToArray());
            db.Add(type);
            await db.SaveChangesAsync();
        }

        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRhoAAAAASUVORK5CYII=");
        using var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(png);
        part.Headers.ContentType = new("image/png");
        form.Add(part, "file", "test-product.png");
        var upload = await _client.PostAsync("/api/admin/product-images", form);
        Assert.True(upload.IsSuccessStatusCode, await upload.Content.ReadAsStringAsync());
        var image = (await upload.Content.ReadFromJsonAsync<ProductImageUploadResponse>())!;
        var path = Path.Combine(_factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath, image.ImageUrl.TrimStart('/'));
        try
        {
            var product = (await _client.GetFromJsonAsync<ProductDto>($"/api/products/{_productId}"))!;
            var input = new ProductInput(product.Name, product.Description, product.Price, product.CategoryId, product.Sku,
                product.StockQuantity, type.Id, ImageUrl: image.ImageUrl, Attributes: [new("Capacity", "300 ml")]);
            var save = await _client.PutAsJsonAsync($"/api/admin/products/{_productId}", input);
            Assert.True(save.IsSuccessStatusCode, await save.Content.ReadAsStringAsync());
            Assert.Equal(image.ImageUrl, (await _client.GetFromJsonAsync<ProductDto>($"/api/products/{_productId}"))!.ImageUrl);
            Assert.Equal(png, await _client.GetByteArrayAsync(image.ImageUrl));
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
                Assert.NotNull((await db.Products.SingleAsync(item => item.Id == _productId)).Embedding);
            }

            var attributeUpdate = await _client.PutAsJsonAsync($"/api/admin/products/{_productId}",
                input with { Attributes = [new("Capacity", "350 ml")] });
            Assert.True(attributeUpdate.IsSuccessStatusCode, await attributeUpdate.Content.ReadAsStringAsync());
            var attributes = await _client.GetFromJsonAsync<ProductAttributeResponse[]>($"/api/products/{_productId}/attributes");
            Assert.Equal("350 ml", Assert.Single(attributes!).Value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ScheduledDiscount_UsesCurrentPricesInCatalogWishlistCartAndCheckout()
    {
        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        _client.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        var url = $"/api/admin/products/{_productId}/discount";
        var now = DateTimeOffset.UtcNow;
        var future = await _client.PutAsJsonAsync(url, new { percent = 20, startsAt = now.AddHours(1), endsAt = now.AddHours(2) });
        future.EnsureSuccessStatusCode();
        var dto = (await future.Content.ReadFromJsonAsync<ProductDto>())!;
        Assert.Equal(14.25m, dto.Price);
        Assert.Null(dto.OriginalPrice);
        Assert.Equal(20m, dto.DiscountPercent);
        (await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 1))).EnsureSuccessStatusCode();
        Assert.Equal(14.25m, (await _client.GetFromJsonAsync<CartDto>("/api/cart"))!.Total);
        Assert.Contains((await _client.GetFromJsonAsync<ProductPage>("/api/products?minPrice=14&maxPrice=15"))!.Items, item => item.Id == _productId);
        Assert.Empty((await _client.GetFromJsonAsync<ProductPage>("/api/products?maxPrice=12"))!.Items);
        var invalid = await _client.PutAsJsonAsync(url, new { percent = 20, startsAt = now.AddHours(2), endsAt = now.AddHours(1) });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        (await _client.PutAsJsonAsync(url, new { percent = 20, startsAt = now.AddHours(-1), endsAt = now.AddHours(1) })).EnsureSuccessStatusCode();
        Assert.Equal(11.40m, (await _client.GetFromJsonAsync<CartDto>("/api/cart"))!.Total);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            var product = await db.Products.SingleAsync(item => item.Id == _productId);
            db.Entry(product).Property(item => item.DiscountEndsAt).CurrentValue = now.AddSeconds(-1);
            await db.SaveChangesAsync();
        }
        var expired = (await _client.GetFromJsonAsync<ProductDto>($"/api/products/{_productId}"))!;
        Assert.Equal(14.25m, expired.Price);
        Assert.Null(expired.OriginalPrice);
        Assert.Equal(14.25m, (await _client.GetFromJsonAsync<CartDto>("/api/cart"))!.Total);
        Assert.Contains((await _client.GetFromJsonAsync<ProductPage>("/api/products?minPrice=14&sort=price-asc"))!.Items, item => item.Id == _productId);
        (await _client.PostAsync($"/api/wishlist/items/{_productId}", null)).EnsureSuccessStatusCode();
        var wished = (await _client.GetFromJsonAsync<WishlistProductResponse[]>("/api/wishlist"))!;
        Assert.Equal(14.25m, Assert.Single(wished).Price);
        var checkout = await _client.PostAsJsonAsync("/api/orders", new CheckoutDetails("Buyer", "buyer@example.test", "+380501234567", "Test address"));
        checkout.EnsureSuccessStatusCode();
        Assert.Equal(14.25m, (await checkout.Content.ReadFromJsonAsync<OrderDto>())!.Total);
    }

    [Fact]
    public async Task Comparison_ValidatesProductTypesAndGroundsAssistantInSelectedAttributes()
    {
        var chat = new ComparisonChatClient();
        await using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IChatClient>();
            services.AddSingleton<IChatClient>(chat);
        }));
        Guid secondId, otherId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            var type = new ProductType(_categoryId, "Cups");
            var otherType = new ProductType(_categoryId, "Lamps");
            db.ProductTypes.AddRange(type, otherType);
            var first = await db.Products.SingleAsync(product => product.Id == _productId);
            first.AssignProductType(type.Id);
            first.ReplaceAttributes([("Capacity", "300 ml")]);
            db.ProductAttributes.AddRange(first.Attributes);
            var second = new Product("Comparison cup", "Second cup", 99m, _categoryId, "COMPARE-2", 3, productTypeId: type.Id);
            second.ReplaceAttributes([("Capacity", "450 ml")]);
            var other = new Product("Unrelated lamp", "Not selected", 50m, _categoryId, "COMPARE-3", 3, productTypeId: otherType.Id);
            db.Products.AddRange(second, other);
            await db.SaveChangesAsync();
            secondId = second.Id;
            otherId = other.Id;
        }
        using var client = factory.CreateClient();
        var comparison = await client.GetAsync($"/api/comparison?ids={secondId}&ids={_productId}");
        comparison.EnsureSuccessStatusCode();
        var data = (await comparison.Content.ReadFromJsonAsync<ComparisonResponse>())!;
        Assert.Equal(new[] { secondId, _productId }, data.Items.Select(item => item.Product.Id));
        Assert.Contains(data.Items[0].Attributes, attribute => attribute.Name == "Capacity" && attribute.Value == "450 ml");
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"/api/comparison?ids={secondId}&ids={otherId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/comparison?ids={secondId}&ids={secondId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/comparison?ids={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/comparison/ask", new { productIds = new[] { secondId }, question = "Compare" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/comparison/ask", new { productIds = new[] { secondId, otherId }, question = "Compare" })).StatusCode);
        var answer = await client.PostAsJsonAsync("/api/comparison/ask", new { productIds = new[] { secondId, _productId }, question = "Which has more capacity?" });
        answer.EnsureSuccessStatusCode();
        var reply = (await answer.Content.ReadFromJsonAsync<AssistantAnswer>())!;
        Assert.Equal(new[] { secondId, _productId }, reply.ReferencedProductIds);
        Assert.DoesNotContain(secondId.ToString(), chat.SystemPrompt);
        Assert.DoesNotContain(_productId.ToString(), chat.SystemPrompt);
        Assert.Contains("COMPARE-2", chat.SystemPrompt);
        Assert.Contains("450 ml", chat.SystemPrompt);
        Assert.Contains("300 ml", chat.SystemPrompt);
        Assert.DoesNotContain("COMPARE-3", chat.SystemPrompt);
        Assert.Equal(1, chat.Calls);
        chat.Unavailable = true;
        var unavailable = await client.PostAsJsonAsync("/api/comparison/ask", new { productIds = new[] { secondId, _productId }, question = "Compare again" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        (await client.GetAsync($"/api/comparison?ids={secondId}&ids={_productId}")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ProductDiscount_IsAuthorizedDoesNotStackAndUpdatesCartPrice()
    {
        var url = $"/api/admin/products/{_productId}/discount";
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PutAsJsonAsync(url, new { percent = 20 })).StatusCode);
        _client.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        (await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 1))).EnsureSuccessStatusCode();
        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync(url, new { percent = 100 })).StatusCode);
        for (var repeat = 0; repeat < 2; repeat++)
        {
            var response = await _client.PutAsJsonAsync(url, new { percent = 20 });
            response.EnsureSuccessStatusCode();
            var product = (await response.Content.ReadFromJsonAsync<ProductDto>())!;
            Assert.Equal(11.40m, product.Price);
            Assert.Equal(14.25m, product.OriginalPrice);
        }
        var cart = (await _client.GetFromJsonAsync<CartDto>("/api/cart"))!;
        Assert.Equal(11.40m, cart.Total);
        var discounted = (await _client.GetFromJsonAsync<ProductPage>("/api/admin/products?discountedOnly=true&search=TEST-"))!;
        Assert.Single(discounted.Items);
        (await _client.PutAsJsonAsync(url, new { percent = (decimal?)null })).EnsureSuccessStatusCode();
        var restored = (await _client.GetFromJsonAsync<ProductDto>($"/api/products/{_productId}"))!;
        Assert.Equal(14.25m, restored.Price);
        Assert.Null(restored.OriginalPrice);
    }

    private sealed class ComparisonChatClient : IChatClient
    {
        public string SystemPrompt { get; private set; } = "";
        public int Calls { get; private set; }
        public int? LastMaxOutputTokens { get; private set; }
        public bool Unavailable { get; set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Unavailable) throw new HttpRequestException("Provider unavailable");
            SystemPrompt = messages.First().Text ?? "";
            LastMaxOutputTokens = options?.MaxOutputTokens;
            Assert.IsType<ChatResponseFormatJson>(options?.ResponseFormat);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
                """{"answer":"The comparison cup is larger.","productNumbers":[1,2,3]}""")));
        }
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        { await Task.CompletedTask; yield break; }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private const string AdminApiKey = "integration-test-key";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("pgvector/pgvector:pg16")
        .WithDatabase("shoprag_tests")
        .WithUsername("shoprag")
        .WithPassword("shoprag-test-password")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private Guid _categoryId;
    private Guid _productId;
    private Guid _customerId;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["AdminApiKey"] = AdminApiKey,
                    ["NovaPoshta:ApiKey"] = string.Empty,
                    ["OrderEmail:Mode"] = string.Empty
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<ShopDbContext>>();
                services.RemoveAll<ShopDbContext>();
                services.AddDbContext<ShopDbContext>(options =>
                    options.UseNpgsql(_postgres.GetConnectionString(), npgsql => npgsql.UseVector()));
            });
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            await dbContext.Database.MigrateAsync();
            var actualDatabase = await dbContext.Database
                .SqlQueryRaw<string>("SELECT current_database() AS \"Value\"")
                .SingleAsync();
            Assert.Equal("shoprag_tests", actualDatabase);
            var category = new Category("Test category");
            var customer = new Customer("Test customer", "customer@example.test");
            var product = new Product("Test product", "For integration tests", 14.25m, category.Id, "TEST-" + Guid.NewGuid().ToString("N"), 8);
            _categoryId = category.Id;
            _productId = product.Id;
            _customerId = customer.Id;
            dbContext.AddRange(category, customer, product);
            await dbContext.SaveChangesAsync();
        }

        _client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task CatalogEndpoints_ReturnPagedAndFilteredProducts()
    {
        var filtered = await _client.GetFromJsonAsync<ProductPage>($"/api/products?page=1&pageSize=5&categoryId={_categoryId}&minPrice=10&maxPrice=20");
        var product = await _client.GetFromJsonAsync<ProductDto>($"/api/products/{_productId}");

        Assert.NotNull(filtered);
        Assert.Contains(filtered.Items, item => item.Id == _productId);
        Assert.NotNull(product);
        Assert.Equal(_productId, product.Id);
        Assert.Equal(14.25m, product.Price);
    }

    [Fact]
    public async Task CatalogEndpoints_FilterAndSortAcrossPagesWithOnlyFilterableAttributes()
    {
        var type = new ProductType(_categoryId, "Текстиль");
        type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, "Колір", false, true));
        type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, "Матеріал", false, true));
        type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, "Код постачальника", false, false));
        Product CreateProduct(string label, string color, string material, decimal price, int stock)
        {
            var product = new Product(label, "Тестова характеристика", price, _categoryId, label, stock, productTypeId: type.Id);
            product.ReplaceAttributes([("колір", color), ("Матеріал", material), ("Код постачальника", "Внутрішній")]);
            return product;
        }

        var white = CreateProduct("Z-white", "Білий", "Бавовна", 95, 5);
        var red = CreateProduct("Z-red", "Червоний", "Бавовна", 122, 2);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            db.Add(type);
            db.AddRange(Enumerable.Range(1, 42).Select(index => CreateProduct($"A-{index:D2}", "Чорний", "Бавовна", 90, 2)));
            db.AddRange(white, red, CreateProduct("Z-linen", "Червоний", "Льон", 150, 2),
                CreateProduct("Z-unavailable", "Білий", "Бавовна", 155, 0));
            await db.SaveChangesAsync();
        }

        var scopeQuery = $"categoryId={_categoryId}&productTypeId={type.Id}";
        var facets = await _client.GetFromJsonAsync<CatalogFacets>($"/api/products/facets?{scopeQuery}");
        Assert.NotNull(facets);
        Assert.Equal(155, facets.MaxPrice);
        Assert.Contains("Білий", Assert.Single(facets.Attributes, facet => facet.Name == "Колір").Values);
        Assert.DoesNotContain(facets.Attributes, facet => facet.Name == "Код постачальника");

        var filters = Uri.EscapeDataString(JsonSerializer.Serialize(new Dictionary<string, string[]>
        {
            ["Колір"] = ["Білий", "Червоний"],
            ["Матеріал"] = ["Бавовна"]
        }));
        var search = $"/api/products?{scopeQuery}&pageSize=1&sort=price-desc&inStock=true&attributes={filters}";
        var first = await _client.GetFromJsonAsync<ProductPage>($"{search}&page=1");
        var second = await _client.GetFromJsonAsync<ProductPage>($"{search}&page=2");
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(2, first.TotalCount);
        Assert.Equal(2, second.TotalCount);
        Assert.Equal(red.Id, Assert.Single(first.Items).Id);
        Assert.Equal(white.Id, Assert.Single(second.Items).Id);
    }

    [Fact]
    public async Task AccountProfileEndpoint_RequiresCurrentPasswordAndCanChangePassword()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var email = $"profile-{Guid.NewGuid():N}@example.test";
        var register = await client.PostAsJsonAsync("/api/account/register", new
        {
            name = "Profile Customer",
            email,
            password = "original-password-123"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var wrongPassword = await client.PutAsJsonAsync("/api/account/profile", new
        {
            currentPassword = "wrong-password",
            name = "Updated Customer",
            newPassword = "replacement-password-456"
        });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);

        var updated = await client.PutAsJsonAsync("/api/account/profile", new
        {
            currentPassword = "original-password-123",
            name = "Updated Customer",
            newPassword = "replacement-password-456"
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var profile = await updated.Content.ReadFromJsonAsync<AccountProfile>();
        Assert.NotNull(profile);
        Assert.Equal("Updated Customer", profile.Name);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/account/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/account/login", new
        {
            email,
            password = "original-password-123"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/account/login", new
        {
            email,
            password = "replacement-password-456"
        })).StatusCode);
    }

    [Fact]
    public async Task OrderEndpoint_CreatesOrderAndDecrementsStock()
    {
        _client.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        var addResponse = await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 3));
        Assert.Equal(HttpStatusCode.OK, addResponse.StatusCode);

        var checkout = new CheckoutDetails("Test recipient", "recipient@example.test", "+380501234567", "Test Street 1");
        var orderResponse = await _client.PostAsJsonAsync("/api/orders", checkout);
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var order = await orderResponse.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(order);
        Assert.Equal(42.75m, order.Total);
        Assert.Single(order.Items);
        Assert.Equal("Test recipient", order.RecipientName);
        Assert.Equal("recipient@example.test", order.Email);
        Assert.Equal("Confirmed", order.Status);
        Assert.Equal("Confirmed", Assert.Single(order.StatusHistory).Status);
        var trackedOrder = await _client.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}");
        Assert.NotNull(trackedOrder);
        Assert.Equal(order.Id, trackedOrder.Id);

        _client.DefaultRequestHeaders.Remove("X-Customer-Id");
        _client.DefaultRequestHeaders.Add("X-Customer-Id", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/orders/{order.Id}")).StatusCode);

        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        var adminOrders = await _client.GetFromJsonAsync<OrderPage>("/api/admin/orders?page=1&pageSize=10");
        Assert.NotNull(adminOrders);
        Assert.Contains(adminOrders.Items, item => item.Id == order.Id);

        var statusResponse = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "processing" });
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        order = await statusResponse.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(order);
        Assert.Equal("Processing", order.Status);
        Assert.Equal(new[] { "Confirmed", "Processing" }, order.StatusHistory.Select(entry => entry.Status));

        statusResponse = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Shipped" });
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var trackingResponse = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/tracking", new
        {
            carrierName = "Nova Poshta",
            trackingNumber = "NP-TEST-001",
            trackingUrl = "https://tracking.example.test/NP-TEST-001"
        });
        Assert.Equal(HttpStatusCode.OK, trackingResponse.StatusCode);
        var trackingOrder = await trackingResponse.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(trackingOrder);
        Assert.Equal("Nova Poshta", trackingOrder.CarrierName);
        Assert.Equal("NP-TEST-001", trackingOrder.TrackingNumber);

        var invalidTrackingResponse = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/tracking", new
        {
            carrierName = "Nova Poshta",
            trackingNumber = "NP-TEST-001",
            trackingUrl = "javascript:alert(1)"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidTrackingResponse.StatusCode);

        statusResponse = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Delivered" });
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        statusResponse = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Processing" });
        Assert.Equal(HttpStatusCode.Conflict, statusResponse.StatusCode);

        _client.DefaultRequestHeaders.Remove("X-Customer-Id");
        _client.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        trackedOrder = await _client.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}");
        Assert.NotNull(trackedOrder);
        Assert.Equal("Delivered", trackedOrder.Status);
        Assert.Equal("Nova Poshta", trackedOrder.CarrierName);
        Assert.Equal("NP-TEST-001", trackedOrder.TrackingNumber);
        Assert.Equal("https://tracking.example.test/NP-TEST-001", trackedOrder.TrackingUrl);
        Assert.Equal(new[] { "Confirmed", "Processing", "Shipped", "Delivered" }, trackedOrder.StatusHistory.Select(entry => entry.Status));

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var product = await dbContext.Products.SingleAsync(item => item.Id == _productId);
        var cart = await dbContext.Carts.Include(item => item.Items).SingleAsync(item => item.CustomerId == _customerId);
        Assert.Equal(5, product.StockQuantity);
        Assert.Empty(cart.Items);
    }

    [Fact]
    public async Task OrderTracking_SendsOneEmailWithGuestLinkForEachSavedNumber()
    {
        var pickup = Directory.CreateTempSubdirectory("shoprag-tracking-email-");
        try
        {
            await using var factory = _factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OrderEmail:Mode"] = "Pickup",
                    ["OrderEmail:From"] = "store@example.test",
                    ["OrderEmail:PublicStoreUrl"] = "http://localhost:5173",
                    ["OrderEmail:PickupDirectory"] = pickup.FullName
                }));
            });
            using var buyer = factory.CreateClient();
            buyer.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
            (await buyer.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 1))).EnsureSuccessStatusCode();
            var purchase = await buyer.PostAsJsonAsync("/api/orders",
                new CheckoutDetails("Test recipient", "recipient@example.test", "+380501234567", "Test address"));
            var order = (await purchase.Content.ReadFromJsonAsync<OrderDto>())!;
            Assert.Equal(HttpStatusCode.Created, purchase.StatusCode);

            using var admin = factory.CreateClient();
            admin.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
            foreach (var status in new[] { "Processing", "Shipped" })
                (await admin.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status })).EnsureSuccessStatusCode();

            var tracking = new { carrierName = "Нова пошта", trackingNumber = "20450000000001", trackingUrl = "https://tracking.example.test/20450000000001" };
            for (var attempt = 0; attempt < 2; attempt++)
                (await admin.PutAsJsonAsync($"/api/admin/orders/{order.Id}/tracking", tracking)).EnsureSuccessStatusCode();

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            while (!await db.OrderTrackingNotifications.AnyAsync(item => item.OrderId == order.Id && item.SentAt != null, timeout.Token) ||
                   !await db.OrderConfirmationNotifications.AnyAsync(item => item.OrderId == order.Id && item.SentAt != null, timeout.Token))
                await Task.Delay(200, timeout.Token);

            Assert.Equal(1, await db.OrderTrackingNotifications.CountAsync(item => item.OrderId == order.Id));
            var messages = await Task.WhenAll(pickup.GetFiles("*.eml").Select(file => File.ReadAllTextAsync(file.FullName)));
            Assert.Equal(2, messages.Length);
            var bodies = messages.Select(message =>
            {
                var parts = message.Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n\n", 2, StringSplitOptions.None);
                return parts[0].Contains("Content-Transfer-Encoding: base64", StringComparison.OrdinalIgnoreCase)
                    ? Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]))
                    : parts[1];
            });
            var shipment = Assert.Single(bodies, body => body.Contains(tracking.trackingNumber, StringComparison.Ordinal));
            Assert.Contains(tracking.carrierName, shipment);
            Assert.Contains(tracking.trackingUrl, shipment);
            var orderLink = Assert.Single(shipment.Split('\n', StringSplitOptions.TrimEntries),
                line => line.StartsWith($"http://localhost:5173/orders/{order.Id}#access=", StringComparison.Ordinal));
            var accessToken = Uri.UnescapeDataString(new Uri(orderLink).Fragment["#access=".Length..]);
            using var guest = factory.CreateClient();
            guest.DefaultRequestHeaders.Add("X-Order-Access", accessToken);
            var tracked = (await guest.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}"))!;
            Assert.Equal(tracking.trackingNumber, tracked.TrackingNumber);
        }
        finally
        {
            foreach (var file in pickup.GetFiles()) file.Delete();
            pickup.Delete();
        }
    }

    [Fact]
    public async Task SendPulseApi_SendsConfirmationAndTrackingWithBearerKey()
    {
        var handler = new SendPulseEmailHandler();
        await using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OrderEmail:Mode"] = "SendPulse",
                ["OrderEmail:From"] = "store@example.test",
                ["OrderEmail:PublicStoreUrl"] = "http://localhost:5173",
                ["OrderEmail:SendPulseApiKey"] = "test-sendpulse-api-key"
            }));
            builder.ConfigureServices(services => services.AddHttpClient("SendPulseEmail")
                .ConfigurePrimaryHttpMessageHandler(() => handler));
        });
        using var buyer = factory.CreateClient();
        buyer.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        (await buyer.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 1))).EnsureSuccessStatusCode();
        var purchase = await buyer.PostAsJsonAsync("/api/orders",
            new CheckoutDetails("Test recipient", "recipient@example.test", "+380501234567", "Test address"));
        purchase.EnsureSuccessStatusCode();
        var order = (await purchase.Content.ReadFromJsonAsync<OrderDto>())!;

        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        foreach (var status in new[] { "Processing", "Shipped" })
            (await admin.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/admin/orders/{order.Id}/tracking",
            new { carrierName = "Нова пошта", trackingNumber = "20450000000002", trackingUrl = "https://tracking.example.test/20450000000002" }))
            .EnsureSuccessStatusCode();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        while (!await db.OrderConfirmationNotifications.AnyAsync(item => item.OrderId == order.Id && item.SentAt != null, timeout.Token) ||
               !await db.OrderTrackingNotifications.AnyAsync(item => item.OrderId == order.Id && item.SentAt != null, timeout.Token))
            await Task.Delay(200, timeout.Token);

        var requests = handler.Requests.ToArray();
        Assert.Equal(2, requests.Length);
        Assert.All(requests, request =>
        {
            Assert.Equal("https://api.sendpulse.com/smtp/emails", request.Url);
            Assert.Equal("Bearer", request.Scheme);
            Assert.Equal("test-sendpulse-api-key", request.Key);
            var email = request.Payload.GetProperty("email");
            Assert.Equal("store@example.test", email.GetProperty("from").GetProperty("email").GetString());
            Assert.Equal("recipient@example.test", email.GetProperty("to")[0].GetProperty("email").GetString());
        });
        Assert.Single(requests, request => request.Payload.GetProperty("email").GetProperty("text").GetString()!
            .Contains("20450000000002", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SendPulseApi_RejectedMessageStaysInQueue()
    {
        var handler = new SendPulseEmailHandler(accepted: false);
        await using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OrderEmail:Mode"] = "SendPulse",
                ["OrderEmail:From"] = "store@example.test",
                ["OrderEmail:PublicStoreUrl"] = "http://localhost:5173",
                ["OrderEmail:SendPulseApiKey"] = "test-sendpulse-api-key"
            }));
            builder.ConfigureServices(services => services.AddHttpClient("SendPulseEmail")
                .ConfigurePrimaryHttpMessageHandler(() => handler));
        });
        using var buyer = factory.CreateClient();
        buyer.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        (await buyer.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 1))).EnsureSuccessStatusCode();
        var purchase = await buyer.PostAsJsonAsync("/api/orders",
            new CheckoutDetails("Test recipient", "recipient@example.test", "+380501234567", "Test address"));
        purchase.EnsureSuccessStatusCode();
        var order = (await purchase.Content.ReadFromJsonAsync<OrderDto>())!;

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (handler.Requests.IsEmpty ||
               !await db.OrderConfirmationNotifications.AnyAsync(item => item.OrderId == order.Id && item.Attempts > 0, timeout.Token))
            await Task.Delay(200, timeout.Token);

        var notification = await db.OrderConfirmationNotifications.AsNoTracking().SingleAsync(item => item.OrderId == order.Id);
        Assert.Null(notification.SentAt);
        Assert.Single(handler.Requests);
    }

    private sealed class SendPulseEmailHandler : HttpMessageHandler
    {
        private readonly bool accepted;

        public SendPulseEmailHandler(bool accepted = true) => this.accepted = accepted;

        public ConcurrentQueue<(string Url, string? Scheme, string? Key, JsonElement Payload)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            Requests.Enqueue((request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.Scheme,
                request.Headers.Authorization?.Parameter, payload));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { result = accepted, id = accepted ? Guid.NewGuid().ToString("N") : null })
            };
        }
    }

    [Fact]
    public async Task CashOnDelivery_RequiresCurrentQuoteAndSecureGuestAccessForReturns()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NovaPoshta:ApiKey"] = "test-carrier-key",
                ["NovaPoshta:SenderCityRef"] = "",
                ["NovaPoshta:SenderCityName"] = "Test Origin",
                ["NovaPoshta:ParcelWeightKg"] = "1",
                ["OrderEmail:Mode"] = ""
            }));
            builder.ConfigureServices(services => services.AddHttpClient<NovaPoshtaClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new CheckoutCarrierHandler()));
        });
        using var buyer = factory.CreateClient();
        buyer.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        var add = await buyer.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 2));
        add.EnsureSuccessStatusCode();
        var cart = (await add.Content.ReadFromJsonAsync<CartDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 7))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PutAsJsonAsync($"/api/cart/items/{cart.Items[0].Id}", new { quantity = 9 })).StatusCode);

        var destination = new QuoteDestination(CheckoutCarrierHandler.Settlement, CheckoutCarrierHandler.Warehouse, "1");
        var firstQuoteResponse = await buyer.PostAsJsonAsync("/api/orders/quote", destination);
        firstQuoteResponse.EnsureSuccessStatusCode();
        var original = (await firstQuoteResponse.Content.ReadFromJsonAsync<CheckoutQuote>())!;
        Assert.Equal(28.50m, original.GoodsTotal);
        Assert.Equal(90m, original.DeliveryCost);
        Assert.Equal(30m, original.CashOnDeliveryFee);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
            (await db.Products.SingleAsync(item => item.Id == _productId)).SetPrice(25m);
            await db.SaveChangesAsync();
        }

        var details = new CheckoutDetails("Test recipient", "recipient@example.test", "+380501234567", "Unverified address",
            destination.CityRef, "Unverified city", destination.WarehouseRef, "Unverified warehouse", original.Token);
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync("/api/orders", details)).StatusCode);
        var updated = (await buyer.GetFromJsonAsync<CartDto>("/api/cart"))!;
        Assert.Equal(14.25m, updated.Items[0].PreviousUnitPrice);
        Assert.Equal(25m, updated.Items[0].UnitPrice);
        Assert.Equal(50m, updated.Total);

        var newQuoteResponse = await buyer.PostAsJsonAsync("/api/orders/quote", destination);
        newQuoteResponse.EnsureSuccessStatusCode();
        var newQuote = (await newQuoteResponse.Content.ReadFromJsonAsync<CheckoutQuote>())!;
        var created = await buyer.PostAsJsonAsync("/api/orders", details with { QuoteToken = newQuote.Token });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var order = (await created.Content.ReadFromJsonAsync<OrderDto>())!;
        Assert.Equal("NovaPoshtaCashOnDelivery", order.PaymentMethod);
        Assert.Equal(50m, order.Total);
        Assert.Equal(90m, order.DeliveryCost);
        Assert.Equal(30m, order.CashOnDeliveryFee);
        Assert.Equal("Verified warehouse", order.NovaPoshtaWarehouseName);
        Assert.NotNull(order.GuestAccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync($"/api/orders/{order.Id}")).StatusCode);

        using var guestLink = factory.CreateClient();
        guestLink.DefaultRequestHeaders.Add("X-Order-Access", order.GuestAccessToken);
        Assert.Equal(HttpStatusCode.OK, (await guestLink.GetAsync($"/api/orders/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guestLink.GetAsync($"/api/orders/{Guid.NewGuid()}")).StatusCode);

        var returns = $"/api/orders/{order.Id}/returns";
        var returnInput = new NewReturnRequest("Request one item", [new ReturnLine(_productId, 1)]);
        Assert.Equal(HttpStatusCode.Conflict, (await guestLink.PostAsJsonAsync(returns, returnInput)).StatusCode);
        buyer.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        foreach (var status in new[] { "Processing", "Shipped", "Delivered" })
            (await buyer.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status })).EnsureSuccessStatusCode();

        var submitted = await guestLink.PostAsJsonAsync(returns, returnInput);
        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        var requested = (await submitted.Content.ReadFromJsonAsync<ReturnResponse>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await guestLink.PostAsJsonAsync(returns,
            new NewReturnRequest("More than available", [new ReturnLine(_productId, 2)]))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guestLink.GetAsync("/api/admin/returns")).StatusCode);
        (await buyer.PutAsJsonAsync($"/api/admin/returns/{requested.Id}/decision", new ReturnDecision("Approved", "Send the item back."))).EnsureSuccessStatusCode();
        var reviewed = Assert.Single((await guestLink.GetFromJsonAsync<ReturnResponse[]>(returns))!);
        Assert.Equal("Approved", reviewed.Status);
        Assert.Equal("Send the item back.", reviewed.ReviewNote);

        using var readScope = factory.Services.CreateScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var confirmation = await readDb.OrderConfirmationNotifications.SingleAsync(item => item.OrderId == order.Id);
        Assert.True(confirmation.IncludeGuestLink);
        Assert.Null(confirmation.SentAt);
    }

    private sealed class CheckoutCarrierHandler : HttpMessageHandler
    {
        public const string Settlement = "ad6a8d51-0edf-494a-a350-210cf55af27c";
        public const string Warehouse = "e219e7da-229e-4e6f-bed8-0dd4a3342391";
        private const string SenderCity = "8d5a980d-391c-11dd-90d9-001a92567626";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var method = body.GetProperty("calledMethod").GetString();
            if (method == "getDocumentPrice")
            {
                var properties = body.GetProperty("methodProperties");
                Assert.Equal(SenderCity, properties.GetProperty("CitySender").GetString());
                Assert.Contains(properties.GetProperty("RedeliveryCalculate").GetProperty("Amount").GetString(), new[] { "29", "50" });
            }
            object data = method switch
            {
                "searchSettlements" => new[] { new { Addresses = new[]
                {
                    new { Ref = Guid.NewGuid(), MainDescription = "Test Origin", Present = "с. Test Origin", DeliveryCity = Guid.NewGuid().ToString() },
                    new { Ref = Guid.NewGuid(), MainDescription = "Test Origin", Present = "м. Test Origin", DeliveryCity = SenderCity }
                } } },
                "getWarehouses" => new[] { new
                {
                    Ref = Warehouse, Description = "Verified warehouse", Number = "1", SettlementRef = Settlement,
                    CityRef = "78ba32ae-0d65-42ec-9713-8c6c2849c09e", CityDescription = "Verified city", Latitude = 50, Longitude = 30
                } },
                "getDocumentPrice" => new[] { new { Cost = "90", CostRedelivery = "30.000000000000004" } },
                _ => throw new InvalidOperationException("Unexpected carrier method.")
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { success = true, data }, options: new JsonSerializerOptions())
            };
        }
    }

    [Fact]
    public async Task CartEndpoints_AddMergeUpdateAndRemoveItems()
    {
        var customerId = Guid.NewGuid();
        var initializeResponse = await _client.PostAsJsonAsync("/api/cart/anonymous", new { customerId });
        Assert.Equal(HttpStatusCode.OK, initializeResponse.StatusCode);

        _client.DefaultRequestHeaders.Add("X-Customer-Id", customerId.ToString());
        var firstAdd = await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 2));
        Assert.Equal(HttpStatusCode.OK, firstAdd.StatusCode);
        var secondAdd = await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 3));
        Assert.Equal(HttpStatusCode.OK, secondAdd.StatusCode);

        var cart = await secondAdd.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(cart);
        var item = Assert.Single(cart.Items);
        Assert.Equal(5, item.Quantity);
        Assert.Equal(71.25m, cart.Total);

        var updateResponse = await _client.PutAsJsonAsync($"/api/cart/items/{item.Id}", new { quantity = 4 });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        cart = await updateResponse.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(cart);
        Assert.Equal(4, Assert.Single(cart.Items).Quantity);
        Assert.Equal(57m, cart.Total);

        var removeResponse = await _client.DeleteAsync($"/api/cart/items/{item.Id}");
        Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);
        cart = await removeResponse.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(cart);
        Assert.Empty(cart.Items);
        Assert.Equal(0m, cart.Total);
    }

    [Fact]
    public async Task CustomerAccount_RegistersLogsInMergesCartAndListsOwnedOrders()
    {
        var guestCustomerId = Guid.NewGuid();
        var initialize = await _client.PostAsJsonAsync("/api/cart/anonymous", new { customerId = guestCustomerId });
        Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        _client.DefaultRequestHeaders.Add("X-Customer-Id", guestCustomerId.ToString());
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 2))).StatusCode);

        var register = await _client.PostAsJsonAsync("/api/account/register", new
        {
            name = "Account Customer",
            email = "account.customer@example.test",
            password = "Long-test-password-123!"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var profile = await register.Content.ReadFromJsonAsync<AccountProfile>();
        Assert.NotNull(profile);
        Assert.NotEqual(guestCustomerId, profile.CustomerId);

        var currentProfile = await _client.GetFromJsonAsync<AccountProfile>("/api/account/me");
        Assert.NotNull(currentProfile);
        Assert.Equal(profile.CustomerId, currentProfile.CustomerId);

        var mergedResponse = await _client.PostAsJsonAsync("/api/cart/merge", new { sourceCustomerId = guestCustomerId });
        Assert.Equal(HttpStatusCode.OK, mergedResponse.StatusCode);
        var mergedCart = await mergedResponse.Content.ReadFromJsonAsync<CartDto>();
        Assert.NotNull(mergedCart);
        Assert.Equal(profile.CustomerId, mergedCart.CustomerId);
        Assert.Equal(2, Assert.Single(mergedCart.Items).Quantity);

        var orderResponse = await _client.PostAsJsonAsync("/api/orders",
            new CheckoutDetails("Account Customer", profile.Email, "+380501234567", "Account Street 3"));
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var order = await orderResponse.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(order);
        Assert.Equal(profile.CustomerId, order.CustomerId);

        var orders = await _client.GetFromJsonAsync<OrderPage>("/api/orders");
        Assert.NotNull(orders);
        Assert.Contains(orders.Items, item => item.Id == order.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync("/api/account/logout", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/orders")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsJsonAsync("/api/account/login", new
        {
            email = profile.Email,
            password = "wrong-password"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/account/login", new
        {
            email = profile.Email,
            password = "Long-test-password-123!"
        })).StatusCode);
        orders = await _client.GetFromJsonAsync<OrderPage>("/api/orders");
        Assert.NotNull(orders);
        Assert.Contains(orders.Items, item => item.Id == order.Id);
        var ownedOrder = await _client.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}");
        Assert.NotNull(ownedOrder);
        Assert.Equal(profile.CustomerId, ownedOrder.CustomerId);
    }

    [Fact]
    public async Task AdminProductEndpoint_RequiresApiKey()
    {
        var response = await _client.GetAsync("/api/admin/products");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/admin/orders")).StatusCode);

        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        response = await _client.GetAsync("/api/admin/products");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CancellingAnOrder_RestoresStockOnceAndRecordsStatusHistory()
    {
        _client.DefaultRequestHeaders.Add("X-Customer-Id", _customerId.ToString());
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 3))).StatusCode);
        var checkout = new CheckoutDetails("Test recipient", "recipient@example.test", "+380501234567", "Test Street 1");
        var createResponse = await _client.PostAsJsonAsync("/api/orders", checkout);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var order = await createResponse.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(order);

        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        var cancellation = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Cancelled" });
        Assert.Equal(HttpStatusCode.OK, cancellation.StatusCode);
        var cancelledOrder = await cancellation.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(cancelledOrder);
        Assert.Equal("Cancelled", cancelledOrder.Status);
        Assert.Equal(new[] { "Confirmed", "Cancelled" }, cancelledOrder.StatusHistory.Select(entry => entry.Status));

        var repeatedCancellation = await _client.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Cancelled" });
        Assert.Equal(HttpStatusCode.OK, repeatedCancellation.StatusCode);
        var unchangedOrder = await repeatedCancellation.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(unchangedOrder);
        Assert.Equal(2, unchangedOrder.StatusHistory.Count);

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var product = await dbContext.Products.SingleAsync(item => item.Id == _productId);
        Assert.Equal(8, product.StockQuantity);
    }

    [Fact]
    public async Task CustomerCanCancelOnlyTheirOwnUnshippedOrder()
    {
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _client.PostAsync($"/api/orders/{Guid.NewGuid()}/cancel", content: null)).StatusCode);

        var loginA = new { name = "Customer A", email = "customer.a@example.test", password = "Long-password-A-123!" };
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync("/api/account/register", loginA)).StatusCode);
        _client.DefaultRequestHeaders.Add("X-Customer-Id", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 3))).StatusCode);
        var checkoutA = new CheckoutDetails("Customer A", loginA.email, "+380501234567", "A Street 1");
        var createA = await _client.PostAsJsonAsync("/api/orders", checkoutA);
        Assert.Equal(HttpStatusCode.Created, createA.StatusCode);
        var orderA = await createA.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(orderA);
        Assert.True(orderA.CanBeCancelled);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync("/api/account/logout", content: null)).StatusCode);
        var loginB = new { name = "Customer B", email = "customer.b@example.test", password = "Long-password-B-123!" };
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync("/api/account/register", loginB)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsync($"/api/orders/{orderA.Id}/cancel", content: null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync("/api/account/logout", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/account/login", new { email = loginA.email, password = loginA.password })).StatusCode);
        var cancelA = await _client.PostAsync($"/api/orders/{orderA.Id}/cancel", content: null);
        Assert.Equal(HttpStatusCode.OK, cancelA.StatusCode);
        var cancelled = await cancelA.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(cancelled);
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.False(cancelled.CanBeCancelled);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/cart/items", new CartItemInput(_productId, 1))).StatusCode);
        var createSecond = await _client.PostAsJsonAsync("/api/orders", new CheckoutDetails("Customer A", loginA.email, "+380501234567", "A Street 1"));
        Assert.Equal(HttpStatusCode.Created, createSecond.StatusCode);
        var orderSecond = await createSecond.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(orderSecond);
        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync($"/api/admin/orders/{orderSecond.Id}/status", new { status = "Processing" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync($"/api/admin/orders/{orderSecond.Id}/status", new { status = "Shipped" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync($"/api/orders/{orderSecond.Id}/cancel", content: null)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var product = await dbContext.Products.SingleAsync(item => item.Id == _productId);
        Assert.Equal(7, product.StockQuantity);
    }

    [Fact]
    public async Task AdminProductEndpoint_CreatesUpdatesAndDeletesProducts()
    {
        _client.DefaultRequestHeaders.Add("X-Api-Key", AdminApiKey);
        var createResponse = await _client.PostAsJsonAsync("/api/admin/products", new ProductInput(
            "Admin-created item", "Created in integration test", 42.50m, _categoryId, "ADMIN-CRUD-001", 7));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(created);
        Assert.Equal("ADMIN-CRUD-001", created.Sku);

        var updateResponse = await _client.PutAsJsonAsync($"/api/admin/products/{created.Id}", new ProductInput(
            "Updated item", "Updated in integration test", 50m, _categoryId, "ADMIN-CRUD-001", 9));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(updated);
        Assert.Equal("Updated item", updated.Name);
        Assert.Equal(9, updated.StockQuantity);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/admin/products/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/products/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task SemanticSearch_RanksByCosineAndAppliesCatalogFilters()
    {
        var category = new Category("Search category " + Guid.NewGuid().ToString("N"));
        var otherCategory = new Category("Other search category " + Guid.NewGuid().ToString("N"));
        var redShoes = new Product("Red shoes", "Comfortable running footwear", 55m, category.Id, "RED-" + Guid.NewGuid().ToString("N"), 4);
        var blueBag = new Product("Blue bag", "Travel accessory", 35m, category.Id, "BLUE-" + Guid.NewGuid().ToString("N"), 2);
        var expensiveShoes = new Product("Red shoes premium", "Premium running footwear", 250m, category.Id, "PREM-" + Guid.NewGuid().ToString("N"), 3);
        var otherShoes = new Product("Red shoes other", "Running footwear", 45m, otherCategory.Id, "OTHER-" + Guid.NewGuid().ToString("N"), 3);
        var fake = new FakeEmbeddingService();
        redShoes.SetEmbedding(await fake.EmbedAsync($"{redShoes.Name} {redShoes.Description}", EmbeddingInputType.Passage, CancellationToken.None));
        blueBag.SetEmbedding(await fake.EmbedAsync($"{blueBag.Name} {blueBag.Description}", EmbeddingInputType.Passage, CancellationToken.None));
        expensiveShoes.SetEmbedding(await fake.EmbedAsync($"{expensiveShoes.Name} {expensiveShoes.Description}", EmbeddingInputType.Passage, CancellationToken.None));
        otherShoes.SetEmbedding(await fake.EmbedAsync($"{otherShoes.Name} {otherShoes.Description}", EmbeddingInputType.Passage, CancellationToken.None));

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        dbContext.AddRange(category, otherCategory, redShoes, blueBag, expensiveShoes, otherShoes);
        await dbContext.SaveChangesAsync();

        var search = new PgVectorSearchService(dbContext, fake);
        var results = await search.SearchAsync("red running shoes", 10,
            new SearchFilters(category.Id, MinPrice: 40m, MaxPrice: 100m), CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal(redShoes.Id, result.ProductId);
        Assert.InRange(result.Score, 0.0, 1.0);
    }
}
