# CommissionRag

A .NET 11 (C# 15) console app that answers questions about **synthetic** broker-dealer commission and fee rules using retrieval-augmented generation (RAG), running fully local through Ollama. The firm ("Harborview Capital Partners") and all advisors are fictional.

## What it shows

- `Microsoft.Extensions.AI` abstractions (`IChatClient`, `IEmbeddingGenerator`) with OllamaSharp behind them, and a fully offline `Demo` provider behind the same interfaces.
- `Microsoft.Extensions.VectorData` with the in-memory connector. No external database.
- Line-aware chunking (~400 tokens, 60 token overlap) so tables are not cut in half.
- Embeddings computed once and cached in `.cache/embeddings.json`, keyed by a hash of (model, text). Re-runs make no embedding calls; changing the model or a chunk re-embeds only what changed.
- Per question: top 3 chunks are printed with cosine-similarity scores. Only chunks scoring at or above `Rag:MinScore` are sent to the model. If none do, it answers `Not covered by the rules I have.` and the chat model is never called.
- Citations: the prompt asks the model to cite file names. If the answer contains none, the app appends a `Sources:` line.
- `keep_alive = 0` on both chat and embedding calls so Ollama unloads each model after use (checked with `ollama ps`).

## Run

```bash
ollama pull nomic-embed-text
ollama pull qwen2.5:3b

dotnet run --project src/CommissionRag                                  # interactive
dotnet run --project src/CommissionRag -- --Ask "What payout rate applies at 320000 trailing GDC?"
dotnet run --project src/CommissionRag -- --Chat:Provider=Demo          # offline, no Ollama
dotnet test tests/CommissionRag.Tests                                   # no Ollama needed
```

Configuration is `appsettings.json`, overridable on the command line (`--Chat:Model=qwen2.5:7b`) or with `COMMISSIONRAG_`-prefixed environment variables.

| Key | Default |
|---|---|
| `Chat:Provider` | `Ollama` (or `Demo`) |
| `Chat:Model` | `qwen2.5:3b` |
| `Embedding:Model` | `nomic-embed-text` |
| `Ollama:Endpoint` | `http://localhost:11434` |
| `Rag:MinScore` / `Rag:DemoMinScore` | `0.55` / `0.20` (the demo embedder scores on a different scale) |
| `Rag:TopK`, `ChunkTokens`, `OverlapTokens` | `3`, `400`, `60` |

## Versions used

| | Version |
|---|---|
| .NET SDK / target | 11.0.100 / `net11.0`, `LangVersion` 15.0 |
| Microsoft.Extensions.AI | 11.0.1 |
| OllamaSharp | 5.5.2 |
| Microsoft.Extensions.VectorData.Abstractions | **10.1.0** (pinned, see below) |
| Microsoft.SemanticKernel.Connectors.InMemory | **1.74.0-preview** (only preview builds exist on NuGet) |
| Microsoft.Extensions.Configuration.* | 11.0.0 |
| xUnit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1 | tests |

Checked against NuGet on 2026-11-28. VectorData.Abstractions has a stable 11.0.1, but the in-memory connector is built against 10.1.0 and throws `TypeLoadException` (`VectorSearchFilter`) at the first search when 11.x is used, so it is pinned to 10.1.0.

## Results with the local models

Run with `qwen2.5:3b` and `nomic-embed-text`:

- Retrieval was right on the questions tried; relevant chunks scored 0.64 to 0.87 and an off-topic question topped out at 0.46, so the 0.55 threshold separated them. Three questions is not a benchmark.
- The 3b model's **answers were not reliable**: for a $320,000 GDC advisor it said 91% (the grid says 88%), and for an annuity surrendered at 6 months it said 40% (the table says 75%). It answered the branch-override question correctly. Retrieval put the right table in front of the model; the model misread it. `qwen2.5:7b` is a drop-in via `--Chat:Model`.

## What this does not prove

- **Not answer accuracy.** Tests prove the plumbing (chunking, retrieval order, refusal, citation, caching), not that a model reads the rules correctly. The run above shows a 3b model getting numbers wrong with the right context.
- **Not a good threshold.** 0.55 was picked by eye on a handful of questions with one embedding model. Borderline questions will be answered or refused wrongly.
- **Citations are not verification.** A file name in the answer shows which chunks were provided, not that the claim is supported by them. The appended `Sources:` line lists everything sent as context, including chunks the model did not use.
- **Demo mode proves nothing about language models.** Its embeddings are hashed word counts and its answers are the best-matching sentence. It exists so tests run without Ollama.
- **No scale or real-data claims.** 12 short synthetic documents, mostly one chunk each; multi-chunk behavior is covered only by the chunker unit tests. The in-memory store does brute-force search and is rebuilt every start. The rules are invented and are not real commission, fee or compliance guidance.
