namespace ShopRag.Infrastructure.Search;

/// <summary>Elasticsearch endpoint and catalog index settings.</summary>
public sealed class ElasticSearchOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Elasticsearch";

    /// <summary>Elasticsearch HTTP or HTTPS endpoint.</summary>
    public string Url { get; set; } = "http://localhost:9200";

    /// <summary>Index used for catalog products.</summary>
    public string IndexName { get; set; } = "shoprag-products";

    /// <summary>Optional username for secured Elasticsearch instances.</summary>
    public string? Username { get; set; }

    /// <summary>Optional password for secured Elasticsearch instances.</summary>
    public string? Password { get; set; }
}
