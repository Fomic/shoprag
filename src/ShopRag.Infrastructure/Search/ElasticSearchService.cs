using System.Net;
using System.Text.Json;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShopRag.Application.Search;
using ShopRag.Infrastructure.Persistence;
using HttpMethod = Elastic.Transport.HttpMethod;

namespace ShopRag.Infrastructure.Search;

/// <summary>Provides BM25 catalog search and full Elasticsearch index rebuilds.</summary>
public sealed class ElasticSearchService(
    ElasticsearchClient client,
    ShopDbContext dbContext,
    IOptions<ElasticSearchOptions> options) : ISearchService, IElasticProductIndexer
{
    private const int BatchSize = 250;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _indexName = ValidateIndexName(options.Value.IndexName);

    /// <inheritdoc />
    public string EngineName => "bm25";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK, SearchFilters? filters, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (topK is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(topK), "topK must be between 1 and 100.");
        if (filters?.MinPrice is not null && filters.MaxPrice is not null && filters.MinPrice > filters.MaxPrice)
            throw new ArgumentException("Minimum price cannot exceed maximum price.", nameof(filters));

        await EnsureIndexAsync(cancellationToken);
        var filterQueries = new List<object>();
        if (filters?.CategoryId is Guid categoryId)
            filterQueries.Add(new Dictionary<string, object> { ["term"] = new Dictionary<string, object> { ["categoryId"] = categoryId } });
        if (filters?.ProductTypeId is Guid productTypeId)
            filterQueries.Add(new Dictionary<string, object> { ["term"] = new Dictionary<string, object> { ["productTypeId"] = productTypeId } });
        if (!string.IsNullOrWhiteSpace(filters?.Brand))
            filterQueries.Add(new Dictionary<string, object> { ["term"] = new Dictionary<string, object> { ["brand"] = filters.Brand } });
        var requestBody = new Dictionary<string, object>
        {
            ["size"] = 100,
            ["_source"] = new[] { "id" },
            ["query"] = new Dictionary<string, object>
            {
                ["bool"] = new Dictionary<string, object>
                {
                    ["must"] = new Dictionary<string, object>
                    {
                        ["multi_match"] = new Dictionary<string, object>
                        {
                            ["query"] = query,
                            ["fields"] = new[] { "name^3", "catalogText", "description" },
                            ["type"] = "best_fields",
                            ["operator"] = "or"
                        }
                    },
                    ["filter"] = filterQueries
                }
            }
        };
        // Text relevance comes from Elasticsearch; prices and stock come from the live catalog.
        // Page candidates so a scheduled/expired price never filters out a valid result using stale index prices.
        var now = DateTimeOffset.UtcNow;
        var results = new List<SearchResult>();
        for (var offset = 0; offset < 10000 && results.Count < topK; offset += 100)
        {
            requestBody["from"] = offset;
            var response = await SendAsync(HttpMethod.POST, $"/{_indexName}/_search", JsonSerializer.Serialize(requestBody, JsonOptions), cancellationToken);
            using var document = JsonDocument.Parse(response.Body);
            var hits = document.RootElement.GetProperty("hits").GetProperty("hits");
            var candidates = hits.EnumerateArray().Select(hit => (
                Id: hit.GetProperty("_source").GetProperty("id").GetGuid(), Score: hit.GetProperty("_score").GetDouble())).ToArray();
            var ids = candidates.Select(item => item.Id).ToArray();
            var current = await dbContext.Products.AsNoTracking().Include(product => product.ProductType)
                .Where(product => ids.Contains(product.Id)).WherePriceBetween(filters?.MinPrice, filters?.MaxPrice, now)
                .ToDictionaryAsync(product => product.Id, cancellationToken);
            foreach (var candidate in candidates)
            {
                if (!current.TryGetValue(candidate.Id, out var product)) continue;
                results.Add(new SearchResult(product.Id, product.Name, product.Description, product.PriceAt(now), product.CategoryId,
                    product.Sku, product.StockQuantity, candidate.Score, product.ProductTypeId, product.ProductType?.Name, product.Brand, product.ImageUrl, product.OriginalPriceAt(now), product.IsFeatured));
                if (results.Count == topK) break;
            }
            if (candidates.Length < 100) break;
        }
        return results;
    }

    /// <inheritdoc />
    public async Task<int> ReindexAllAsync(CancellationToken cancellationToken)
    {
        await DeleteIndexIfExistsAsync(cancellationToken);
        await CreateIndexAsync(cancellationToken);
        return await IndexCatalogAsync(cancellationToken);
    }

    public async Task<int> UpsertCatalogAsync(CancellationToken cancellationToken)
    {
        await EnsureIndexAsync(cancellationToken);
        return await IndexCatalogAsync(cancellationToken);
    }

    private async Task<int> IndexCatalogAsync(CancellationToken cancellationToken)
    {
        var offset = 0;
        var total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var products = await dbContext.Products.AsNoTracking()
                .Include(product => product.Category)
                .Include(product => product.ProductType)
                .Include(product => product.Attributes)
                .OrderBy(product => product.Id)
                .Skip(offset).Take(BatchSize).ToListAsync(cancellationToken);
            if (products.Count == 0) break;

            var lines = new List<string>(products.Count * 2);
            foreach (var product in products)
            {
                var document = new ElasticProductDocument
                {
                    Id = product.Id,
                    Name = product.Name,
                    Description = product.Description,
                    CatalogText = CatalogSearchText.FromProduct(product),
                    Price = product.Price,
                    OriginalPrice = product.OriginalPrice,
                    IsFeatured = product.IsFeatured,
                    CategoryId = product.CategoryId,
                    ProductTypeId = product.ProductTypeId,
                    ProductTypeName = product.ProductType == null ? null : product.ProductType.Name,
                    Brand = product.Brand,
                    ImageUrl = product.ImageUrl,
                    Sku = product.Sku,
                    StockQuantity = product.StockQuantity
                };
                lines.Add(JsonSerializer.Serialize(new { index = new { _id = product.Id } }, JsonOptions));
                lines.Add(JsonSerializer.Serialize(document, JsonOptions));
            }
            var bulkBody = string.Join('\n', lines) + "\n";
            var bulkResponse = await SendAsync(HttpMethod.POST, $"/{_indexName}/_bulk", bulkBody, cancellationToken,
                "application/vnd.elasticsearch+x-ndjson; compatible-with=8");
            using (var bulkDocument = JsonDocument.Parse(bulkResponse.Body))
            {
                if (bulkDocument.RootElement.TryGetProperty("errors", out var hasErrors) && hasErrors.GetBoolean())
                    throw new InvalidOperationException("Elasticsearch reported errors while bulk indexing products.");
            }

            total += products.Count;
            offset += products.Count;
        }

        await SendAsync(HttpMethod.POST, $"/{_indexName}/_refresh", null, cancellationToken);
        return total;
    }

    private async Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        var exists = await SendAsync(HttpMethod.HEAD, $"/{_indexName}", null, cancellationToken, allowNotFound: true);
        if (exists.ApiCallDetails.HttpStatusCode == (int)HttpStatusCode.NotFound)
            await CreateIndexAsync(cancellationToken);
    }

    private async Task DeleteIndexIfExistsAsync(CancellationToken cancellationToken)
    {
        var exists = await SendAsync(HttpMethod.HEAD, $"/{_indexName}", null, cancellationToken, allowNotFound: true);
        if (exists.ApiCallDetails.HttpStatusCode == (int)HttpStatusCode.OK)
            await SendAsync(HttpMethod.DELETE, $"/{_indexName}", null, cancellationToken);
    }

    private async Task CreateIndexAsync(CancellationToken cancellationToken)
    {
        var mapping = """
            {
              "settings": {
                "analysis": {
                  "filter": {
                    "ukrainian_stop": {
                      "type": "stop",
                      "stopwords": ["і", "й", "та", "або", "але", "в", "у", "на", "до", "з", "із", "зі", "за", "для", "про", "це", "цей", "ця", "ці", "як", "що", "не", "від", "по"]
                    }
                  },
                  "analyzer": {
                    "ukrainian_catalog": {
                      "type": "custom",
                      "char_filter": ["html_strip"],
                      "tokenizer": "standard",
                      "filter": ["lowercase", "asciifolding", "ukrainian_stop"]
                    }
                  }
                }
              },
              "mappings": {
                "properties": {
                  "id": {"type": "keyword"},
                  "name": {"type": "text", "analyzer": "ukrainian_catalog"},
                  "description": {"type": "text", "analyzer": "ukrainian_catalog"},
                  "catalogText": {"type": "text", "analyzer": "ukrainian_catalog"},
                  "price": {"type": "scaled_float", "scaling_factor": 100},
                  "categoryId": {"type": "keyword"},
                  "productTypeId": {"type": "keyword"},
                  "brand": {"type": "keyword"},
                  "sku": {"type": "keyword"},
                  "stockQuantity": {"type": "integer"}
                }
              }
            }
            """;
        await SendAsync(HttpMethod.PUT, $"/{_indexName}", mapping, cancellationToken);
    }

    private async Task<StringResponse> SendAsync(HttpMethod method, string path, string? body,
        CancellationToken cancellationToken, string contentType = "application/vnd.elasticsearch+json; compatible-with=8", bool allowNotFound = false)
    {
        var response = body is null
            ? await client.Transport.RequestAsync<StringResponse>(method, path, cancellationToken)
            : await client.Transport.RequestAsync<StringResponse>(method, path,
                PostData.String(body), new RequestConfiguration { ContentType = contentType }, cancellationToken);
        var statusCode = response.ApiCallDetails.HttpStatusCode;
        if (statusCode is null || (statusCode < 200 || statusCode >= 300) && !(allowNotFound && statusCode == (int)HttpStatusCode.NotFound))
            throw new SearchBackendUnavailableException($"Elasticsearch {method.GetStringValue()} {path} failed with HTTP {statusCode}: {response.Body}");
        return response;
    }

    private static string ValidateIndexName(string indexName)
    {
        if (string.IsNullOrWhiteSpace(indexName) || indexName.Any(character => char.IsUpper(character) || char.IsWhiteSpace(character)))
            throw new InvalidOperationException("Elasticsearch:IndexName must be a non-empty lowercase index name.");
        return indexName;
    }

    private sealed class ElasticProductDocument
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public string CatalogText { get; init; } = string.Empty;
        public decimal Price { get; init; }
        public decimal? OriginalPrice { get; init; }
        public bool IsFeatured { get; init; }
        public Guid CategoryId { get; init; }
        public Guid? ProductTypeId { get; init; }
        public string? ProductTypeName { get; init; }
        public string? Brand { get; init; }
        public string? ImageUrl { get; init; }
        public string Sku { get; init; } = string.Empty;
        public int StockQuantity { get; init; }
    }
}
