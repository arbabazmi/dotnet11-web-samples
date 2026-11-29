namespace CommissionRag.Rag;

/// <summary>
/// Splits markdown into overlapping chunks of roughly <c>maxTokens</c> tokens.
/// Works on whole lines so tables and list items are not cut in half; a single line
/// that is itself too long is split on word boundaries.
/// </summary>
public static class TextChunker
{
    /// <summary>Rough token estimate (about 4 characters per token for English text).</summary>
    public static int EstimateTokens(string text) => (text.Length + 3) / 4;

    public static IReadOnlyList<string> Chunk(string text, int maxTokens = 400, int overlapTokens = 60)
    {
        if (maxTokens <= 0) throw new ArgumentOutOfRangeException(nameof(maxTokens));
        if (overlapTokens < 0 || overlapTokens >= maxTokens)
            throw new ArgumentOutOfRangeException(nameof(overlapTokens), "Overlap must be >= 0 and smaller than maxTokens.");

        var lines = text.Replace("\r\n", "\n").Split('\n')
            .SelectMany(l => SplitLongLine(l, maxTokens))
            .ToList();

        var chunks = new List<string>();
        var current = new List<string>();
        var currentTokens = 0;
        var newLines = 0; // lines added since the last emit (i.e. not just carried-over overlap)

        foreach (var line in lines)
        {
            var lineTokens = EstimateTokens(line) + 1; // +1 for the newline
            if (currentTokens + lineTokens > maxTokens && newLines > 0)
            {
                Emit();
                // Start the next chunk with the tail of this one as overlap.
                var tail = new List<string>();
                var tailTokens = 0;
                for (var i = current.Count - 1; i >= 0; i--)
                {
                    var t = EstimateTokens(current[i]) + 1;
                    if (tailTokens + t > overlapTokens || tailTokens + t + lineTokens > maxTokens) break;
                    tail.Insert(0, current[i]);
                    tailTokens += t;
                }
                current = tail;
                currentTokens = tailTokens;
                newLines = 0;
            }
            current.Add(line);
            currentTokens += lineTokens;
            newLines++;
        }

        if (newLines > 0) Emit();
        return chunks;

        void Emit()
        {
            var chunk = string.Join('\n', current).Trim();
            if (chunk.Length > 0) chunks.Add(chunk);
        }
    }

    private static IEnumerable<string> SplitLongLine(string line, int maxTokens)
    {
        if (EstimateTokens(line) + 1 <= maxTokens)
        {
            yield return line;
            yield break;
        }

        var sb = new System.Text.StringBuilder();
        foreach (var word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (sb.Length > 0 && EstimateTokens(sb.ToString()) + EstimateTokens(word) + 2 > maxTokens)
            {
                yield return sb.ToString();
                sb.Clear();
            }
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(word);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }
}
