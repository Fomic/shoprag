using System.Text.Json;
using Microsoft.Extensions.AI;
using ShopRag.Application.Assistant;
using ShopRag.Application.Search;
using ShopRag.Domain.Entities;

namespace ShopRag.UnitTests.Assistant;

public sealed class AssistantServiceTests
{
    [Fact]
    public async Task AskAsync_IncludesGroundingAndHistory_AndAcceptsOnlyRetrievedReferences()
    {
        var product = new Product("Кавоварка", "Кавоварка для еспресо", 2500m, Guid.NewGuid(), "SKU-1", 3, brand: "Demo");
        product.ReplaceAttributes([("Тиск", "15 бар"), ("Об’єм резервуара", "1,2 л")]);
        var productId = product.Id;
        var inventedId = Guid.NewGuid();
        var search = new FakeSearchService([
            new SearchResult(productId, "Кавоварка", "Старий опис", 3000m, product.CategoryId, "SKU-1", 0, 0.92),
            new SearchResult(inventedId, "Видалений товар", "", 100m, product.CategoryId, "REMOVED", 0, 0.8)
        ]);
        var resolver = new FakeSearchResolver(search);
        var repository = new FakeConversationRepository();
        var conversationId = Guid.NewGuid();
        repository.History.Add(Turn("user", "Потрібен старий контекст, який завеликий для цього запиту."));
        repository.History.Add(Turn("assistant", new string('x', 600)));
        repository.History.Add(Turn("user", "Я шукаю техніку для кухні"));
        repository.History.Add(Turn("assistant", "Можу допомогти."));
        var chat = new FakeChatClient($"Кавоварка (productId: {productId}) має тиск 15 бар і коштує 2500 грн. SKU-1.\nPRODUCT_REFERENCES: {productId}, {inventedId}");
        var service = new AssistantService(chat, new AssistantContextBuilder(resolver, new FakeCatalog([product])), repository,
            new AssistantOptions { HistoryUtf8ByteLimit = 200 });

        var result = await service.AskAsync(conversationId, "Яка ціна кавоварки?");

        Assert.Equal("Кавоварка має тиск 15 бар і коштує 2500 грн. SKU-1.", result.Content);
        Assert.Equal(new AssistantProductLink(productId, "Кавоварка"), Assert.Single(result.Products));
        Assert.Equal(4, chat.Messages.Count);
        Assert.Equal(ChatRole.System, chat.Messages[0].Role);
        Assert.Contains("only using the products", chat.Messages[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Always reply in the user's language", chat.Messages[0].Text);
        using var context = JsonDocument.Parse(chat.Messages[0].Text!.Split("Provided products:", 2)[1]);
        var record = Assert.Single(context.RootElement.EnumerateArray());
        Assert.Equal(productId, record.GetProperty("productId").GetGuid());
        Assert.Equal("Кавоварка", record.GetProperty("name").GetString());
        Assert.Equal("Кавоварка для еспресо", record.GetProperty("description").GetString());
        Assert.Equal(2500m, record.GetProperty("priceUah").GetDecimal());
        Assert.Equal(3, record.GetProperty("stockQuantity").GetInt32());
        Assert.Equal("15 бар", record.GetProperty("attributes").GetProperty("Тиск").GetString());
        Assert.Equal("1,2 л", record.GetProperty("attributes").GetProperty("Об’єм резервуара").GetString());
        Assert.Equal("Я шукаю техніку для кухні", chat.Messages[1].Text);
        Assert.Equal("Можу допомогти.", chat.Messages[2].Text);
        Assert.Equal("Яка ціна кавоварки?", chat.Messages[3].Text);
    }

    [Fact]
    public async Task AskAsync_WithNoRetrievedProducts_ProvidesNotFoundInstructionAndReturnsNoReferences()
    {
        var search = new FakeSearchService([]);
        var chat = new FakeChatClient("не знайдено\nPRODUCT_REFERENCES: none");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([])),
            new FakeConversationRepository(), new AssistantOptions());

        var result = await service.AskAsync(Guid.NewGuid(), "Чи є синій дракон?");

        Assert.Contains("equivalent of \"not found\"", chat.Messages[0].Text);
        Assert.Contains("No products were retrieved", chat.Messages[0].Text);
        Assert.Equal("не знайдено", result.Content);
        Assert.Empty(result.Products);
    }

    [Theory]
    [InlineData("Який з них найкращий?", false)]
    [InlineData("Який з них найкращий", true)]
    [InlineData("Порівняй їх для ігор у дорозі", false)]
    [InlineData("А чим вони відрізняються за часом роботи від батареї?", true)]
    public async Task CatalogMode_ReloadsPreviousRecommendationsForFollowUps(string question, bool afterUnansweredFollowUp)
    {
        var first = Card("ASUS TUF FA506NC-HN083W", "LAP-1", ("Відеокарта", "NVIDIA RTX 3050"));
        var second = Card("HP Victus 15-fb3122AX", "LAP-2", ("Відеокарта", "NVIDIA RTX 2050"));
        var unrelated = Card("Acer Different Laptop", "OTHER", ("Відеокарта", "NVIDIA RTX 4050"));
        first.SetPrice(19_499m);
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Порадь ігрові ноутбуки до 30000 грн."));
        repository.History.Add(Turn("assistant", "Ось два варіанти.") with
        {
            Products = [new(first.Id, "Застаріла назва"), new(second.Id, second.Name)]
        });
        if (afterUnansweredFollowUp)
        {
            repository.History.Add(Turn("user", "Який з них найкращий?"));
            repository.History.Add(Turn("assistant", "Не вдалося знайти потрібні картки."));
        }
        var search = new FakeSearchService([Hit(unrelated)]);
        var chat = new FakeChatClient("""{"answer":"ASUS TUF FA506NC-HN083W має RTX 3050.","productNumbers":[1]}""");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, second, unrelated])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        using var evidence = JsonDocument.Parse(chat.Messages[0].Text!.Split("Catalog cards and server-verified evidence:\n", 2)[1]);
        var cards = evidence.RootElement.GetProperty("cards").EnumerateArray().ToArray();
        Assert.Equal(new[] { first.Sku, second.Sku }, cards.Select(card => card.GetProperty("sku").GetString()));
        Assert.Equal(19_499m, cards[0].GetProperty("priceUah").GetDecimal());
        Assert.Equal(new AssistantProductLink(first.Id, first.Name), Assert.Single(reply.Products));
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_AsksWhichCardWhenASingularReferenceIsAmbiguous()
    {
        var first = Card("First Laptop", "FIRST");
        var second = Card("Second Laptop", "SECOND");
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Порадь два ноутбуки."));
        repository.History.Add(Turn("assistant", "Ось два варіанти.") with
        {
            Products = [new(first.Id, first.Name), new(second.Id, second.Name)]
        });
        var search = new FakeSearchService([]);
        var chat = new FakeChatClient("No generation needed.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, second])), repository, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "А в нього є щось особливе?");

        Assert.Empty(reply.Products);
        Assert.Contains("Уточніть", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("А другої?")]
    [InlineData("А передостанньої?")]
    [InlineData("А №2?")]
    [InlineData("А 2-ї?")]
    public async Task CatalogMode_ResolvesPositionsBeyondTheModelPromptHistory(string reference)
    {
        var first = Card("First GPU", "FIRST", ("Довжина", "285 мм"));
        var second = Card("Second GPU", "SECOND", ("Довжина", "315 мм"));
        var third = Card("Third GPU", "THIRD", ("Довжина", "26 см"));
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Порадь три відеокарти."));
        repository.History.Add(Turn("assistant", "Ось три варіанти.") with
        {
            Products = [new(first.Id, first.Name), new(second.Id, second.Name), new(third.Id, third.Name)]
        });
        for (var i = 0; i < 6; i++)
        {
            repository.History.Add(Turn("user", "Довжина першої?"));
            repository.History.Add(Turn("assistant", "Довжина — 285 мм.") with { Products = [new(first.Id, first.Name)] });
        }
        var search = new FakeSearchService([]);
        var chat = new FakeChatClient("No generation needed.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, second, third])), repository, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var alternate = await service.AskAsync(Guid.NewGuid(), reference);
        var shortest = await service.AskAsync(Guid.NewGuid(), "Яка з цих трьох найкоротша?");

        Assert.Equal(second.Id, Assert.Single(alternate.Products).ProductId);
        Assert.Contains("315 мм", alternate.Content);
        Assert.Equal(third.Id, Assert.Single(shortest.Products).ProductId);
        Assert.Contains("26 см", shortest.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_KeepsAnOpenQuestionAboutAnOrdinalOnTheSelectedCard()
    {
        var first = Card("First Monitor", "FIRST");
        var second = Card("Second Monitor", "SECOND");
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Порадь два монітори."));
        repository.History.Add(Turn("assistant", "Ось два варіанти.") with
        {
            Products = [new(first.Id, first.Name), new(second.Id, second.Name)]
        });
        var search = new FakeSearchService([Hit(first)]);
        var chat = new FakeChatClient("""{"answer":"У картці не вказано сумісність із кронштейнами.","productNumbers":[1]}""");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, second])), repository, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "З якими кронштейнами сумісний другий?");

        Assert.Equal(second.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("не вказано", reply.Content);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("Який смартфон найкращий?")]
    [InlineData("Підбери смартфон, щоб у нього була хороша камера.")]
    public async Task CatalogMode_NewProductRequestDoesNotReuseEarlierRecommendations(string question)
    {
        var previous = Card("Notebook for gaming", "OLD");
        var current = Card("Phone with OLED", "NEW");
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Порадь ігровий ноутбук."));
        repository.History.Add(Turn("assistant", "Ось ноутбук.") with { Products = [new(previous.Id, previous.Name)] });
        var chat = new FakeChatClient("""{"answer":"Знайшов смартфон.","productNumbers":[1]}""");
        var search = new FakeSearchService([Hit(current)]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([previous, current], [current])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(new AssistantProductLink(current.Id, current.Name), Assert.Single(reply.Products));
        Assert.Equal(1, search.Calls);
    }

    [Theory]
    [InlineData("Надай 5 ноутбуків з 3050 відеокартою", "NVIDIA RTX 3050", "NVIDIA RTX 3050 Ti")]
    [InlineData("Надай 5 ноутбуків з відеокартою 3050 Ti", "NVIDIA RTX 3050 Ti", "NVIDIA RTX 3050")]
    public async Task CatalogMode_ResolvesGpuShorthandOnANewTopicAndHonorsTheCount(string question, string chip, string otherEdition)
    {
        var earlier = Card("Wireless Headset", "AUDIO");
        var correct = Enumerable.Range(1, 6).Select(index => Card($"Laptop {index}", $"LAP-{index}", ("Відеокарта", chip))).ToArray();
        var wrong = Card("Laptop other edition", "OTHER", ("Відеокарта", otherEdition));
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери повнорозмірні навушники."));
        repository.History.Add(Turn("assistant", "Ось навушники.") with { Products = [new(earlier.Id, earlier.Name)] });
        var search = new FakeSearchService([Hit(earlier), Hit(wrong), .. correct.Select(Hit)]);
        var chat = new FakeChatClient("""{"answer":"Попередня добірка містить лише навушники.", "productNumbers":[]}""");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([earlier, wrong, .. correct], [wrong, .. correct])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(correct.Take(5).Select(product => product.Id), reply.Products.Select(product => product.ProductId));
        Assert.Contains($"Графічний чип — {chip}", reply.Content);
        Assert.DoesNotContain(earlier.Name, reply.Content);
        Assert.DoesNotContain(wrong.Name, reply.Content);
    }

    [Theory]
    [InlineData("А можеш сказати чим вони відрізняються, щоб я вже з того вибрав", false)]
    [InlineData("А яка між ними різниця?", true)]
    public async Task CatalogMode_ComparisonUsesFactsFromTheOriginalShortlist(string question, bool afterUnrelatedReply)
    {
        var laptops = Enumerable.Range(1, 5).Select(index => Card($"Gaming Laptop {index}", $"LAP-{index}",
            ("Відеокарта", index == 1 ? "NVIDIA RTX 3050" : "NVIDIA RTX 2050"))).ToArray();
        laptops[0].SetPrice(19_499m);
        var unrelated = Card("Wireless Headset", "OTHER");
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери ноутбук до 26к, щоб був з дискретною відеокартою"));
        repository.History.Add(Turn("assistant", "Ось п’ять моделей.") with
        {
            Products = laptops.Select(product => new AssistantProductLink(product.Id, product.Name)).ToArray()
        });
        if (afterUnrelatedReply)
        {
            repository.History.Add(Turn("user", "А можеш сказати чим вони відрізняються, щоб я вже з того вибрав"));
            repository.History.Add(Turn("assistant", "Ось характеристики навушників.") with
            {
                Products = [new(unrelated.Id, unrelated.Name)]
            });
        }
        var chat = new FakeChatClient("No model call needed.");
        var search = new FakeSearchService([Hit(unrelated)]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([.. laptops, unrelated])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(laptops.Select(product => product.Id), reply.Products.Select(product => product.ProductId));
        Assert.Contains($"{laptops[0].Name}. Ціна — 19499 грн · Відеокарта — NVIDIA RTX 3050.", reply.Content);
        Assert.Contains($"{laptops[1].Name}. Ціна — 1200 грн · Відеокарта — NVIDIA RTX 2050.", reply.Content);
        Assert.DoesNotContain(unrelated.Name, reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("А ці два чим відрізняються", false)]
    [InlineData("А ці два чим відрізняються", true)]
    [InlineData("Порівняй ці дві моделі.", false)]
    [InlineData("Чим відрізняються ці два ноутбуки?", false)]
    public async Task CatalogMode_ExplicitPairUsesTheTwoVerifiedMatchesFromThePreviousAnswer(string comparison, bool afterOldFailure)
    {
        var asus = Card("ASUS TUF Gaming", "ASUS", ("Матриця", "IPS-рівня"));
        var hpFirst = Card("HP Victus 15-fb3011AX", "HP-1", ("Матриця", "IPS"), ("Процесор", "AMD Ryzen 5 5600H"));
        var hpSecond = Card("HP Victus 15-fb3125AX", "HP-2", ("Матриця", "IPS"), ("Процесор", "AMD Ryzen 7 7445H"));
        var msi = Card("MSI Thin 15", "MSI", ("Матриця", "IPS-рівня"));
        var unknown = Card("Laptop with no panel data", "UNKNOWN");
        hpFirst.SetPrice(22_299m);
        hpSecond.SetPrice(25_099m);
        Product[] products = [asus, msi, hpFirst, unknown, hpSecond];
        var expected = new[] { hpFirst.Id, hpSecond.Id };
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Надай 5 ноутбуків з 3050 відеокартою"));
        repository.History.Add(Turn("assistant", "Ось п’ять ноутбуків.") with
        {
            Products = products.Select(product => new AssistantProductLink(product.Id, product.Name)).ToArray()
        });
        var search = new FakeSearchService([Hit(asus), Hit(msi)]);
        var chat = new FakeChatClient("The two follow-ups are answered from the cards.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog(products)), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });
        var conversation = Guid.NewGuid();
        const string filter = "Який з них має ips";

        var filtered = await service.AskAsync(conversation, filter);
        repository.History.Add(Turn("user", filter));
        repository.History.Add(Turn("assistant", filtered.Content) with { Products = filtered.Products });
        if (afterOldFailure)
        {
            repository.History.Add(Turn("user", "А ці два чим відрізняються"));
            repository.History.Add(Turn("assistant", "Згаданих ноутбуків не знайдено."));
        }
        var reply = await service.AskAsync(conversation, comparison);

        Assert.Equal(expected, filtered.Products.Select(product => product.ProductId));
        Assert.Equal(expected, reply.Products.Select(product => product.ProductId));
        Assert.Contains("22299 грн", reply.Content);
        Assert.Contains("25099 грн", reply.Content);
        Assert.Contains("AMD Ryzen 5 5600H", reply.Content);
        Assert.Contains("AMD Ryzen 7 7445H", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_OrdinalComparisonNarrowsTheGroupAndAnExplicitReturnRestoresIt()
    {
        var products = Enumerable.Range(1, 4).Select(index =>
        {
            var product = Card($"Display {index}", $"DISPLAY-{index}", ("Частота оновлення", $"{100 + 20 * index} Гц"));
            product.SetPrice(5000 + 500 * index);
            return product;
        }).ToArray();
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери 4 монітори."));
        repository.History.Add(Turn("assistant", "Ось монітори.") with
        {
            Products = products.Select(product => new AssistantProductLink(product.Id, product.Name)).ToArray()
        });
        var chat = new FakeChatClient("No generation needed.");
        var search = new FakeSearchService([]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog(products)), repository, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });
        var conversationId = Guid.NewGuid();

        var compared = await AskAndRemember("З початкової добірки порівняй другий і четвертий за частотою оновлення.");
        var difference = await AskAndRemember("Яка між ними різниця в ціні?");
        var cheapest = await AskAndRemember("З усієї першої добірки який найдешевший?");

        var expectedPair = new[] { products[1].Id, products[3].Id };
        Assert.Equal(expectedPair, compared.Products.Select(product => product.ProductId));
        Assert.Contains("140 Гц", compared.Content);
        Assert.Contains("180 Гц", compared.Content);
        Assert.Equal(expectedPair, difference.Products.Select(product => product.ProductId));
        Assert.Contains("1000 грн", difference.Content);
        Assert.Equal(products[0].Id, Assert.Single(cheapest.Products).ProductId);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);

        async Task<AssistantReply> AskAndRemember(string question)
        {
            var reply = await service.AskAsync(conversationId, question);
            repository.History.Add(Turn("user", question));
            repository.History.Add(Turn("assistant", reply.Content) with { Products = reply.Products });
            return reply;
        }
    }

    [Fact]
    public async Task CatalogMode_ShowsAnExactProductByItsModelCodeWithTheNamePrefix()
    {
        var product = Card("Atlas Pro 18 HX AX9-752 Gaming · 32 ГБ / 1024 ГБ", "NOTE-752");
        product.SetPrice(25_500);
        var search = new FakeSearchService([]);
        var chat = new FakeChatClient("No generation needed.");
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([product])),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "Покажи Atlas Pro 18 HX AX9-752.");

        Assert.Equal(product.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("25500 грн", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("IP66", true)]
    [InlineData("IP00", false)]
    public async Task CatalogMode_FiltersTheShortlistByTheRequestedProtectionRating(string rating, bool found)
    {
        var known = Card("Outdoor camera", "OUTDOOR", ("Ступінь захисту", "IP66"));
        var unknown = Card("Camera without a rating", "UNKNOWN");
        var history = new FakeConversationRepository();
        history.History.Add(Turn("user", "Підбери IP-камери."));
        history.History.Add(Turn("assistant", "Ось дві камери.") with
        {
            Products = [new(known.Id, known.Name), new(unknown.Id, unknown.Name)]
        });
        var chat = new FakeChatClient("No generation needed.");
        var search = new FakeSearchService([]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([known, unknown])), history, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), $"Які з них мають захист {rating}?");

        if (found)
            Assert.Equal(known.Id, Assert.Single(reply.Products).ProductId);
        else
            Assert.Empty(reply.Products);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_ComparesExplicitStorageVariantsFromTheirCards()
    {
        var first = Card("Lexar EQ790 · 1000 ГБ", "FIRST", ("Місткість", "1000 ГБ"));
        var second = Card("ADATA XPG GAMMIX S70 Blade · 4000 ГБ", "SECOND", ("Місткість", "4000 ГБ"));
        var search = new FakeSearchService([]);
        var chat = new FakeChatClient("No generation needed.");
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([first, second])),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(),
            "Порівняй SSD Lexar EQ790 1000 ГБ та ADATA XPG GAMMIX S70 Blade 4000 ГБ за місткістю і ціною.");

        Assert.Equal(new[] { first.Id, second.Id }, reply.Products.Select(product => product.ProductId));
        Assert.Contains("Місткість — 1000 ГБ", reply.Content);
        Assert.Contains("Місткість — 4000 ГБ", reply.Content);
        Assert.Empty(chat.Messages);
    }

    [Fact]
    public async Task CatalogMode_ReusesThePreviouslyRequestedKindOfMemoryForAnotherCard()
    {
        var first = Card("First graphics card", "FIRST", ("Відеопам’ять", "12 ГБ"));
        var second = Card("Second graphics card", "SECOND", ("Відеопам’ять", "8 ГБ"));
        var history = new FakeConversationRepository();
        history.History.Add(Turn("user", "Знайди 2 відеокарти."));
        history.History.Add(Turn("assistant", "Ось дві відеокарти.") with
        {
            Products = [new(first.Id, first.Name), new(second.Id, second.Name)]
        });
        history.History.Add(Turn("user", "Скільки відеопам’яті у другої?"));
        history.History.Add(Turn("assistant", "Відеопам’ять — 8 ГБ.") with { Products = [new(second.Id, second.Name)] });
        history.History.Add(Turn("user", "А скільки пам’яті в останньої?"));
        history.History.Add(Turn("assistant", "Відеопам’ять — 8 ГБ.") with { Products = [new(second.Id, second.Name)] });
        var chat = new FakeChatClient("No generation needed.");
        var search = new FakeSearchService([]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, second])), history, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "А який обсяг пам’яті в першої?");

        Assert.Equal(first.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("Відеопам’ять — 12 ГБ", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("Вкажи тільки відмінності", false)]
    [InlineData("Покажи лише різницю між ними.", true)]
    [InlineData("А без спільних характеристик?", false)]
    [InlineData("Можна лише відмінності?", false)]
    [InlineData("А можеш вказати лише відмінності?", false)]
    public async Task CatalogMode_ComparisonRevisionListsOnlyConfirmedDifferences(string question, bool afterOldFailure)
    {
        var first = Card("ASUS TUF A15 · 16 ГБ / 512 ГБ", "LAP-1", ("Відеокарта", "NVIDIA RTX 3050"),
            ("Оперативна пам’ять", "16 ГБ"), ("Вага", "2,3 кг"), ("Матриця", "IPS"));
        var second = Card("ASUS TUF A15 · 16 ГБ / 1024 ГБ", "LAP-2", ("Відеокарта", "NVIDIA RTX 3050"),
            ("Оперативна пам’ять", "16 ГБ"), ("Вага", "2300 г"));
        var third = Card("HP Victus · 16 ГБ / 512 ГБ", "LAP-3", ("Відеокарта", "NVIDIA RTX 2050"),
            ("Оперативна пам’ять", "16 ГБ"), ("Вага", "2,30 кг"));
        var unrelated = Card("Wireless Headset", "OTHER");
        var repository = new FakeConversationRepository();
        var links = new[] { first, second, third }.Select(p => new AssistantProductLink(p.Id, p.Name)).ToArray();
        repository.History.Add(Turn("user", "Підбери ноутбук до 26к, щоб був з дискретною відеокартою"));
        repository.History.Add(Turn("assistant", "Ось варіанти.") with { Products = links });
        repository.History.Add(Turn("user", "А можеш сказати чим вони відрізняються, щоб я вже з того вибрав"));
        repository.History.Add(Turn("assistant", "Ось порівняння ноутбуків.") with { Products = links });
        if (afterOldFailure)
        {
            repository.History.Add(Turn("user", "Вкажи тільки відмінності"));
            repository.History.Add(Turn("assistant", "Попередніх ноутбуків не знайдено."));
        }
        var chat = new FakeChatClient("No model call needed.");
        var search = new FakeSearchService([Hit(unrelated)]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, second, third, unrelated])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(links, reply.Products);
        Assert.Equal($"- **Відеокарта** — NVIDIA RTX 3050 ({first.Name}, {second.Name}) · NVIDIA RTX 2050 (HP Victus).", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("А чим вони відрізняються?")]
    [InlineData("Вкажи тільки відмінності")]
    public async Task CatalogMode_FollowUpWithoutAShortlistAsksWhichModelsToCompare(string question)
    {
        var unrelated = Card("Wireless Headset", "OTHER");
        var chat = new FakeChatClient("No model call needed.");
        var search = new FakeSearchService([Hit(unrelated)]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([unrelated])), new FakeConversationRepository(),
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Contains("Уточніть, які моделі", reply.Content);
        Assert.Empty(reply.Products);
        Assert.Equal(0, search.Calls);
        Assert.Empty(chat.Messages);
    }

    [Theory]
    [InlineData("""{"answer":"Картка 1 має 24 ГБ відеопам’яті.", "productNumbers":[1,2]}""")]
    [InlineData("""{"answer":"Вибір пропущено.", "productNumbers":[]}""")]
    [InlineData("Помилковий формат відповіді")]
    public async Task CatalogMode_BestOfShortlistShowsOneSelectionWithConfirmedFacts(string modelAnswer)
    {
        var first = Card("Gaming Laptop A", "LAP-A", ("Відеокарта", "NVIDIA RTX 3050"), ("Відеопам’ять", "6 ГБ"));
        var second = Card("Gaming Laptop B", "LAP-B", ("Відеокарта", "NVIDIA RTX 2050"));
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери ноутбуки для ігор."));
        repository.History.Add(Turn("assistant", "Ось дві моделі.") with
        {
            Products = [new(first.Id, first.Name), new(second.Id, second.Name)]
        });
        var chat = new FakeChatClient(modelAnswer);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService([])),
            new FakeCatalog([first, second])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "Який з них найкращий?");

        Assert.Equal(first.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("NVIDIA RTX 3050", reply.Content);
        Assert.Contains("Відеопам’ять — 6 ГБ", reply.Content);
        Assert.DoesNotContain("24 ГБ", reply.Content);
        Assert.DoesNotContain(second.Name, reply.Content);
    }

    [Fact]
    public async Task CatalogMode_BudgetRefinementKeepsTypeAndSpecsAfterAnEmptySearch()
    {
        var correct = Card("SSD with requested specs", "SSD-FIT", ("Місткість", "1000 ГБ"), ("Інтерфейс", "M.2 PCIe 4.0 X4"));
        var tooExpensive = Card("SSD over the revised budget", "SSD-EXP", ("Місткість", "1000 ГБ"), ("Інтерфейс", "M.2 PCIe 4.0 X4"));
        tooExpensive.SetPrice(2800m);
        var smaller = Card("SSD with less capacity", "SSD-SMALL", ("Місткість", "500 ГБ"), ("Інтерфейс", "M.2 PCIe 4.0 X4"));
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери два SSD на 1 ТБ з PCIe 4.0 x4 до 3000 грн."));
        repository.History.Add(Turn("assistant", "Ось два відповідні варіанти.") with
        {
            Products = [new(correct.Id, correct.Name), new(tooExpensive.Id, tooExpensive.Name)]
        });
        repository.History.Add(Turn("user", "А якщо максимум 100 грн?"));
        repository.History.Add(Turn("assistant", "Серед доступних моделей збігів немає."));
        Product[] catalog = [tooExpensive, smaller, correct];
        var chat = new FakeChatClient("The catalog is enough for this refinement.");
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService(catalog.Select(Hit).ToArray())),
                new FakeCatalog(catalog, catalog)), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "А до 2500 грн?");

        Assert.Equal(correct.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("1000 ГБ", reply.Content);
        Assert.Contains("1 із 2", reply.Content);
        Assert.Empty(chat.Messages);
    }

    [Fact]
    public async Task CatalogMode_FocusFollowsCheapestChoiceAndThenReturnsToTheGroup()
    {
        var first = Card("Laptop A", "LAP-A", ("Відеокарта", "NVIDIA RTX 2050"));
        first.SetPrice(2000m);
        var cheaper = Card("Laptop B", "LAP-B", ("Відеокарта", "NVIDIA RTX 3050"));
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери ноутбуки з дискретною відеокартою."));
        var original = new[] { new AssistantProductLink(first.Id, first.Name), new AssistantProductLink(cheaper.Id, cheaper.Name) };
        repository.History.Add(Turn("assistant", "Ось добірка.") with { Products = original });
        var search = new FakeSearchService([]);
        var chat = new FakeChatClient("These follow-ups use the catalog.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([first, cheaper])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });
        var conversation = Guid.NewGuid();

        var choice = await AskAndRecord("А який із них найдешевший?");
        var gpu = await AskAndRecord("Підкажи, будь ласка, яка у нього відеокарта?");
        var price = await AskAndRecord("Скажи ціну.");
        var shortPrice = await AskAndRecord("А коротше?");
        var prices = await AskAndRecord("Покажи їхні ціни.");

        Assert.Equal(cheaper.Id, Assert.Single(choice.Products).ProductId);
        Assert.Equal(cheaper.Id, Assert.Single(gpu.Products).ProductId);
        Assert.Contains("NVIDIA RTX 3050", gpu.Content);
        Assert.Equal(cheaper.Id, Assert.Single(price.Products).ProductId);
        Assert.Contains("1200 грн", shortPrice.Content);
        Assert.Equal(cheaper.Id, Assert.Single(shortPrice.Products).ProductId);
        Assert.Equal(original, prices.Products);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);

        async Task<AssistantReply> AskAndRecord(string question)
        {
            var reply = await service.AskAsync(conversation, question);
            repository.History.Add(Turn("user", question));
            repository.History.Add(Turn("assistant", reply.Content) with { Products = reply.Products });
            return reply;
        }
    }

    [Fact]
    public async Task CatalogMode_CommonAttributesComeFromTheCurrentShortlistAndIncludeItsGraphicsType()
    {
        (string, string)[] common =
        [
            ("Тип графіки", "Інтегрована"), ("Процесор", "AMD Ryzen 5"), ("Оперативна пам’ять", "16 ГБ"),
            ("Тип оперативної пам’яті", "DDR4"), ("Накопичувач", "512 ГБ"), ("Діагональ", "15,6 ″"),
            ("Матриця", "IPS"), ("Роздільна здатність", "1920 × 1080")
        ];
        var earlier = Card("Older laptop", "OLD", ("Тип графіки", "Дискретна"));
        var first = Card("Laptop A", "LAP-A", common);
        var second = Card("Laptop B", "LAP-B", common);
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Підбери ігровий ноутбук."));
        repository.History.Add(Turn("assistant", "Ігровий ноутбук.") with { Products = [new(earlier.Id, earlier.Name)] });
        repository.History.Add(Turn("user", "Тепер підбери два ноутбуки з інтегрованою графікою."));
        repository.History.Add(Turn("assistant", "Ось інші моделі.") with
        {
            Products = [new(first.Id, first.Name), new(second.Id, second.Name)]
        });
        var chat = new FakeChatClient("No generation required.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService([])),
            new FakeCatalog([earlier, first, second])), repository,
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "А що в них спільного?");

        Assert.Equal(new[] { first.Id, second.Id }, reply.Products.Select(product => product.ProductId));
        Assert.All(common, attribute => Assert.Contains($"**{attribute.Item1}** — {attribute.Item2}", reply.Content));
        Assert.Empty(chat.Messages);
    }

    [Theory]
    [InlineData("""{"answer":"Не знайшов варіантів.","productNumbers":[]}""")]
    [InlineData("""{"answer":"Є лише один варіант.","productNumbers":[1]}""")]
    [InlineData("Invalid structured answer")]
    public async Task CatalogMode_DoesNotDiscardVerifiedMatchesWhenTheModelReturnsTooFewCards(string modelAnswer)
    {
        var first = Card("Phone A", "PHONE-A", ("NFC", "Так"), ("5G", "Так"));
        var second = Card("Phone B", "PHONE-B", ("NFC", "Так"), ("5G", "Так"));
        var wrong = Card("Phone C", "PHONE-C", ("NFC", "Так"), ("5G", "Ні"));
        Product[] catalog = [first, wrong, second];
        var service = new AssistantService(new FakeChatClient(modelAnswer),
            new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService(catalog.Select(Hit).ToArray())),
                new FakeCatalog(catalog, catalog)), new FakeConversationRepository(),
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "Підбери два смартфони з NFC та 5G.");

        Assert.Equal(new[] { first.Id, second.Id }, reply.Products.Select(product => product.ProductId));
        Assert.Contains("Варіанти за параметрами, які підтверджує каталог.", reply.Content);
    }

    [Fact]
    public async Task CatalogMode_PinsBothNamedModelsAndChecksComparisonBeforeGeneration()
    {
        var smaller = Card("Lenovo Model ABC12345", "SMALL", ("Вага", "1,2 кг"));
        var larger = Card("ASUS Model DEF67890", "LARGE", ("Вага", "1650 г"));
        var unrelated = Card("Acer Random Laptop", "OTHER", ("Вага", "1 кг"));
        var search = new FakeSearchService([Hit(unrelated), Hit(larger)]);
        var chat = new FakeChatClient("""
            {"answer":"Lenovo Model ABC12345 легший за ASUS Model DEF67890 на 450 г.","productNumbers":[1,99]}
            """);
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([smaller, larger, unrelated])),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine, RetrievalTopK = 2 });

        var reply = await service.AskAsync(Guid.NewGuid(), "Який легший і на скільки, ABC12345 чи DEF67890? А яка гарантія?");

        Assert.IsType<ChatResponseFormatJson>(chat.Options?.ResponseFormat);
        using var evidence = JsonDocument.Parse(chat.Messages[0].Text!.Split("Catalog cards and server-verified evidence:\n", 2)[1]);
        var comparison = Assert.Single(evidence.RootElement.GetProperty("comparisons").EnumerateArray());
        Assert.Equal(450m, comparison.GetProperty("difference").GetDecimal());
        Assert.Equal(smaller.Name, comparison.GetProperty("smaller").GetString());
        Assert.Equal(new[] { smaller.Id, larger.Id }, reply.Products.Select(product => product.ProductId));
        Assert.DoesNotContain(unrelated.Name, chat.Messages[0].Text);
    }

    [Fact]
    public async Task CatalogMode_FindsVerifiedCandidatesOutsideBothRankings()
    {
        var correct = Card("AOC Q25 Model", "FIT", ("Матриця", "IPS Black"), ("Частота оновлення", "120 Гц"));
        var wrong = Card("AOC Q27 Model", "WRONG", ("Матриця", "IPS Black"), ("Частота оновлення", "165 Гц"));
        var unknown = Card("AOC Q29 Model", "UNKNOWN", ("Матриця", "IPS Black"));
        var builder = new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService([Hit(wrong), Hit(unknown)])),
            new FakeCatalog([correct, wrong, unknown], [correct, wrong, unknown]));

        var context = await builder.PrepareAsync("Порадь один монітор IPS Black із частотою 120 Гц.",
            AssistantContextBuilder.CatalogSearchEngine, 5, CancellationToken.None);

        Assert.Equal(correct.Id, Assert.Single(context.Products).ProductId);
        Assert.Contains("Частота оновлення = 120 гц", context.SystemMessage);
        Assert.Equal(1, context.Recommendation?.RequestedCount);
    }

    [Theory]
    [InlineData("Підбери один IPS-монітор від 144 Гц до 5000 гривень.")]
    [InlineData("Підбери один IPS‑монітор від 144 Гц до 5000 гривень.")]
    public async Task CatalogMode_PreservesAHyphenatedMatrixAndOnlyRemovesTheRequestedRefreshLimit(string opening)
    {
        var initial = Card("Fast IPS", "HIGH", ("Матриця", "IPS"), ("Частота оновлення", "144 Гц"));
        initial.SetPrice(5_000m);
        var slower = Card("Affordable IPS", "FIT", ("Матриця", "IPS"), ("Частота оновлення", "60 Гц"));
        slower.SetPrice(3_500m);
        var otherPanel = Card("Fast VA", "VA", ("Матриця", "VA"), ("Частота оновлення", "165 Гц"));
        var expensive = Card("Expensive IPS", "OVER", ("Матриця", "IPS"), ("Частота оновлення", "165 Гц"));
        expensive.SetPrice(5_500m);
        Product[] catalog = [initial, slower, otherPanel, expensive];
        var repository = new FakeConversationRepository();
        var chat = new FakeChatClient("""{"answer":"","productNumbers":[]}""");
        var search = new FakeSearchService([Hit(expensive), Hit(otherPanel), Hit(initial), Hit(slower)]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog(catalog, catalog)),
            repository, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });
        var conversation = Guid.NewGuid();

        var first = await service.AskAsync(conversation, opening);
        repository.History.Add(Turn("user", opening));
        repository.History.Add(Turn("assistant", first.Content) with { Products = first.Products });
        var edited = await service.AskAsync(conversation, "Частота оновлення більше не важлива. До 3800 грн.");

        Assert.Equal(initial.Id, Assert.Single(first.Products).ProductId);
        Assert.Equal(slower.Id, Assert.Single(edited.Products).ProductId);
    }

    [Theory]
    [InlineData("Слот M.2 2280 підтримує лише PCIe. Цей SSD запрацює?", "несумісний")]
    [InlineData("Слот M.2 2242 підтримує SATA. Чи підійде?", "довжина відрізняється")]
    [InlineData("Не знаю, мій слот підтримує SATA чи PCIe. Чи буде сумісний?", "Бракує даних")]
    public void CatalogMode_ChecksSsdProtocolAndSizeWithoutGuessingTheMotherboard(string question, string expected)
    {
        var storage = new AssistantContextProduct(Guid.NewGuid(), "DISK", "Test SSD", null, null, "SSD", "", 1_500m, 1,
            new Dictionary<string, string> { ["Інтерфейс"] = "M.2 SATA", ["Форм-фактор"] = "M.2-2280" });

        var context = AssistantContextBuilder.PrepareSelected(question, [storage]);

        Assert.NotNull(context.CatalogReply);
        Assert.Contains(expected, context.CatalogReply.Content);
        Assert.Equal(storage.ProductId, Assert.Single(context.CatalogReply.Products).ProductId);
    }

    [Theory]
    [InlineData("Порадь найпотужніший ноутбук до 80000 грн.", "GRAPHICS")]
    [InlineData("Порадь найкращий ноутбук до 80 000", "GRAPHICS")]
    [InlineData("Порадь найкращий ноутбук у межах 80 000 грн.", "GRAPHICS")]
    [InlineData("Який ноутбук до 80000 грн. має найпотужніший процесор?", "CPU")]
    [InlineData("Який ноутбук найкращий для ігор до 80000 грн.?", "GRAPHICS")]
    public async Task CatalogMode_RanksComponentsAcrossTheBudgetAndStockFilteredCatalog(string question, string expected)
    {
        var gpuWinner = Card("Stronger graphics", "GRAPHICS", ("Відеокарта", "NVIDIA GeForce RTX 5080 Laptop GPU"),
            ("Відеопам’ять", "16 ГБ"), ("Процесор", "Intel Core i9-14900HX"), ("Оперативна пам’ять", "16 ГБ"), ("Тип графіки", "Дискретна"));
        gpuWinner.SetPrice(70_000m);
        var cpuWinner = Card("Stronger processor", "CPU", ("Відеокарта", "NVIDIA RTX 4070"), ("Процесор", "Intel Core Ultra 9 275HX"),
            ("Оперативна пам’ять", "32 ГБ"), ("Тип графіки", "Дискретна"));
        cpuWinner.SetPrice(75_000m);
        var tooExpensive = Card("Beyond budget", "EXPENSIVE", ("Відеокарта", "NVIDIA RTX 5090"), ("Процесор", "Intel Core Ultra 9 285HX"));
        tooExpensive.SetPrice(90_000m);
        var unavailable = Card("Unavailable", "UNAVAILABLE", ("Відеокарта", "NVIDIA RTX 5090"), ("Процесор", "Intel Core Ultra 9 285HX"));
        unavailable.SetStockQuantity(0);
        var integrated = Card("Integrated with more memory", "INT", ("Відеокарта", "Intel UHD Graphics"),
            ("Процесор", "Intel Core i5-13420H"), ("Оперативна пам’ять", "64 ГБ"));
        var search = new FakeSearchService([Hit(integrated)]);
        var chat = new FakeChatClient("No generation needed.");
        Product[] catalog = [integrated, unavailable, tooExpensive, cpuWinner, gpuWinner];
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog(catalog, catalog)), new FakeConversationRepository(),
            new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine, RetrievalTopK = 1 });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(catalog.Single(card => card.Sku == expected).Id, Assert.Single(reply.Products).ProductId);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_CanRankAnOlderMobileGpuAboveANewerOne()
    {
        var older = Card("Older high-end GPU", "RTX4080", ("Відеокарта", "NVIDIA RTX 4080"), ("Тип графіки", "Дискретна"));
        var newer = Card("Newer midrange GPU", "RTX5070TI", ("Відеокарта", "NVIDIA RTX 5070 Ti"), ("Тип графіки", "Дискретна"));
        var unknown = Card("Unknown GPU", "FUTURE", ("Відеокарта", "NVIDIA RTX 9090"), ("Тип графіки", "Дискретна"));
        Product[] catalog = [unknown, newer, older];
        var search = new FakeSearchService([Hit(unknown), Hit(newer)]);
        var builder = new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog(catalog, catalog));

        var context = await builder.PrepareAsync("Підбери два найпотужніші ноутбуки для ігор.",
            AssistantContextBuilder.CatalogSearchEngine, 5, CancellationToken.None);

        Assert.Equal(new[] { older.Id, newer.Id }, context.CatalogReply?.Products.Select(product => product.ProductId));
        Assert.Contains("Для частини карток", context.CatalogReply!.Content);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_KeepsTheBudgetWhenTheBuyerChecksAndRestatesTheRanking()
    {
        var balanced = Card("Discrete graphics", "DISCRETE",
            ("Відеокарта", "NVIDIA RTX 3050"), ("Процесор", "AMD Ryzen 5 7535HS"), ("Оперативна пам’ять", "16 ГБ"));
        balanced.SetPrice(19_499);
        var processor = Card("Faster processor", "PROCESSOR",
            ("Відеокарта", "Intel UHD Graphics"), ("Процесор", "Intel Core I7 13620H"), ("Оперативна пам’ять", "16 ГБ"));
        processor.SetPrice(19_699);
        var inexpensive = Card("Entry-level", "ENTRY",
            ("Відеокарта", "Intel UHD Graphics"), ("Процесор", "Intel Core I3 1215U"), ("Оперативна пам’ять", "8 ГБ"));
        inexpensive.SetPrice(11_999);
        var overBudget = Card("Beyond budget", "EXPENSIVE",
            ("Відеокарта", "NVIDIA RTX 5090"), ("Процесор", "Intel Core Ultra 9 285HX"));
        overBudget.SetPrice(20_001);
        Product[] products = [inexpensive, processor, overBudget, balanced];
        var history = new FakeConversationRepository();
        var search = new FakeSearchService([Hit(inexpensive)]);
        var chat = new FakeChatClient("No generation needed.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog(products, products)), history, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });
        var conversation = Guid.NewGuid();
        var expected = new[] { balanced.Id, processor.Id, inexpensive.Id };

        foreach (var question in new[] { "Порадь найкращі ноутбуки до 20000", "Це ти топ зробив?", "Мені потрібні найкращі в цій межі." })
        {
            var reply = await service.AskAsync(conversation, question);
            Assert.Equal(expected, reply.Products.Select(product => product.ProductId));
            Assert.Contains("Бюджет до 20000 грн", reply.Content);
            Assert.Contains("Додаткові варіанти за багатоядерною продуктивністю процесора", reply.Content);
            history.History.Add(Turn("user", question));
            history.History.Add(Turn("assistant", reply.Content) with { Products = reply.Products });
        }

        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_CheaperAlternativeUsesTheLatestCardAndKeepsTheOriginalRequirements()
    {
        static Product Laptop(string name, decimal price, string gpu, string ram)
        {
            var product = Card(name, name, ("Відеокарта", gpu), ("Процесор", "Intel Core Ultra 9 275HX"),
                ("Оперативна пам’ять", ram), ("Відеопам’ять", "16 ГБ"), ("Тип графіки", "Дискретна"));
            product.SetPrice(price);
            return product;
        }
        var anchor = Laptop("Initial laptop", 90_000m, "NVIDIA RTX 5090", "32 ГБ");
        var acceptable = Laptop("Similar laptop", 87_000m, "NVIDIA RTX 5080", "32 ГБ");
        var tooLittleRam = Laptop("Less memory", 83_000m, "NVIDIA RTX 5090", "16 ГБ");
        var samePrice = Laptop("Same price", 90_000m, "NVIDIA RTX 5090", "32 ГБ");
        var sold = Laptop("Sold out", 82_000m, "NVIDIA RTX 5090", "32 ГБ");
        sold.SetStockQuantity(0);
        var slower = Laptop("Much slower", 42_000m, "NVIDIA RTX 4050", "32 ГБ");
        Product[] catalog = [anchor, acceptable, tooLittleRam, samePrice, sold, slower];
        var repository = new FakeConversationRepository();
        repository.History.Add(Turn("user", "Порадь найпотужніший ігровий ноутбук з 32 ГБ оперативної пам’яті."));
        repository.History.Add(Turn("assistant", "Ось ноутбук.") with { Products = [new(anchor.Id, anchor.Name)] });
        repository.History.Add(Turn("user", "А трохи дешевший схожий є?"));
        repository.History.Add(Turn("assistant", "Серед поточних карток товарів варіантів немає."));
        var search = new FakeSearchService([Hit(tooLittleRam)]);
        var chat = new FakeChatClient("No generation needed.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog(catalog, catalog)),
            repository, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine, RetrievalTopK = 1 });
        var conversationId = Guid.NewGuid();

        var reply = await service.AskAsync(conversationId, "А трохи дешевший схожий є?");
        repository.History.Add(Turn("user", "А трохи дешевший схожий є?"));
        repository.History.Add(Turn("assistant", reply.Content) with { Products = reply.Products });
        var fact = await service.AskAsync(conversationId, "Яка у нього відеокарта?");

        Assert.Equal(acceptable.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("дешевше на 3000 грн", reply.Content);
        Assert.Contains("у попередньому — NVIDIA RTX 5090", reply.Content);
        Assert.Equal(acceptable.Id, Assert.Single(fact.Products).ProductId);
        Assert.Contains("NVIDIA RTX 5080", fact.Content);
        Assert.Equal(0, search.Calls);
        Assert.Empty(chat.Messages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CatalogMode_CheaperAlternativeStaysInTheRankingEvenAfterAnOlderWrongReply(bool correctOlderReply)
    {
        var winner = Card("Ranked winner", "WINNER", ("Відеокарта", "NVIDIA RTX 3050"), ("Процесор", "AMD Ryzen 5 7535HS"));
        winner.SetPrice(19_499);
        var cheaper = Card("Ranked alternative", "CHEAPER", ("Процесор", "Intel Core I5 13500H"));
        cheaper.SetPrice(17_099);
        var expensive = Card("Ranked expensive model", "EXPENSIVE", ("Процесор", "Intel Core I7 13620H"));
        expensive.SetPrice(19_699);
        var outsider = Card("Outside the ranking", "OUTSIDE", ("Відеокарта", "NVIDIA RTX 3050"), ("Процесор", "AMD Ryzen 5 7535HS"));
        outsider.SetPrice(14_399);

        var history = new FakeConversationRepository();
        history.History.Add(Turn("user", "Топ-3 ноутбуків до 20000."));
        history.History.Add(Turn("assistant", "Ось рейтинг.") with
        {
            Products = [new(winner.Id, winner.Name), new(cheaper.Id, cheaper.Name), new(expensive.Id, expensive.Name)]
        });
        history.History.Add(Turn("user", "Який з цих найкращий?"));
        history.History.Add(Turn("assistant", winner.Name) with { Products = [new(winner.Id, winner.Name)] });
        var question = "А щось дешевше з цього топу?";
        if (correctOlderReply)
        {
            history.History.Add(Turn("user", question));
            history.History.Add(Turn("assistant", outsider.Name) with { Products = [new(outsider.Id, outsider.Name)] });
            question = "Цей ноутбук не з того топ-3.";
        }

        Product[] products = [winner, cheaper, expensive, outsider];
        var search = new FakeSearchService([Hit(outsider)]);
        var chat = new FakeChatClient("The cheaper choice comes from the existing shortlist.");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog(products, products)),
            history, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(cheaper.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("дешевше на 2400 грн", reply.Content);
        if (correctOlderReply)
            Assert.Contains("Попередня пропозиція була поза добіркою", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("Ця модель була у попередній п’ятірці?", true)]
    [InlineData("Вона входила до початкового рейтингу?", false)]
    public async Task CatalogMode_VerifiesWhetherTheFocusedCardBelongedToTheRanking(string question, bool included)
    {
        var ranked = Enumerable.Range(1, 5).Select(index => Card($"Ranked model {index}", $"RANK-{index}")).ToArray();
        var outsider = Card("Outside the ranking", "OUTSIDE");
        var selected = included ? ranked[0] : outsider;
        var history = new FakeConversationRepository();
        history.History.Add(Turn("user", "Підбери топ-5 ноутбуків."));
        history.History.Add(Turn("assistant", "Ось рейтинг.") with
        {
            Products = ranked.Select(card => new AssistantProductLink(card.Id, card.Name)).ToArray()
        });
        history.History.Add(Turn("user", "Покажи дешевший аналог першого."));
        history.History.Add(Turn("assistant", selected.Name) with { Products = [new(selected.Id, selected.Name)] });
        var chat = new FakeChatClient("Membership uses the saved list.");
        var search = new FakeSearchService([]);
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search),
            new FakeCatalog([.. ranked, outsider])), history, new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(selected.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains(included ? "була в цій добірці" : "поза добіркою", reply.Content);
        Assert.Empty(chat.Messages);
        Assert.Equal(0, search.Calls);
    }

    [Theory]
    [InlineData("Порадь ігрові ноутбуки до 30000 грн. Від 16гб оперативки")]
    [InlineData("Підбери ноутбуки для ігор до 30 000 грн із мінімум 16 ГБ оперативки.")]
    [InlineData("Шукаю геймерський лептоп, від 16 ГБ RAM, до 30к.")]
    public async Task CatalogMode_FindsGamingLaptopsByBudgetAndColloquialRam(string question)
    {
        static Product Laptop(string name, decimal price, string purpose, string graphics, string ram)
        {
            var product = Card(name, name, ("Призначення", purpose), ("Тип графіки", graphics), ("Оперативна пам’ять", ram));
            product.SetPrice(price);
            return product;
        }

        var lowRam = Laptop("Model A", 20_000, "Ігровий", "Дискретна", "8 ГБ");
        var integrated = Laptop("Model B", 22_000, "Ігровий", "Інтегрована", "16 ГБ");
        var overBudget = Laptop("Model C", 31_000, "Ігровий", "Дискретна", "16 ГБ");
        var eligible = Laptop("Model D", 30_000, "Для роботи", "Дискретна", "16 ГБ");
        Product[] ranked = [lowRam, integrated, overBudget];
        var builder = new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService(ranked.Select(Hit).ToArray())),
            new FakeCatalog([.. ranked, eligible], [.. ranked, eligible]));

        var context = await builder.PrepareAsync(question, AssistantContextBuilder.CatalogSearchEngine, 5, CancellationToken.None);

        Assert.Equal(eligible.Id, Assert.Single(context.Products).ProductId);
        Assert.Contains("Ціна <= ", context.SystemMessage);
        Assert.Contains("Оперативна пам’ять >= ", context.SystemMessage);
        Assert.Contains("Тип графіки = Дискретна", context.SystemMessage);
    }

    [Fact]
    public async Task CatalogMode_FiltersIndependentMemoryFieldsAndTheirNumericAlternatives()
    {
        var correct = Card("Phone Correct", "FIT", ("Оперативна пам’ять", "8 ГБ"), ("Вбудована пам’ять", "256 ГБ"));
        var wrongRam = Card("Phone Other RAM", "WRAM", ("Оперативна пам’ять", "12 ГБ"), ("Вбудована пам’ять", "256 ГБ"));
        var alternate = Card("Phone Alternate", "ALT", ("Оперативна пам’ять", "8 ГБ"), ("Вбудована пам’ять", "512 ГБ"));
        var incompatible = Card("Phone Less Storage", "LESS", ("Оперативна пам’ять", "8 ГБ"), ("Вбудована пам’ять", "128 ГБ"));
        Product[] catalog = [correct, wrongRam, alternate, incompatible];
        var builder = new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService(catalog.Select(Hit).ToArray())),
            new FakeCatalog(catalog, catalog));

        var context = await builder.PrepareAsync("Шукаю смартфон із 8 ГБ RAM, 256 ГБ або 512 ГБ вбудованої пам’яті.",
            AssistantContextBuilder.CatalogSearchEngine, 5, CancellationToken.None);

        Assert.Equal(new[] { correct.Id, alternate.Id }, context.Products.Select(product => product.ProductId));
    }

    [Fact]
    public async Task CatalogMode_EnforcesBudgetAlongsidePanelAlternativesAndIgnoresUnverifiedProducts()
    {
        var eligible = Card("Catalog Display 1", "FIT", ("Матриця", "IPS"), ("Частота оновлення", "144 Гц"));
        var tooExpensive = Card("Catalog Display 2", "EXP", ("Матриця", "OLED"), ("Частота оновлення", "144 Гц"));
        tooExpensive.SetPrice(15_000);
        var unknown = Card("Catalog Display 3", "UNK", ("Матриця", "IPS"));
        var search = new FakeSearchService([Hit(tooExpensive), Hit(unknown)]);
        var builder = new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([eligible, tooExpensive, unknown],
            [eligible, tooExpensive, unknown]));

        var context = await builder.PrepareAsync("Знайди монітор IPS або OLED до 10 тис. грн від 144 Гц.",
            AssistantContextBuilder.CatalogSearchEngine, 5, CancellationToken.None);
        Assert.Equal(eligible.Id, Assert.Single(context.Products).ProductId);
        Assert.Equal(5, context.Recommendation?.RequestedCount);

        var noMatch = await builder.PrepareAsync("Знайди монітор IPS або OLED до 10 тис. грн від 360 Гц.",
            AssistantContextBuilder.CatalogSearchEngine, 5, CancellationToken.None);
        Assert.Empty(noMatch.Products);
        Assert.NotNull(noMatch.CatalogReply);
        Assert.Equal(1, search.Calls);
    }

    [Fact]
    public async Task CatalogMode_PinsShortGraphicsCardEditionsForRequestedChip()
    {
        var first = Card("Gigabyte WINDFORCE SFF GeForce RTX 5070 · 12 ГБ", "G5070", ("Довжина", "282 мм"));
        var second = Card("Palit GamingPro GeForce RTX 5070 · 12 ГБ", "P5070", ("Довжина", "332 мм"));
        var otherChip = Card("Palit GamingPro GeForce RTX 4070 · 12 ГБ", "P4070", ("Довжина", "318 мм"));
        var builder = new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService([Hit(otherChip)])),
            new FakeCatalog([first, second, otherChip]));

        var context = await builder.PrepareAsync("Вибери GeForce RTX 5070 до 288 мм із Gigabyte WINDFORCE SFF та Palit GamingPro.",
            AssistantContextBuilder.CatalogSearchEngine, 2, CancellationToken.None);

        Assert.Equal(new[] { first.Id, second.Id }, context.Products.Select(item => item.ProductId));
    }

    [Theory]
    [InlineData("Порадь одні TWS-навушники з ANC і LDAC.", 1, true)]
    [InlineData("Підбери мені 3 моделі навушників.", 3, true)]
    [InlineData("Запропонуй найшвидші дві моделі навушників.", 2, true)]
    [InlineData("Порадь п’ять навушників.", 5, true)]
    [InlineData("Порадь навушники, 3 варіанти.", 3, true)]
    [InlineData("Топ-3 бездротових навушників.", 3, true)]
    [InlineData("Порадь 6 навушників.", 6, true)]
    [InlineData("Порадь навушники з шумоподавом.", 5, false)]
    [InlineData("Порадь навушники, які довго працюють на один заряд.", 5, false)]
    [InlineData("Порадь смартфон з 128 ГБ пам’яті.", 5, false)]
    [InlineData("Покажи 3 ключові характеристики навушників.", 5, false)]
    public async Task CatalogMode_UsesTheRequestedRecommendationCount(string question, int expected, bool explicitCount)
    {
        var cards = Enumerable.Range(1, 8).Select(i => Card($"Test Audio {i}", $"SKU-{i}",
            ("Формат", "TWS"), ("Кодеки", "LDAC, AAC"), ("Активне шумозаглушення (ANC)", "Так"))).ToArray();
        var chat = new FakeChatClient("""
            {"answer":"Виберіть з усіх восьми.", "productNumbers":[99,1,1,2,3,4,5,6,7,8]}
            """);
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService(cards.Select(Hit).ToArray())), new FakeCatalog(cards, cards)),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        using var evidence = JsonDocument.Parse(chat.Messages[0].Text!.Split("Catalog cards and server-verified evidence:\n", 2)[1]);
        var count = evidence.RootElement.GetProperty("recommendationCount");
        Assert.Equal(expected, reply.Products.Count);
        if (explicitCount)
        {
            Assert.Equal(expected, count.GetInt32());
            Assert.DoesNotContain("з усіх восьми", reply.Content);
            Assert.All(reply.Products, product => Assert.Contains(product.Name, reply.Content));
        }
        else
        {
            Assert.Equal(JsonValueKind.Null, count.ValueKind);
        }
    }

    [Fact]
    public async Task CatalogMode_ExplainsShortfallAndDisplaysVerifiedCatalogFacts()
    {
        var first = Card("Acer Valid Display", "FIT", ("Матриця", "IPS"), ("Частота оновлення", "120 Гц"));
        var wrong = Card("Acer Invalid Display", "WRONG", ("Матриця", "IPS"), ("Частота оновлення", "165 Гц"));
        var search = new FakeSearchService([Hit(first), Hit(wrong)]);
        var chat = new FakeChatClient("""{"answer":"Можу порадити обидва.", "productNumbers":[1,2]}""");
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([first, wrong], [first, wrong])),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "Порадь два монітори IPS із частотою 120 Гц.");

        Assert.Equal(first.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("1 із 2", reply.Content);
        Assert.Contains("120 Гц", reply.Content);
        Assert.DoesNotContain(wrong.Name, reply.Content);
    }

    [Fact]
    public async Task CatalogMode_PreservesVerifiedRecommendationsWhenChatProviderFails()
    {
        var first = Card("Acer Valid Display", "FIT", ("Матриця", "IPS"), ("Частота оновлення", "120 Гц"));
        var wrong = Card("Acer Invalid Display", "WRONG", ("Матриця", "IPS"), ("Частота оновлення", "165 Гц"));
        var search = new FakeSearchService([Hit(first), Hit(wrong)]);
        var chat = new FakeChatClient("", new HttpRequestException("Provider temporarily unavailable."));
        var service = new AssistantService(chat, new AssistantContextBuilder(new FakeSearchResolver(search), new FakeCatalog([first, wrong], [first, wrong])),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), "Порадь два монітори IPS із частотою 120 Гц.");

        Assert.NotEmpty(chat.Messages);
        Assert.Equal(first.Id, Assert.Single(reply.Products).ProductId);
        Assert.Contains("1 із 2", reply.Content);
        Assert.DoesNotContain(wrong.Name, reply.Content);
    }

    [Theory]
    [InlineData(null, "Жоден із зазначених товарів")]
    [InlineData("144 Гц", "Заданим умовам відповідають Vivo V70 FE 5G")]
    [InlineData("", "Серед зазначених товарів немає варіанта з підтвердженою відповідністю")]
    public async Task CatalogMode_EvaluatesTheRequestedThresholdOnTheExactConfigurations(string? vivoFrequency, string expected)
    {
        var samsung = Card("Samsung Galaxy F16 5G · 4 ГБ / 128 ГБ", "F16-4", ("Частота оновлення", "90 Гц"));
        var vivo = vivoFrequency == "" ? Card("Vivo V70 FE 5G · 12 ГБ / 256 ГБ", "V70-12")
            : Card("Vivo V70 FE 5G · 12 ГБ / 256 ГБ", "V70-12", ("Частота оновлення", vivoFrequency ?? "120 Гц"));
        var other = Card("Samsung Galaxy F16 5G · 8 ГБ / 128 ГБ", "F16-8", ("Частота оновлення", "165 Гц"));

        var reply = await AskCatalogWithoutModel("Чи підходить хоча б один із Samsung Galaxy F16 5G 4/128 ГБ та Vivo V70 FE 5G 12/256 ГБ під мінімум 144 Гц?",
            samsung, vivo, other);

        Assert.StartsWith(expected, reply.Content);
        Assert.Contains("90 Гц", reply.Content);
        Assert.Contains(vivoFrequency == "" ? "у каталозі не вказано" : vivoFrequency ?? "120 Гц", reply.Content);
        Assert.DoesNotContain("165 Гц", reply.Content);
        Assert.Equal(new[] { samsung.Id, vivo.Id }, reply.Products.Select(link => link.ProductId));
    }

    [Fact]
    public async Task CatalogMode_AnswersDirectionalComparisonAndBothRequestedFields()
    {
        var hp = Card("HP OMEN 27qs G2", "OMEN", ("Частота оновлення", "280 Гц"), ("Матриця", "IPS Black"));
        var asus = Card("ASUS ROG Swift PG32UCDP", "ROG", ("Частота оновлення", "240 Гц"), ("Матриця", "WOLED"));

        var reply = await AskCatalogWithoutModel("У кого частота вища, HP OMEN 27qs G2 чи ASUS ROG Swift PG32UCDP? Назви також типи їхніх матриць.",
            hp, asus);

        Assert.StartsWith(hp.Name, reply.Content);
        Assert.Contains("40 Гц", reply.Content);
        Assert.Contains("280 Гц · Матриця — IPS Black", reply.Content);
        Assert.Contains("240 Гц · Матриця — WOLED", reply.Content);
        Assert.Equal(new[] { hp.Id, asus.Id }, reply.Products.Select(link => link.ProductId));
    }

    [Fact]
    public async Task CatalogMode_RestrictsAStructuredComparisonToTheRequestedFields()
    {
        var nothing = Card("Nothing Phone 4a · 8 ГБ / 128 ГБ", "NP4-128", ("Діагональ", "6,78 ′′"),
            ("Матриця", "AMOLED"), ("Частота оновлення", "120 Гц"), ("NFC", "Ні"));
        var fold = Card("Google Pixel 10 Pro Fold · 16 ГБ / 256 ГБ", "P10-FOLD", ("Діагональ", "8 ′′"),
            ("Матриця", "OLED"), ("Частота оновлення", "120 Гц"), ("NFC", "Так"));

        var reply = await AskCatalogWithoutModel("Порівняй діагональ, матрицю та частоту екрана Nothing Phone 4a 8/128 ГБ і Google Pixel 10 Pro Fold 16/256 ГБ.",
            nothing, fold);

        Assert.Contains("6,78 ′′ · Матриця — AMOLED · Частота оновлення — 120 Гц", reply.Content);
        Assert.Contains("8 ′′ · Матриця — OLED · Частота оновлення — 120 Гц", reply.Content);
        Assert.DoesNotContain("NFC", reply.Content);
        Assert.Equal(new[] { nothing.Id, fold.Id }, reply.Products.Select(link => link.ProductId));
    }

    [Fact]
    public async Task CatalogMode_ConfinesMissingFactToTheNamedVariant()
    {
        var correct = Card("OnePlus 15R · 12 ГБ / 512 ГБ", "ONE-512", ("NFC", "Так"));
        var sibling = Card("OnePlus 15R · 8 ГБ / 256 ГБ", "ONE-256", ("Ступінь захисту", "IP68"));

        var reply = await AskCatalogWithoutModel("Який клас IP зафіксовано в каталозі для OnePlus 15R 12/512 ГБ?", correct, sibling);

        Assert.Contains("Ступінь захисту — у каталозі не вказано", reply.Content);
        Assert.DoesNotContain(sibling.Name, reply.Content);
        Assert.Equal(correct.Id, Assert.Single(reply.Products).ProductId);
    }

    [Fact]
    public async Task CatalogMode_DistinguishesStorageTechnologyFromCapacity()
    {
        var phone = Card("OnePlus 15R · 12 ГБ / 512 ГБ", "ONE-512", ("Вбудована пам’ять", "512 ГБ"),
            ("Тип вбудованої пам’яті", "UFS 4.1"), ("Швидка дротова зарядка", "80 Вт"));

        var reply = await AskCatalogWithoutModel("Який тип вбудованої пам’яті та яка потужність швидкої дротової зарядки в OnePlus 15R 12/512 ГБ?",
            phone);

        Assert.Contains("Тип вбудованої пам’яті — UFS 4.1", reply.Content);
        Assert.Contains("Швидка дротова зарядка — 80 Вт", reply.Content);
        Assert.DoesNotContain("Вбудована пам’ять — 512 ГБ", reply.Content);
    }

    [Fact]
    public async Task CatalogMode_LimitsAChoiceToTheNamedConfigurations()
    {
        var oppo = Card("Oppo A6 5G · 6 ГБ / 128 ГБ", "OP-6", ("NFC", "Так"), ("Вага", "216 г"));
        var iqoo = Card("iQOO Z11 Lite 5G · 4 ГБ / 128 ГБ", "IQ-4", ("NFC", "Ні"));
        var other = Card("iQOO Z11 Lite 5G · 6 ГБ / 128 ГБ", "IQ-6", ("NFC", "Ні"));

        var reply = await AskCatalogWithoutModel("Що підійде з Oppo A6 5G 6/128 ГБ та iQOO Z11 Lite 5G 4/128 ГБ, якщо потрібні NFC і вага до 220 г?",
            oppo, iqoo, other);

        Assert.StartsWith($"Заданим умовам відповідають {oppo.Name}", reply.Content);
        Assert.Contains("216 г", reply.Content);
        Assert.DoesNotContain(other.Name, reply.Content);
        Assert.Equal(new[] { oppo.Id, iqoo.Id }, reply.Products.Select(link => link.ProductId));
    }

    [Fact]
    public async Task CatalogMode_ResolvesTheExplicitAncVariantAcrossLocalizedNames()
    {
        var baseModel = Card("Apple AirPods 4", "AIR-4", ("Активне шумозаглушення (ANC)", "Ні"));
        var anc = Card("Apple AirPods 4 con cancelación activa de ruido", "AIR-4-ANC",
            ("Активне шумозаглушення (ANC)", "Так"), ("Підключення до двох пристроїв", "Ні"));
        var sony = Card("Sony WH-1000XM6", "XM6", ("Активне шумозаглушення (ANC)", "Так"), ("Підключення до двох пристроїв", "Так"));

        var reply = await AskCatalogWithoutModel("Порівняй ANC та одночасне підключення до двох пристроїв у Apple AirPods 4 з активним шумозаглушенням і Sony WH-1000XM6.",
            baseModel, anc, sony);

        Assert.Equal(new[] { anc.Id, sony.Id }, reply.Products.Select(link => link.ProductId));
        Assert.Contains($"{anc.Name}. Активне шумозаглушення (ANC) — Так", reply.Content);
    }

    [Theory]
    [InlineData("Яка матриця й гарантія у AOC Q25 Model?")]
    [InlineData("Яка матриця у AOC Q25 Model та невідомого Other Model X?")]
    public async Task CatalogMode_HandsMixedOrUnresolvedQuestionsToTheModel(string question)
    {
        var monitor = Card("AOC Q25 Model", "MATCH", ("Матриця", "IPS"));
        var chat = new FakeChatClient("""{"answer":"Матриця AOC Q25 Model — IPS.", "productNumbers":[1]}""");
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService([Hit(monitor)])), new FakeCatalog([monitor])),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        await service.AskAsync(Guid.NewGuid(), question);

        Assert.Equal(question, chat.Messages.Last().Text);
    }

    private static async Task<AssistantReply> AskCatalogWithoutModel(string question, params Product[] products)
    {
        var chat = new FakeChatClient("This request should be answered from the catalog.");
        var service = new AssistantService(chat,
            new AssistantContextBuilder(new FakeSearchResolver(new FakeSearchService(products.Select(Hit).ToArray())), new FakeCatalog(products)),
            new FakeConversationRepository(), new AssistantOptions { SearchEngine = AssistantContextBuilder.CatalogSearchEngine });

        var reply = await service.AskAsync(Guid.NewGuid(), question);

        Assert.Empty(chat.Messages);
        return reply;
    }

    private static Product Card(string name, string sku, params (string Name, string Value)[] attributes)
    {
        var product = new Product(name, "Характеристики в картці", 1200m, Guid.NewGuid(), sku, 1);
        product.ReplaceAttributes(attributes);
        return product;
    }

    private static SearchResult Hit(Product product) => new(product.Id, product.Name, product.Description, product.Price,
        product.CategoryId, product.Sku, product.StockQuantity, 0.9);

    private sealed class FakeCatalog(IReadOnlyList<Product> products, IReadOnlyList<Product>? typed = null) : IAssistantCatalog
    {
        public Task<IReadOnlyList<AssistantCatalogIdentity>> FindIdentitiesAsync(string[] terms, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AssistantCatalogIdentity>>(products.Select(product =>
                new AssistantCatalogIdentity(product.Id, product.Sku, product.Name, product.Brand)).ToArray());

        public Task<IReadOnlyList<Product>> GetProductsOfTypeAsync(string typeName, CancellationToken cancellationToken) =>
            Task.FromResult(typed ?? products.Where(product => product.ProductType?.Name == typeName).ToArray());

        public Task<IReadOnlyList<Product>> GetProductsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Product>>(products.Where(product => ids.Contains(product.Id)).ToArray());
    }

    private sealed class FakeSearchService(IReadOnlyList<SearchResult> results) : ISearchService
    {
        public string EngineName => "semantic";
        public int Calls { get; private set; }
        public Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK, SearchFilters? filters, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(results);
        }
    }

    private sealed class FakeSearchResolver(ISearchService service) : ISearchServiceResolver
    {
        public ISearchService? Resolve(string engineName) => engineName == "semantic" ? service : null;
    }

    private static ConversationTurn Turn(string role, string content) =>
        new(Guid.NewGuid(), role, content, DateTimeOffset.UtcNow, []);

    private sealed class FakeConversationRepository : IConversationRepository
    {
        public List<ConversationTurn> History { get; } = [];
        public Task<IReadOnlyList<ConversationTurn>> GetRecentMessagesAsync(Guid conversationId, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ConversationTurn>>(History.TakeLast(count).ToArray());
        public Task<Guid?> FindCurrentAsync(string ownerKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid> OpenAsync(string ownerKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(string ownerKey, Guid conversationId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AssistantExchange?> FindExchangeAsync(Guid conversationId, Guid requestId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> TryStartAsync(Guid conversationId, Guid reservationId, DateTimeOffset until, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ReleaseAsync(Guid conversationId, Guid reservationId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AssistantExchange?> SaveExchangeAsync(Guid conversationId, Guid reservationId, Guid requestId, string userMessage,
            AssistantReply reply, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeChatClient(string responseText, Exception? failure = null) : IChatClient
    {
        public List<ChatMessage> Messages { get; private set; } = [];
        public ChatOptions? Options { get; private set; }
        public ChatClientMetadata Metadata { get; } = new("fake", null, "fake-model");

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Messages = messages.ToList();
            Options = options;
            return failure is null
                ? Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, responseText)))
                : Task.FromException<ChatResponse>(failure);
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => serviceType == typeof(ChatClientMetadata) ? Metadata : null;
        public void Dispose() { }
    }
}
