using CommissionRag.Demo;
using CommissionRag.Rag;
using Microsoft.Extensions.AI;

namespace CommissionRag.Tests;

public class RagServiceTests
{
    private static string RulesPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "CommissionRag", "data", "rules");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("src/CommissionRag/data/rules not found above " + AppContext.BaseDirectory);
    }

    private static RagOptions Options(double minScore = 0.20, string? cachePath = null) => new()
    {
        RulesPath = RulesPath(),
        CachePath = cachePath!,
        MinScore = minScore,
    };

    private static async Task<RagService> DemoServiceAsync(
        IChatClient? chat = null, IEmbeddingGenerator<string, Embedding<float>>? embedder = null,
        RagOptions? options = null, string model = "demo")
    {
        var rag = new RagService(chat ?? new DemoChatClient(), embedder ?? new DemoEmbeddingGenerator(), model, options ?? Options());
        await rag.IndexAsync();
        return rag;
    }

    [Fact]
    public async Task Retrieval_returns_top_three_best_first_with_the_right_document_on_top()
    {
        var rag = await DemoServiceAsync();
        var hits = await rag.RetrieveAsync("What payout rate applies at 320000 trailing GDC?");

        Assert.Equal(3, hits.Count);
        Assert.Equal("payout-grid-standard.md", hits[0].Source);
        Assert.True(hits[0].Score >= hits[1].Score && hits[1].Score >= hits[2].Score);
    }

    [Fact]
    public async Task Answer_cites_the_source_document_file_name()
    {
        var rag = await DemoServiceAsync();
        var result = await rag.AskAsync("What payout rate applies at 320000 trailing GDC?");

        Assert.False(result.Refused);
        Assert.Contains("payout-grid-standard.md", result.Answer);
    }

    [Fact]
    public async Task Question_below_the_threshold_is_refused_without_calling_the_chat_model()
    {
        var chat = new CountingChatClient("should never be used");
        var rag = await DemoServiceAsync(chat);

        var result = await rag.AskAsync("What is on the cafeteria menu on Friday?");

        Assert.True(result.Refused);
        Assert.Equal("Not covered by the rules I have.", result.Answer);
        Assert.Equal(0, chat.Calls);
        Assert.NotEmpty(result.Retrieved); // the scores are still shown to the user
    }

    [Fact]
    public async Task Raising_the_threshold_turns_an_answerable_question_into_a_refusal()
    {
        var question = "What payout rate applies at 320000 trailing GDC?";
        var lenient = await DemoServiceAsync(options: Options(minScore: 0.20));
        var strict = await DemoServiceAsync(options: Options(minScore: 0.99));

        Assert.False((await lenient.AskAsync(question)).Refused);
        Assert.True((await strict.AskAsync(question)).Refused);
    }

    [Fact]
    public async Task Citation_is_appended_when_the_model_forgets_to_cite()
    {
        var chat = new CountingChatClient("The rate is 88 percent.");
        var rag = await DemoServiceAsync(chat);

        var result = await rag.AskAsync("What payout rate applies at 320000 trailing GDC?");

        Assert.Equal(1, chat.Calls);
        Assert.Contains("Sources:", result.Answer);
        Assert.Contains("payout-grid-standard.md", result.Answer);
    }

    [Fact]
    public async Task Only_chunks_at_or_above_the_threshold_are_sent_to_the_model_as_context()
    {
        var chat = new CountingChatClient("ok [payout-grid-standard.md]");
        var rag = await DemoServiceAsync(chat, options: Options(minScore: 0.40));

        await rag.AskAsync("What payout rate applies at 320000 trailing GDC?");

        // Only payout-grid-standard.md scores above 0.40 for this question; the others must not be in the prompt.
        Assert.Contains("[source: payout-grid-standard.md]", chat.LastUserPrompt);
        Assert.DoesNotContain("[source: override-splits-team.md]", chat.LastUserPrompt);
    }

    [Fact]
    public async Task Embeddings_are_cached_so_a_second_run_does_not_embed_documents_again()
    {
        var cacheFile = Path.Combine(Path.GetTempPath(), $"commissionrag-{Guid.NewGuid():N}.json");
        try
        {
            var first = new CountingEmbedder();
            var firstRun = new RagService(new DemoChatClient(), first, "demo", Options(cachePath: cacheFile));
            var firstStats = await firstRun.IndexAsync();
            Assert.Equal(firstStats.Chunks, firstStats.Embedded);
            Assert.True(first.TextsEmbedded >= firstStats.Chunks);

            var second = new CountingEmbedder();
            var secondRun = new RagService(new DemoChatClient(), second, "demo", Options(cachePath: cacheFile));
            var secondStats = await secondRun.IndexAsync();
            Assert.Equal(0, secondStats.Embedded);
            Assert.Equal(secondStats.Chunks, secondStats.FromCache);
            Assert.Equal(0, second.TextsEmbedded);

            // Changing the embedding model must not reuse vectors from another model.
            var third = new CountingEmbedder();
            var otherModel = new RagService(new DemoChatClient(), third, "another-model", Options(cachePath: cacheFile));
            Assert.Equal(firstStats.Chunks, (await otherModel.IndexAsync()).Embedded);
        }
        finally
        {
            File.Delete(cacheFile);
        }
    }

    [Fact]
    public void Demo_embeddings_are_deterministic_and_unit_length()
    {
        var a = DemoEmbeddingGenerator.Embed("trail commission on class A shares");
        var b = DemoEmbeddingGenerator.Embed("trail commission on class A shares");
        Assert.Equal(a, b);
        Assert.Equal(1.0, Math.Sqrt(a.Sum(x => (double)x * x)), 4);
    }

    private sealed class CountingChatClient(string reply) : IChatClient
    {
        public int Calls { get; private set; }
        public string LastUserPrompt { get; private set; } = "";

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastUserPrompt = messages.Last(m => m.Role == ChatRole.User).Text;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class CountingEmbedder : IEmbeddingGenerator<string, Embedding<float>>
    {
        private readonly DemoEmbeddingGenerator _inner = new();
        public int TextsEmbedded { get; private set; }

        public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            var list = values.ToList();
            TextsEmbedded += list.Count;
            return await _inner.GenerateAsync(list, options, cancellationToken);
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
