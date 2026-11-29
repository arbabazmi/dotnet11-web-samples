using Microsoft.Extensions.VectorData;

namespace CommissionRag.Rag;

/// <summary>One chunk of one rules document, stored in the vector store.</summary>
public sealed class ChunkRecord
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = "";
    public int Index { get; set; }
    public string Text { get; set; } = "";
    public ReadOnlyMemory<float> Embedding { get; set; }

    public static VectorStoreCollectionDefinition Definition(int dimensions) => new()
    {
        Properties =
        [
            new VectorStoreKeyProperty(nameof(Id), typeof(string)),
            new VectorStoreDataProperty(nameof(Source), typeof(string)),
            new VectorStoreDataProperty(nameof(Index), typeof(int)),
            new VectorStoreDataProperty(nameof(Text), typeof(string)),
            new VectorStoreVectorProperty(nameof(Embedding), typeof(ReadOnlyMemory<float>), dimensions)
            {
                DistanceFunction = DistanceFunction.CosineSimilarity,
            },
        ],
    };
}

/// <summary>A chunk returned by retrieval, with its cosine similarity to the question.</summary>
public sealed record RetrievedChunk(string Source, int Index, string Text, double Score);

/// <summary>Result of asking one question.</summary>
public sealed record RagAnswer(string Question, IReadOnlyList<RetrievedChunk> Retrieved, string Answer, bool Refused)
{
    public double TopScore => Retrieved.Count == 0 ? 0 : Retrieved.Max(r => r.Score);
}

public sealed record IndexStats(int Documents, int Chunks, int Embedded, int FromCache);

public sealed class RagOptions
{
    public string RulesPath { get; set; } = "data/rules";
    public string CachePath { get; set; } = ".cache/embeddings.json";
    public int TopK { get; set; } = 3;
    public int ChunkTokens { get; set; } = 400;
    public int OverlapTokens { get; set; } = 60;
    public double MinScore { get; set; } = 0.55;
    public string DocumentPrefix { get; set; } = "";
    public string QueryPrefix { get; set; } = "";
}
