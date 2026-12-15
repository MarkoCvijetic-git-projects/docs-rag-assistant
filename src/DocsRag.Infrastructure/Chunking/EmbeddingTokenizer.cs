using Microsoft.ML.Tokenizers;

namespace DocsRag.Infrastructure.Chunking;

/// <summary>
/// The tokenizer of the embedding model. text-embedding-3-large (ADR-0005) uses the <c>cl100k_base</c> encoding,
/// so counting with it gives the same numbers the model sees, unlike estimates such as "4 characters per token",
/// which are far off for Serbian, tables and code.
/// </summary>
public static class EmbeddingTokenizer
{
    /// <summary>Name of the tiktoken encoding used by the embedding model.</summary>
    public const string EncodingName = "cl100k_base";

    // Loading the 100k-entry vocabulary takes time and memory, and the tokenizer is thread-safe, so it is created once.
    // Lazy<T> defers the cost to the first use and makes the creation thread-safe.
    private static readonly Lazy<Tokenizer> Shared = new(() => TiktokenTokenizer.CreateForEncoding(EncodingName));

    /// <summary>Shared <c>cl100k_base</c> tokenizer instance.</summary>
    public static Tokenizer Instance => Shared.Value;
}
