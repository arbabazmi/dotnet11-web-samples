using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models;

namespace CommissionRag;

/// <summary>
/// Embedding generator that calls Ollama's embed endpoint directly so it can send keep_alive = 0.
/// (OllamaApiClient's own IEmbeddingGenerator implementation did not apply keep_alive from
/// EmbeddingGenerationOptions: the embedding model stayed loaded after the call, per `ollama ps`.)
/// </summary>
public sealed class OllamaEmbeddingGenerator(IOllamaApiClient client, string model)
    : IEmbeddingGenerator<string, Embedding<float>>
{
    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await client.EmbedAsync(
            new EmbedRequest { Model = model, Input = values.ToList(), KeepAlive = "0" }, cancellationToken);

        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var vector in response.Embeddings) result.Add(new Embedding<float>(vector));
        return result;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }
}
