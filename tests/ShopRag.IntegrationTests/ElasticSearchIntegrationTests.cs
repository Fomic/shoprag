using Elastic.Clients.Elasticsearch;
using Elastic.Transport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector.EntityFrameworkCore;
using ShopRag.Application.Search;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;
using ShopRag.Infrastructure.Search;
using Testcontainers.Elasticsearch;
using Testcontainers.PostgreSql;

namespace ShopRag.IntegrationTests;

public sealed class ElasticSearchIntegrationTests : IAsyncLifetime
{
    private const string ElasticsearchPassword = "shoprag-test-password";
    private readonly ElasticsearchContainer _elasticsearch = new ElasticsearchBuilder("docker.elastic.co/elasticsearch/elasticsearch:8.17.0")
        .WithPassword(ElasticsearchPassword)
        .Build();
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("pgvector/pgvector:pg16")
        .WithDatabase("shoprag_elastic_tests")
        .WithUsername("shoprag")
        .WithPassword("shoprag-test-password")
        .Build();
    private ShopDbContext _dbContext = null!;
    private ElasticsearchClient _client = null!;
    private System.Security.Cryptography.X509Certificates.X509Certificate2? _certificate;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_elasticsearch.StartAsync(), _postgres.StartAsync());
        _certificate = await _elasticsearch.GetCertificateAsync();
        var clientSettings = new ElasticsearchClientSettings(new Uri(_elasticsearch.GetConnectionString()))
            .ServerCertificateValidationCallback(CertificateValidations.AuthorityIsRoot(_certificate));
        _client = new ElasticsearchClient(clientSettings);

        var dbOptions = new DbContextOptionsBuilder<ShopDbContext>()
            .UseNpgsql(_postgres.GetConnectionString(), postgres => postgres.UseVector())
            .Options;
        _dbContext = new ShopDbContext(dbOptions);
        await _dbContext.Database.MigrateAsync();

        var shoesCategory = new Category("Shoes");
        var clothingCategory = new Category("Clothing");
        var shoes = new Product("Легкі бігові кросівки", "Зручне взуття для щоденних тренувань", 3200m,
            shoesCategory.Id, "SHOE-" + Guid.NewGuid().ToString("N"), 7);
        shoes.ReplaceAttributes([("Мембрана", "Gore-Tex")]);
        _dbContext.AddRange(
            shoesCategory,
            clothingCategory,
            shoes,
            new Product("Спортивні кросівки", "Міцна підошва для бігу", 4800m, shoesCategory.Id, "RUN-" + Guid.NewGuid().ToString("N"), 5),
            new Product("Куртка для бігу", "Легка вітрозахисна куртка", 2800m, clothingCategory.Id, "JACKET-" + Guid.NewGuid().ToString("N"), 3));
        await _dbContext.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        _dbContext?.Dispose();
        _certificate?.Dispose();
        await _elasticsearch.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ReindexAndSearch_RanksUkrainianNameAndAppliesFilters()
    {
        var service = new ElasticSearchService(_client, _dbContext,
            Options.Create(new ElasticSearchOptions { IndexName = "shoprag-test-" + Guid.NewGuid().ToString("N") }));

        var indexed = await service.ReindexAllAsync(CancellationToken.None);
        var results = await service.SearchAsync("бігові кросівки", 10, null, CancellationToken.None);
        var filteredResults = await service.SearchAsync("кросівки", 10,
            new SearchFilters(MinPrice: 3000m, MaxPrice: 3500m), CancellationToken.None);
        var attributeResults = await service.SearchAsync("Gore-Tex", 10, null, CancellationToken.None);

        Assert.Equal(3, indexed);
        Assert.NotEmpty(results);
        Assert.Equal("Легкі бігові кросівки", results[0].Name);
        var filtered = Assert.Single(filteredResults);
        Assert.Equal("Легкі бігові кросівки", filtered.Name);
        Assert.Equal(filtered.ProductId, Assert.Single(attributeResults).ProductId);
        Assert.True(filtered.Score > 0);
    }
}
