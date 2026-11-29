using CommissionRag.Demo;
using CommissionRag.Rag;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OllamaSharp;
using OllamaSharp.Models;
using OllamaSharp.Models.Chat;

namespace CommissionRag;

public static class Providers
{
    /// <summary>Builds a <see cref="RagService"/> from configuration (Chat:Provider = Ollama | Demo).</summary>
    public static RagService Create(IConfiguration config, out RagOptions options, out string description)
    {
        var provider = config["Chat:Provider"] ?? "Ollama";
        options = config.GetSection("Rag").Get<RagOptions>() ?? new RagOptions();
        options.RulesPath = ResolveRulesPath(options.RulesPath);

        if (provider.Equals("Demo", StringComparison.OrdinalIgnoreCase))
        {
            // Demo similarity scores live on a different scale than real embeddings.
            if (double.TryParse(config["Rag:DemoMinScore"], System.Globalization.CultureInfo.InvariantCulture, out var demoMin))
                options.MinScore = demoMin;
            options.CachePath = Path.ChangeExtension(options.CachePath, ".demo.json");
            description = "Demo provider (offline: bag-of-words embeddings, canned answers)";
            return new RagService(new DemoChatClient(), new DemoEmbeddingGenerator(), "demo-bag-of-words", options);
        }

        if (!provider.Equals("Ollama", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unknown Chat:Provider '{provider}'. Use 'Ollama' or 'Demo'.");

        options.DocumentPrefix = config["Embedding:DocumentPrefix"] ?? "";
        options.QueryPrefix = config["Embedding:QueryPrefix"] ?? "";

        var endpoint = new Uri(config["Ollama:Endpoint"] ?? "http://localhost:11434");
        var chatModel = config["Chat:Model"] ?? "qwen2.5:3b";
        var embedModel = config["Embedding:Model"] ?? "nomic-embed-text";

        // OllamaApiClient implements both IChatClient and IEmbeddingGenerator<string, Embedding<float>>.
        var chat = new OllamaApiClient(endpoint, chatModel);
        var embedder = new OllamaEmbeddingGenerator(new OllamaApiClient(endpoint, embedModel), embedModel);

        // keep_alive = 0 tells Ollama to unload the model right after the call.
        // Chat: via the raw ChatRequest. Embeddings: see OllamaEmbeddingGenerator.
        var chatOptions = new ChatOptions
        {
            Temperature = 0,
            RawRepresentationFactory = _ => new ChatRequest { KeepAlive = "0" },
        };

        description = $"Ollama at {endpoint} (chat: {chatModel}, embeddings: {embedModel}, keep_alive=0)";
        return new RagService(chat, embedder, embedModel, options, chatOptions);
    }

    // Prefer the path as given (relative to the working directory); fall back to the copy next to the binary.
    private static string ResolveRulesPath(string path)
    {
        if (Directory.Exists(path)) return path;
        var besideBinary = Path.Combine(AppContext.BaseDirectory, path);
        return Directory.Exists(besideBinary) ? besideBinary : path;
    }
}
