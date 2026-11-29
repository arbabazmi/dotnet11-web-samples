using System.Text.RegularExpressions;
using CommissionRag.Rag;
using Microsoft.Extensions.AI;

namespace CommissionRag.Demo;

/// <summary>
/// Offline stand-in for a chat model. It does not generate language: it reads the
/// "[source: file.md]" context blocks out of the prompt, picks the sentence that shares the
/// most words with the question, and returns it as a canned "According to ..." answer.
/// </summary>
public sealed partial class DemoChatClient : IChatClient
{
    public ChatClientMetadata Metadata { get; } = new("demo");

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var prompt = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, Answer(prompt))));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    private static string Answer(string prompt)
    {
        var question = QuestionRegex().Match(prompt) is { Success: true } q ? q.Groups[1].Value.Trim() : "";
        var blocks = BlockRegex().Matches(prompt)
            .Select(m => (Source: m.Groups[1].Value, Text: m.Groups[2].Value))
            .ToList();
        if (blocks.Count == 0) return RagPrompt.NotCovered;

        var questionWords = DemoEmbeddingGenerator.Tokenize(question).ToHashSet();
        var best = blocks
            .SelectMany(b => SentenceSplit().Split(b.Text).Select(s => (b.Source, Sentence: s.Trim())))
            .Where(x => x.Sentence.Length > 20 && !x.Sentence.StartsWith('#') && !x.Sentence.StartsWith("|--"))
            .OrderByDescending(x => DemoEmbeddingGenerator.Tokenize(x.Sentence).Count(questionWords.Contains))
            .FirstOrDefault();

        return best.Sentence is null
            ? $"The relevant rules are in [{blocks[0].Source}]."
            : $"According to [{best.Source}]: {best.Sentence}";
    }

    [GeneratedRegex(@"\[source: ([^\]]+)\]\n(.*?)(?=\n\[source: |\n\nQuestion:|\z)", RegexOptions.Singleline)]
    private static partial Regex BlockRegex();

    [GeneratedRegex(@"Question:\s*(.+)\s*$", RegexOptions.Singleline)]
    private static partial Regex QuestionRegex();

    [GeneratedRegex(@"(?<=[.!?])\s+|\n+")]
    private static partial Regex SentenceSplit();

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }
}
