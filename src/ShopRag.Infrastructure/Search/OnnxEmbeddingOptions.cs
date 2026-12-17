namespace ShopRag.Infrastructure.Search;

/// <summary>Local model and tokenizer settings for ONNX sentence embeddings.</summary>
public sealed class OnnxEmbeddingOptions
{
    public const string SectionName = "Embedding";
    public string ModelPath { get; set; } = "models/multilingual-e5-large-quantized.onnx";
    public string TokenizerPath { get; set; } = "models/sentencepiece.bpe.model";
    public string TokenizerType { get; set; } = "SentencePiece";
    public int Dimensions { get; set; } = 1024;
    public int MaxSequenceLength { get; set; } = 512;
    public int BatchSize { get; set; } = 16;
}
