using System.Text;

namespace CommissionRag.Rag;

public static class RagPrompt
{
    public const string NotCovered = "Not covered by the rules I have.";

    public const string System =
        "You answer questions about the commission and fee rules of a fictional firm. " +
        "Use ONLY the context blocks provided. Cite the file name of every block you use, in square brackets, " +
        "for example [payout-grid-standard.md]. Do the arithmetic the rules call for and keep the answer short. " +
        $"If the context does not contain the answer, reply exactly: {NotCovered}";

    public static string BuildUser(string question, IEnumerable<RetrievedChunk> context)
    {
        var sb = new StringBuilder();
        foreach (var chunk in context)
            sb.Append("[source: ").Append(chunk.Source).Append("]\n").Append(chunk.Text).Append("\n\n");
        sb.Append("Question: ").Append(question);
        return sb.ToString();
    }
}
