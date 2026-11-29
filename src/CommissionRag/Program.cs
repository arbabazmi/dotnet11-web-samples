using CommissionRag;
using CommissionRag.Rag;
using Microsoft.Extensions.Configuration;

// Usage:
//   dotnet run --project src/CommissionRag                          interactive
//   dotnet run --project src/CommissionRag -- --Ask "question"      one question
//   dotnet run --project src/CommissionRag -- --Chat:Provider=Demo  offline (no Ollama)
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .AddEnvironmentVariables("COMMISSIONRAG_")
    .AddCommandLine(args)
    .Build();

RagService rag;
string description;
try
{
    rag = Providers.Create(config, out _, out description);
    Console.WriteLine($"Provider: {description}");
    var stats = await rag.IndexAsync();
    Console.WriteLine($"Indexed {stats.Documents} documents -> {stats.Chunks} chunks " +
                      $"({stats.Embedded} embedded now, {stats.FromCache} from cache).\n");
}
catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or DirectoryNotFoundException)
{
    Console.Error.WriteLine($"Startup failed: {ex.Message}");
    Console.Error.WriteLine("Is Ollama running and are the models pulled? (ollama pull nomic-embed-text; ollama pull qwen2.5:3b)");
    Console.Error.WriteLine("Or run offline with: --Chat:Provider=Demo");
    return 1;
}

if (config["Ask"] is { Length: > 0 } single)
{
    await AskAndPrintAsync(single);
    return 0;
}

Console.WriteLine("Ask about commission and fee rules (empty line to quit).");
while (true)
{
    Console.Write("\n> ");
    var line = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(line)) return 0;
    await AskAndPrintAsync(line);
}

async Task AskAndPrintAsync(string question)
{
    var result = await rag.AskAsync(question);

    Console.WriteLine("\nRetrieved:");
    foreach (var hit in result.Retrieved)
    {
        Console.WriteLine($"  {hit.Score:0.000}  {hit.Source} (chunk {hit.Index})");
        Console.WriteLine($"         {Snippet(hit.Text)}");
    }

    Console.WriteLine();
    Console.WriteLine(result.Answer);
}

static string Snippet(string text)
{
    var flat = string.Join(' ', text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Where(l => !l.StartsWith('#') && !l.StartsWith("|--")));
    return flat.Length <= 110 ? flat : flat[..110] + "...";
}
