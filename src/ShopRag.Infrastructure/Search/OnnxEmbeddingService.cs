using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using ShopRag.Application.Search;

namespace ShopRag.Infrastructure.Search;

/// <summary>Creates mean-pooled, L2-normalized vectors using a local ONNX transformer model.</summary>
public sealed class OnnxEmbeddingService : IEmbeddingService, IDisposable
{
    private readonly InferenceSession _session;
    private readonly Tokenizer _tokenizer;
    private readonly OnnxEmbeddingOptions _options;
    private readonly string[] _inputNames;
    private readonly string _outputName;
    private readonly bool _usesXlmRobertaIds;

    /// <summary>Loads the configured ONNX model and tokenizer from disk without downloading files.</summary>
    public OnnxEmbeddingService(IOptions<OnnxEmbeddingOptions> options)
    {
        _options = options.Value;
        if (!File.Exists(_options.ModelPath))
            throw new FileNotFoundException($"ONNX embedding model was not found at '{_options.ModelPath}'.", _options.ModelPath);
        if (!File.Exists(_options.TokenizerPath))
            throw new FileNotFoundException($"Embedding tokenizer file was not found at '{_options.TokenizerPath}'.", _options.TokenizerPath);
        if (_options.Dimensions != 1024)
            throw new InvalidOperationException("The configured embedding dimension must be 1024 to match the pgvector column.");
        if (_options.MaxSequenceLength < 2 || _options.BatchSize < 1)
            throw new InvalidOperationException("Embedding max sequence length and batch size must be positive.");

        _usesXlmRobertaIds = _options.TokenizerType.Equals("XlmRoberta", StringComparison.OrdinalIgnoreCase);
        if (_usesXlmRobertaIds || _options.TokenizerType.Equals("SentencePiece", StringComparison.OrdinalIgnoreCase))
        {
            using var tokenizerStream = File.OpenRead(_options.TokenizerPath);
            _tokenizer = SentencePieceTokenizer.Create(tokenizerStream, addBeginningOfSentence: !_usesXlmRobertaIds,
                addEndOfSentence: !_usesXlmRobertaIds);
        }
        else if (_options.TokenizerType.Equals("Bert", StringComparison.OrdinalIgnoreCase))
        {
            _tokenizer = BertTokenizer.Create(_options.TokenizerPath, new BertOptions());
        }
        else
        {
            throw new InvalidOperationException("Embedding:TokenizerType must be 'Bert', 'SentencePiece' or 'XlmRoberta'.");
        }
        _session = new InferenceSession(_options.ModelPath);
        _inputNames = _session.InputMetadata.Keys.ToArray();
        _outputName = _session.OutputMetadata.Keys.FirstOrDefault()
            ?? throw new InvalidOperationException("The ONNX model has no output tensor.");

        if (!_inputNames.Contains("input_ids", StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("The ONNX model must expose an input named input_ids.");
    }

    /// <inheritdoc />
    public Task<float[]> EmbedAsync(string text, EmbeddingInputType inputType, CancellationToken cancellationToken) =>
        Task.Run(() => EmbedBatchCore([text], inputType, cancellationToken)[0], cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<float[]>> EmbedBatchAsync(IReadOnlyList<string> texts, EmbeddingInputType inputType, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<float[]>>(() =>
        {
            ArgumentNullException.ThrowIfNull(texts);
            if (texts.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Embedding inputs cannot be empty.", nameof(texts));
            var vectors = new List<float[]>(texts.Count);
            for (var offset = 0; offset < texts.Count; offset += _options.BatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                vectors.AddRange(EmbedBatchCore(texts.Skip(offset).Take(_options.BatchSize).ToArray(), inputType, cancellationToken));
            }
            return vectors;
        }, cancellationToken);

    private IReadOnlyList<float[]> EmbedBatchCore(IReadOnlyList<string> texts, EmbeddingInputType inputType, CancellationToken cancellationToken)
    {
        if (texts.Count == 0) return Array.Empty<float[]>();
        var prefix = inputType == EmbeddingInputType.Query ? "query: " : "passage: ";
        var encoded = texts.Select(text => Encode(prefix + text)).ToArray();
        var sequenceLength = encoded.Max(ids => ids.Length);
        if (sequenceLength == 0) throw new InvalidOperationException("The tokenizer returned an empty sequence.");
        var inputIds = new DenseTensor<long>([texts.Count, sequenceLength]);
        var attentionMask = new DenseTensor<long>([texts.Count, sequenceLength]);
        var tokenTypes = new DenseTensor<long>([texts.Count, sequenceLength]);
        for (var row = 0; row < encoded.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < encoded[row].Length; column++)
            {
                inputIds[row, column] = encoded[row][column];
                attentionMask[row, column] = 1;
            }
            if (_usesXlmRobertaIds)
                for (var column = encoded[row].Length; column < sequenceLength; column++) inputIds[row, column] = 1;
        }

        var inputs = new List<NamedOnnxValue>(_inputNames.Length);
        foreach (var inputName in _inputNames)
        {
            var value = inputName.ToLowerInvariant() switch
            {
                "input_ids" => NamedOnnxValue.CreateFromTensor(inputName, inputIds),
                "attention_mask" => NamedOnnxValue.CreateFromTensor(inputName, attentionMask),
                "token_type_ids" => NamedOnnxValue.CreateFromTensor(inputName, tokenTypes),
                _ => throw new InvalidOperationException($"The ONNX model requires unsupported input '{inputName}'.")
            };
            inputs.Add(value);
        }

        using var outputs = _session.Run(inputs, [_outputName]);
        var tensor = outputs.First().AsTensor<float>();
        var dimensions = tensor.Dimensions.ToArray();
        var vectors = new List<float[]>(texts.Count);
        for (var row = 0; row < texts.Count; row++)
        {
            var vector = new float[_options.Dimensions];
            if (dimensions.Length == 2)
            {
                if (dimensions[0] != texts.Count || dimensions[1] != vector.Length)
                    throw new InvalidOperationException("ONNX output dimensions do not match the configured embedding size.");
                for (var dimension = 0; dimension < vector.Length; dimension++) vector[dimension] = tensor[row, dimension];
            }
            else if (dimensions.Length == 3)
            {
                if (dimensions[0] != texts.Count || dimensions[2] != vector.Length)
                    throw new InvalidOperationException("ONNX output dimensions do not match the configured embedding size.");
                for (var token = 0; token < encoded[row].Length; token++)
                    for (var dimension = 0; dimension < vector.Length; dimension++)
                        vector[dimension] += tensor[row, token, dimension];
                for (var dimension = 0; dimension < vector.Length; dimension++) vector[dimension] /= encoded[row].Length;
            }
            else
            {
                throw new InvalidOperationException("ONNX output must be a pooled [batch, dimensions] or token [batch, sequence, dimensions] tensor.");
            }

            Normalize(vector);
            vectors.Add(vector);
        }
        return vectors;
    }

    private int[] Encode(string text)
    {
        var pieces = _tokenizer.EncodeToIds(text);
        if (!_usesXlmRobertaIds) return pieces.Take(_options.MaxSequenceLength).ToArray();

        // XLM-RoBERTa uses the fairseq vocabulary, not raw SentencePiece IDs.
        var pieceCount = Math.Min(pieces.Count, _options.MaxSequenceLength - 2);
        var input = new int[pieceCount + 2];
        input[0] = 0; // <s>
        for (var index = 0; index < pieceCount; index++)
            input[index + 1] = pieces[index] == 0 ? 3 : pieces[index] + 1;
        input[^1] = 2; // </s>
        return input;
    }

    private static void Normalize(float[] vector)
    {
        var norm = Math.Sqrt(vector.Sum(value => (double)value * value));
        if (norm == 0 || double.IsNaN(norm) || double.IsInfinity(norm))
            throw new InvalidOperationException("The ONNX model returned an invalid zero or non-finite embedding.");
        for (var index = 0; index < vector.Length; index++) vector[index] = (float)(vector[index] / norm);
    }

    /// <inheritdoc />
    public void Dispose() => _session.Dispose();
}
