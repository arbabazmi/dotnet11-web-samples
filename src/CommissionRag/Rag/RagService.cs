using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;
using Microsoft.SemanticKernel.Connectors.InMemory;

namespace CommissionRag.Rag;

/// <summary>
/// Chunks the rules documents, embeds them once (cached on disk), keeps them in an
/// in-memory vector collection, and answers questions from the top-K retrieved chunks.
/// </summary>
public sealed class RagService(
    IChatClient chat,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    string embeddingModel,
    RagOptions options,
    ChatOptions? chatOptions = null,
    EmbeddingGenerationOptions? embeddingOptions = null)
{
    private const int EmbedBatchSize = 16;

    private VectorStoreCollection<string, ChunkRecord>? _collection;

    public async Task<IndexStats> IndexAsync(CancellationToken ct = default)
    {
        var files = Directory.GetFiles(options.RulesPath, "*.md").Order(StringComparer.Ordinal).ToList();
        var chunks = new List<(string Source, int Index, string Text)>();
        foreach (var file in files)
        {
            var parts = TextChunker.Chunk(await File.ReadAllTextAsync(file, ct), options.ChunkTokens, options.OverlapTokens);
            for (var i = 0; i < parts.Count; i++) chunks.Add((Path.GetFileName(file), i, parts[i]));
        }

        // Embed only what the cache does not already hold.
        var cache = new EmbeddingCache(options.CachePath);
        var keys = chunks.Select(c => EmbeddingCache.KeyFor(embeddingModel, options.DocumentPrefix + c.Text)).ToList();
        var missing = Enumerable.Range(0, chunks.Count).Where(i => !cache.TryGet(keys[i], out _)).ToList();

        foreach (var batch in missing.Chunk(EmbedBatchSize))
        {
            var inputs = batch.Select(i => options.DocumentPrefix + chunks[i].Text).ToList();
            var embeddings = await embedder.GenerateAsync(inputs, embeddingOptions, ct);
            for (var b = 0; b < batch.Length; b++) cache.Set(keys[batch[b]], embeddings[b].Vector.ToArray());
        }
        cache.Save();

        // Load everything into the vector store.
        cache.TryGet(keys[0], out var first);
        var store = new InMemoryVectorStore();
        _collection = store.GetCollection<string, ChunkRecord>("rules", ChunkRecord.Definition(first.Length));
        await _collection.EnsureCollectionExistsAsync(ct);
        for (var i = 0; i < chunks.Count; i++)
        {
            cache.TryGet(keys[i], out var vector);
            await _collection.UpsertAsync(new ChunkRecord
            {
                Id = $"{chunks[i].Source}#{chunks[i].Index}",
                Source = chunks[i].Source,
                Index = chunks[i].Index,
                Text = chunks[i].Text,
                Embedding = vector,
            }, ct);
        }

        return new IndexStats(files.Count, chunks.Count, missing.Count, chunks.Count - missing.Count);
    }

    public async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(string question, CancellationToken ct = default)
    {
        if (_collection is null) throw new InvalidOperationException("Call IndexAsync first.");

        var query = await embedder.GenerateAsync([options.QueryPrefix + question], embeddingOptions, ct);
        var hits = new List<RetrievedChunk>();
        await foreach (var r in _collection.SearchAsync(query[0].Vector, options.TopK, cancellationToken: ct))
            hits.Add(new RetrievedChunk(r.Record.Source, r.Record.Index, r.Record.Text, r.Score ?? 0));
        return hits.OrderByDescending(h => h.Score).ToList();
    }

    public async Task<RagAnswer> AskAsync(string question, CancellationToken ct = default)
    {
        var retrieved = await RetrieveAsync(question, ct);

        // Only chunks at or above the threshold are used as context. If the best one is below it,
        // nothing is: we refuse without calling the chat model at all.
        var usable = retrieved.Where(r => r.Score >= options.MinScore).ToList();
        if (usable.Count == 0)
            return new RagAnswer(question, retrieved, RagPrompt.NotCovered, Refused: true);

        var response = await chat.GetResponseAsync(
            [
                new ChatMessage(ChatRole.System, RagPrompt.System),
                new ChatMessage(ChatRole.User, RagPrompt.BuildUser(question, usable)),
            ],
            chatOptions, ct);

        var answer = response.Text.Trim();
        var refused = answer.Contains(RagPrompt.NotCovered, StringComparison.OrdinalIgnoreCase);

        // Small models forget to cite. If none of the retrieved file names is in the answer,
        // append them so the answer is never uncited.
        if (!refused && !usable.Any(u => answer.Contains(u.Source, StringComparison.OrdinalIgnoreCase)))
            answer += $"\n\nSources: {string.Join(", ", usable.Select(u => u.Source).Distinct())}";

        return new RagAnswer(question, retrieved, answer, refused);
    }
}
