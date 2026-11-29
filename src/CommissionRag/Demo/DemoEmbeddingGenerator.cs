using Microsoft.Extensions.AI;

namespace CommissionRag.Demo;

/// <summary>
/// Offline stand-in for an embedding model: hashes words into a fixed-size bag-of-words
/// vector and L2-normalises it. It is deterministic and needs no network, and texts that
/// share vocabulary get a high cosine similarity. It has no semantic understanding.
/// </summary>
public sealed class DemoEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public const int Dimensions = 512;

    private static readonly HashSet<string> StopWords =
    [
        "a", "an", "the", "and", "or", "of", "to", "in", "on", "for", "is", "are", "was", "were", "be", "by",
        "it", "its", "as", "at", "with", "that", "this", "what", "how", "much", "many", "do", "does", "i",
        "my", "me", "if", "when", "from", "than", "not", "no", "can", "will", "who", "which",
    ];

    public EmbeddingGeneratorMetadata Metadata { get; } = new("demo-bag-of-words", defaultModelDimensions: Dimensions);

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var value in values) result.Add(new Embedding<float>(Embed(value)));
        return Task.FromResult(result);
    }

    public static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        foreach (var token in Tokenize(text))
            vector[(int)(StableHash(token) % Dimensions)] += 1f;

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
        return vector;
    }

    public static IEnumerable<string> Tokenize(string text)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in text.ToLowerInvariant().Append(' '))
        {
            if (char.IsLetterOrDigit(ch)) { sb.Append(ch); continue; }
            if (sb.Length == 0) continue;
            var word = sb.ToString();
            sb.Clear();
            if (word.Length > 1 && !StopWords.Contains(word)) yield return Stem(word);
        }
    }

    // Crude plural folding so "chargebacks" and "chargeback" land in the same bucket.
    private static string Stem(string w) => w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w;

    // FNV-1a: stable across runs and platforms (string.GetHashCode is randomised per process).
    private static uint StableHash(string s)
    {
        var hash = 2166136261u;
        foreach (var c in s) hash = (hash ^ c) * 16777619u;
        return hash;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }
}
