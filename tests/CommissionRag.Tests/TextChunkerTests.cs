using CommissionRag.Rag;

namespace CommissionRag.Tests;

public class TextChunkerTests
{
    private static string Lines(int count) =>
        string.Join('\n', Enumerable.Range(1, count).Select(i => $"Line {i:000} " + new string('x', 70)));

    [Fact]
    public void Short_text_is_a_single_chunk()
    {
        var chunks = TextChunker.Chunk("# Title\n\nShort body.", maxTokens: 400, overlapTokens: 60);
        Assert.Single(chunks);
        Assert.Contains("Short body.", chunks[0]);
    }

    [Fact]
    public void Long_text_is_split_and_every_chunk_respects_the_limit()
    {
        var chunks = TextChunker.Chunk(Lines(60), maxTokens: 100, overlapTokens: 20);
        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(TextChunker.EstimateTokens(c) <= 100, $"chunk too large: {TextChunker.EstimateTokens(c)}"));
    }

    [Fact]
    public void Consecutive_chunks_overlap()
    {
        var chunks = TextChunker.Chunk(Lines(60), maxTokens: 100, overlapTokens: 30);
        for (var i = 1; i < chunks.Count; i++)
        {
            var lastLineOfPrevious = chunks[i - 1].Split('\n')[^1];
            Assert.Contains(lastLineOfPrevious, chunks[i]);
        }
    }

    [Fact]
    public void No_content_is_lost()
    {
        var chunks = TextChunker.Chunk(Lines(60), maxTokens: 100, overlapTokens: 20);
        var joined = string.Join('\n', chunks);
        for (var i = 1; i <= 60; i++) Assert.Contains($"Line {i:000}", joined);
    }

    [Fact]
    public void A_single_overlong_line_is_split_on_word_boundaries()
    {
        var text = string.Join(' ', Enumerable.Repeat("commission", 500)); // ~1,400 tokens, one line
        var chunks = TextChunker.Chunk(text, maxTokens: 100, overlapTokens: 10);
        Assert.True(chunks.Count >= 10);
        Assert.All(chunks, c => Assert.True(TextChunker.EstimateTokens(c) <= 100));
    }

    [Fact]
    public void Empty_text_gives_no_chunks() => Assert.Empty(TextChunker.Chunk("  \n \n", 400, 60));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(100, -1)]
    public void Invalid_sizes_are_rejected(int max, int overlap) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TextChunker.Chunk("text", max, overlap));
}
