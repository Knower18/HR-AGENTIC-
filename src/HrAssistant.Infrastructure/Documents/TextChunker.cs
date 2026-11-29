using System.Text;
using System.Text.RegularExpressions;
using HrAssistant.Application.Documents;
using HrAssistant.Application.Documents.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HrAssistant.Infrastructure.Documents;

/// <summary>
/// Splits page text into overlapping chunks:
///  * units are paragraphs (blank-line separated); paragraphs longer than the target are split into sentences,
///    and sentences longer than the target at a whitespace boundary, so a chunk never ends mid-word;
///  * units are packed until the chunk reaches <c>ChunkSize</c> (soft target) and never beyond <c>MaxSize</c>;
///  * the last <c>ChunkOverlap</c> characters (word-aligned) of a chunk are repeated at the start of the next;
///  * chunks never cross a page boundary, so every chunk carries the page it starts on.
/// </summary>
public partial class TextChunker : ITextChunker
{
    [GeneratedRegex(@"\n[ \t]*\n+", RegexOptions.CultureInvariant)]
    private static partial Regex ParagraphSeparator();

    [GeneratedRegex(@"(?<=[.!?])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundary();

    [ActivatorUtilitiesConstructor]
    public TextChunker(IOptions<RagOptions> options) : this(options.Value.ChunkSize, options.Value.ChunkOverlap) { }

    public TextChunker() : this(1200, 200) { }

    /// <summary>Explicit sizes (used by unit tests).</summary>
    public TextChunker(int chunkSize, int overlap)
    {
        if (chunkSize < 100) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        if (overlap < 0 || overlap >= chunkSize) throw new ArgumentOutOfRangeException(nameof(overlap));

        ChunkSize = chunkSize;
        MaxSize = chunkSize + chunkSize / 3;   // 1,200 → 1,600
        Overlap = overlap;
    }

    public int ChunkSize { get; }
    public int MaxSize { get; }
    public int Overlap { get; }

    public IReadOnlyList<TextChunk> Chunk(ExtractedDocument document)
    {
        var chunks = new List<TextChunk>();

        foreach (var page in document.Pages)
        {
            var current = new StringBuilder();
            var hasNewContent = false;

            void Emit()
            {
                var text = current.ToString().Trim();
                if (text.Length > 0) chunks.Add(new TextChunk(chunks.Count, page.PageNumber, text));

                current.Clear();
                current.Append(TailOverlap(text));
                hasNewContent = false;
            }

            foreach (var unit in SplitIntoUnits(page.Text))
            {
                var separator = current.Length == 0 ? string.Empty : unit.StartsParagraph ? "\n\n" : " ";

                // Would overflow the hard limit: close the current chunk first (unless it only holds overlap text).
                if (hasNewContent && current.Length + separator.Length + unit.Text.Length > MaxSize)
                    Emit();

                if (current.Length == 0) separator = string.Empty;
                current.Append(separator).Append(unit.Text);
                hasNewContent = true;

                if (current.Length >= ChunkSize)
                    Emit();
            }

            if (hasNewContent) Emit();
        }

        return chunks;
    }

    private readonly record struct Unit(string Text, bool StartsParagraph);

    /// <summary>Paragraph → sentence → word-boundary pieces, each at most <see cref="ChunkSize"/> characters.</summary>
    private IEnumerable<Unit> SplitIntoUnits(string pageText)
    {
        var normalized = pageText.Replace("\r\n", "\n").Replace('\r', '\n');

        foreach (var rawParagraph in ParagraphSeparator().Split(normalized))
        {
            var paragraph = rawParagraph.Trim();
            if (paragraph.Length == 0) continue;

            if (paragraph.Length <= ChunkSize)
            {
                yield return new Unit(paragraph, StartsParagraph: true);
                continue;
            }

            var first = true;
            foreach (var sentence in SentenceBoundary().Split(paragraph))
            {
                var trimmed = sentence.Trim();
                if (trimmed.Length == 0) continue;

                foreach (var piece in SplitAtWhitespace(trimmed, ChunkSize))
                {
                    yield return new Unit(piece, StartsParagraph: first);
                    first = false;
                }
            }
        }
    }

    /// <summary>Cuts text into pieces of at most <paramref name="maxLength"/> characters at whitespace (never mid-word when possible).</summary>
    private static IEnumerable<string> SplitAtWhitespace(string text, int maxLength)
    {
        var position = 0;
        while (text.Length - position > maxLength)
        {
            var window = text.AsSpan(position, maxLength);
            var cut = window.LastIndexOfAny(' ', '\n', '\t');
            if (cut <= 0) cut = maxLength;   // a single token longer than the limit: unavoidable hard cut

            yield return text.Substring(position, cut).Trim();
            position += cut;
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
        }

        var rest = text[position..].Trim();
        if (rest.Length > 0) yield return rest;
    }

    /// <summary>The last <see cref="Overlap"/> characters of a chunk, moved forward to the next whitespace so it starts on a whole word.</summary>
    private string TailOverlap(string chunkText)
    {
        if (Overlap == 0 || chunkText.Length <= Overlap) return string.Empty;

        var start = chunkText.Length - Overlap;
        var boundary = chunkText.IndexOfAny([' ', '\n', '\t'], start);
        if (boundary < 0) return string.Empty;

        return chunkText[(boundary + 1)..].TrimStart();
    }
}
