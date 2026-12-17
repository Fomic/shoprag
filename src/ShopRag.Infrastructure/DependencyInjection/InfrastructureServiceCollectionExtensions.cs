using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using Pgvector.EntityFrameworkCore;
using ShopRag.Infrastructure.Persistence;
using ShopRag.Application.Store;
using ShopRag.Application.Reviews;
using ShopRag.Application.Accounts;
using ShopRag.Application.Search;
using ShopRag.Infrastructure.Search;
using ShopRag.Application.Assistant;
using ShopRag.Infrastructure.Assistant;
using ShopRag.Infrastructure.Accounts;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Google.GenAI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport;

namespace ShopRag.Infrastructure.DependencyInjection;

/// <summary>Registers store persistence services.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>Registers <see cref="ShopDbContext"/> with the configured PostgreSQL connection string.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddDbContext<ShopDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));
        services.AddScoped<IStoreRepository, EfStoreRepository>();
        services.AddScoped<IProductReviewRepository, EfProductReviewRepository>();
        services.AddScoped<IProductReviewService, ProductReviewService>();
        services.AddScoped<IConversationRepository, EfConversationRepository>();
        services.AddScoped<IAssistantCatalog, EfAssistantCatalog>();
        services.AddScoped<AssistantContextBuilder>();
        services.AddScoped<IAccountService, EfAccountService>();
        services.AddScoped<IPasswordHasher<CustomerAccount>, PasswordHasher<CustomerAccount>>();
        return services;
    }

    /// <summary>Registers the assistant, conversation repository, and configured chat provider.</summary>
    public static IServiceCollection AddAssistantServices(this IServiceCollection services, IConfiguration configuration, bool enableProviderSwitch = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        IConfiguration Settings(IServiceProvider sp) => sp.GetService<IConfiguration>() ?? configuration;
        services.AddSingleton(sp =>
        {
            var settings = Settings(sp);
            var section = settings.GetSection(AssistantOptions.SectionName);
            return new AssistantOptions
            {
                RetrievalTopK = ReadInt(section[nameof(AssistantOptions.RetrievalTopK)], 5),
                HistoryMessageCount = ReadInt(section[nameof(AssistantOptions.HistoryMessageCount)], 10),
                HistoryUtf8ByteLimit = ReadInt(section[nameof(AssistantOptions.HistoryUtf8ByteLimit)], 8000),
                MaxOutputTokens = ReadMaxOutputTokens(settings) ?? AssistantProviderSwitch.DefaultMaxOutputTokens(GetProvider(settings)),
                SearchEngine = section[nameof(AssistantOptions.SearchEngine)] ?? "semantic"
            };
        });
        services.AddScoped<IAssistantService, AssistantService>();

        services.AddSingleton(sp =>
        {
            var settings = Settings(sp);
            return new AssistantProviderSwitch(enableProviderSwitch, GetProvider(settings),
                !string.IsNullOrWhiteSpace(settings["Llm:Gemini:ApiKey"]));
        });
        if (enableProviderSwitch)
        {
            services.AddKeyedSingleton<IChatClient>(AssistantProviderSwitch.Ollama, (sp, _) => CreateOllamaChatClient(Settings(sp)));
            services.AddKeyedSingleton<IChatClient>(AssistantProviderSwitch.Gemini, (sp, _) => CreateGeminiChatClient(Settings(sp)));
            services.AddSingleton<IChatClient>(sp => new SwitchableAssistantChatClient(
                sp.GetRequiredService<AssistantProviderSwitch>(), sp, ReadMaxOutputTokens(Settings(sp))));
        }
        else
        {
            services.AddSingleton<IChatClient>(sp =>
            {
                var settings = Settings(sp);
                return GetProvider(settings) == AssistantProviderSwitch.Gemini
                    ? CreateGeminiChatClient(settings)
                    : CreateOllamaChatClient(settings);
            });
        }
        return services;
    }

    private static string GetProvider(IConfiguration configuration) => (configuration["Llm:Provider"] ?? AssistantProviderSwitch.Ollama).ToLowerInvariant() switch
    {
        "ollama" => AssistantProviderSwitch.Ollama,
        "gemini" => AssistantProviderSwitch.Gemini,
        _ => throw new InvalidOperationException("Llm:Provider must be either Ollama or Gemini.")
    };

    private static int? ReadMaxOutputTokens(IConfiguration configuration) =>
        int.TryParse(configuration[$"{AssistantOptions.SectionName}:{nameof(AssistantOptions.MaxOutputTokens)}"], out var limit) ? limit : null;

    private static IChatClient CreateOllamaChatClient(IConfiguration configuration) => new OllamaAssistantChatClient(new OllamaApiClient(
        configuration["Llm:Ollama:Endpoint"] ?? "http://localhost:11434",
        configuration["Llm:Ollama:Model"] ?? "qwen3.5:9b-q4_K_M"),
        ReadInt(configuration["Llm:Ollama:Context"], 8192), ReadInt(configuration["Llm:Ollama:Batch"], 64),
        bool.TryParse(configuration["Llm:Ollama:Think"], out var think) && think);

    private static IChatClient CreateGeminiChatClient(IConfiguration configuration)
    {
        var apiKey = configuration["Llm:Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Llm:Gemini:ApiKey must be configured when Llm:Provider is Gemini.");
        var model = configuration["Llm:Gemini:Model"] ?? "gemini-3.8-flash";
        return new Client(apiKey: apiKey).AsIChatClient(model);
    }

    /// <summary>Registers semantic and BM25 search services with their configured backends.</summary>
    public static IServiceCollection AddSearchServices(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(OnnxEmbeddingOptions.SectionName);
        services.AddSingleton(Options.Create(new OnnxEmbeddingOptions
        {
            ModelPath = ResolveEmbeddingPath(section[nameof(OnnxEmbeddingOptions.ModelPath)] ?? "models/multilingual-e5-large-quantized.onnx"),
            TokenizerPath = ResolveEmbeddingPath(section[nameof(OnnxEmbeddingOptions.TokenizerPath)] ?? "models/sentencepiece.bpe.model"),
            TokenizerType = section[nameof(OnnxEmbeddingOptions.TokenizerType)] ?? "SentencePiece",
            Dimensions = ReadInt(section[nameof(OnnxEmbeddingOptions.Dimensions)], 1024),
            MaxSequenceLength = ReadInt(section[nameof(OnnxEmbeddingOptions.MaxSequenceLength)], 512),
            BatchSize = ReadInt(section[nameof(OnnxEmbeddingOptions.BatchSize)], 16)
        }));
        services.AddSingleton<IEmbeddingService, OnnxEmbeddingService>();
        services.AddScoped<PgVectorSearchService>();
        services.AddScoped<ProductEmbeddingIndexer>();
        services.AddScoped<IProductEmbeddingIndexer>(provider => provider.GetRequiredService<ProductEmbeddingIndexer>());

        var elasticSection = configuration.GetSection(ElasticSearchOptions.SectionName);
        var elasticOptions = new ElasticSearchOptions
        {
            Url = elasticSection[nameof(ElasticSearchOptions.Url)] ?? "http://localhost:9200",
            IndexName = elasticSection[nameof(ElasticSearchOptions.IndexName)] ?? "shoprag-products",
            Username = elasticSection[nameof(ElasticSearchOptions.Username)],
            Password = elasticSection[nameof(ElasticSearchOptions.Password)]
        };
        services.AddSingleton(Options.Create(elasticOptions));
        var clientSettings = new ElasticsearchClientSettings(new Uri(elasticOptions.Url));
        if (!string.IsNullOrWhiteSpace(elasticOptions.Username) && elasticOptions.Password is not null)
            clientSettings = clientSettings.Authentication(new BasicAuthentication(elasticOptions.Username, elasticOptions.Password));
        services.AddSingleton(new ElasticsearchClient(clientSettings));
        services.AddScoped<ElasticSearchService>();
        services.AddScoped<IElasticProductIndexer>(provider => provider.GetRequiredService<ElasticSearchService>());
        services.AddScoped<ISearchServiceResolver, SearchServiceResolver>();
        return services;
    }

    private static int ReadInt(string? value, int fallback) => int.TryParse(value, out var parsed) ? parsed : fallback;

    private static string ResolveEmbeddingPath(string path)
    {
        if (Path.IsPathRooted(path)) return path;

        var currentDirectoryPath = Path.GetFullPath(path, Environment.CurrentDirectory);
        if (File.Exists(currentDirectoryPath)) return currentDirectoryPath;

        for (DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.GetFullPath(path, directory.FullName);
            if (File.Exists(candidate)) return candidate;
        }

        return currentDirectoryPath;
    }
}
