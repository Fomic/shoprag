using System.Security.Cryptography;
using System.Text;
using ShopRag.Application.Search;

namespace ShopRag.IntegrationTests.Fakes;

/// <summary>Fast deterministic feature-hash embeddings for pgvector integration tests.</summary>
internal sealed class FakeEmbeddingService : IEmbeddingService
{
    public Task<float[]> EmbedAsync(string text, EmbeddingInputType inputType, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateVector(text));
    }

    public Task<IReadOnlyList<float[]>> EmbedBatchAsync(IReadOnlyList<string> texts, EmbeddingInputType inputType, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(CreateVector).ToArray());
    }

    private static float[] CreateVector(string text)
    {
        var vector = new float[1024];
        var normalized = text.Trim();
        if (normalized.StartsWith("query: ", StringComparison.OrdinalIgnoreCase)) normalized = normalized[7..];
        if (normalized.StartsWith("passage: ", StringComparison.OrdinalIgnoreCase)) normalized = normalized[9..];
        foreach (var token in normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token.ToLowerInvariant()));
            var bucket = BitConverter.ToUInt16(hash, 0) % vector.Length;
            vector[bucket] += (hash[2] & 1) == 0 ? 1f : -1f;
        }
        var norm = Math.Sqrt(vector.Sum(value => (double)value * value));
        if (norm > 0)
            for (var index = 0; index < vector.Length; index++) vector[index] = (float)(vector[index] / norm);
        return vector;
    }
}
