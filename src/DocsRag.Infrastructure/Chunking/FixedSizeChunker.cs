using System.Text;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using Microsoft.ML.Tokenizers;

namespace DocsRag.Infrastructure.Chunking;

/// <summary>
/// Baseline chunking strategy <c>fixed</c> (SPEC §9.2): a window of <see cref="FixedSizeChunkerOptions.MaxTokens"/>
/// tokens slides over the whole document text, moving by <c>MaxTokens - OverlapTokens</c> each step.
/// <para>
/// It deliberately ignores structure: a chunk can start in the middle of a sentence and span two sections.
/// That is its purpose: it is the simplest reasonable strategy, the number every later strategy (<c>structure</c>, M4)
/// must beat in evals. Without a baseline, "better chunking" is an opinion, not a measurement.
/// </para>
/// </summary>
public sealed class FixedSizeChunker : IChunker
{
    // Sections are joined with a blank line, the same separator the parser uses between paragraphs.
    private const string SectionSeparator = "\n\n";

    private readonly Tokenizer _tokenizer;
    private readonly FixedSizeChunkerOptions _options;

    /// <param name="tokenizer">Tokenizer of the embedding model, normally <see cref="EmbeddingTokenizer.Instance"/>.</param>
    /// <param name="options">Window size and overlap.</param>
    public FixedSizeChunker(Tokenizer tokenizer, FixedSizeChunkerOptions options)
    {
        ArgumentNullException.ThrowIfNull(tokenizer);
        ArgumentNullException.ThrowIfNull(options);

        // Fail at startup on a bad configuration, instead of producing odd chunks (or an endless loop) at ingestion time.
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxTokens, 1, nameof(options.MaxTokens));
        ArgumentOutOfRangeException.ThrowIfNegative(options.OverlapTokens, nameof(options.OverlapTokens));
        // Overlap >= size would make the step 0 or negative: the window would never move forward.
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(options.OverlapTokens, options.MaxTokens, nameof(options.OverlapTokens));

        _tokenizer = tokenizer;
        _options = options;
    }

    public string Name => "fixed";

    public IReadOnlyList<Chunk> Split(string documentId, ParsedDocument document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        ArgumentNullException.ThrowIfNull(document);

        // 1. One continuous text, remembering where each section starts, so a chunk can be traced back to its section.
        //    StringBuilder, not "text +=": each += copies the whole string so far, which is quadratic on long documents.
        var sectionStarts = new int[document.Sections.Count];
        var builder = new StringBuilder();
        for (var i = 0; i < document.Sections.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(SectionSeparator);
            }

            sectionStarts[i] = builder.Length;
            builder.Append(document.Sections[i].Text);
        }

        var text = builder.ToString();

        // 2. Tokenize once. Each token knows its character range (Offset) in the text, so chunk text is cut from the
        //    original string instead of decoding token IDs back to text: the chunk keeps the exact original characters.
        var tokens = _tokenizer.EncodeToTokens(text, out _);

        var chunks = new List<Chunk>();
        var step = _options.MaxTokens - _options.OverlapTokens;

        // 3. Slide the window. The last window is allowed to be shorter; the loop ends once a window reaches the last token.
        for (var first = 0; first < tokens.Count; first += step)
        {
            var end = Math.Min(first + _options.MaxTokens, tokens.Count); // exclusive

            var charStart = tokens[first].Offset.Start.Value;
            var charEnd = tokens[end - 1].Offset.End.Value;
            var window = text[charStart..charEnd];
            var content = window.Trim();

            // Whitespace-only windows can occur at a section boundary; they carry nothing to retrieve.
            if (content.Length > 0)
            {
                // The chunk takes the heading path of the section its first non-space character is in
                // (a window can start on the blank line between two sections). If the chunk spans two sections,
                // the second heading is lost: a known weakness of the baseline, which the structure strategy fixes.
                var firstChar = charStart + (window.Length - window.TrimStart().Length);
                var section = document.Sections[SectionAt(sectionStarts, firstChar)];

                chunks.Add(new Chunk
                {
                    DocumentId = documentId,
                    Ordinal = chunks.Count,
                    Title = document.Title,
                    HeadingPath = section.HeadingPath,
                    Content = content,
                    TokenCount = end - first,
                    SourceType = document.SourceType,
                    SourceUrl = document.SourceUrl,
                    Page = section.Page,
                });
            }

            if (end == tokens.Count)
            {
                break; // without this, the overlap would produce one more window that is entirely contained in this one
            }
        }

        return chunks;
    }

    // Index of the section containing a character position: the last section that starts at or before it.
    // Array.BinarySearch returns the bitwise complement of the insertion point when there is no exact match.
    private static int SectionAt(int[] sectionStarts, int position)
    {
        var index = Array.BinarySearch(sectionStarts, position);
        return index >= 0 ? index : ~index - 1;
    }
}
