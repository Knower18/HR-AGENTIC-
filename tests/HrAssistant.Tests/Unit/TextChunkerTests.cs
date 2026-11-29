using HrAssistant.Application.Documents.Ports;
using HrAssistant.Infrastructure.Documents;

namespace HrAssistant.Tests.Unit;

public class TextChunkerTests
{
    private static string Paragraph(int seed, int sentences) =>
        string.Join(" ", Enumerable.Range(0, sentences).Select(i =>
            $"Sentence{seed}x{i} describes the leave rule number {i} that applies to every employee of the company."));

    private static string PageText(int seed, int paragraphs, int sentences) =>
        string.Join("\n\n", Enumerable.Range(0, paragraphs).Select(p => Paragraph(seed * 100 + p, sentences)));

    [Fact]
    public void Chunks_respect_the_maximum_size_and_overlap_within_a_page()
    {
        var chunker = new TextChunker(chunkSize: 400, overlap: 80);
        var page = PageText(seed: 1, paragraphs: 12, sentences: 3);   // ≈ 3,600 chars → several chunks

        var chunks = chunker.Chunk(new ExtractedDocument([new ExtractedPage(1, page)]));

        chunks.Count.Should().BeGreaterThan(3);
        chunks.Should().OnlyContain(c => c.Text.Length <= chunker.MaxSize);
        chunks.Select(c => c.Index).Should().BeEquivalentTo(Enumerable.Range(0, chunks.Count), o => o.WithStrictOrdering());

        for (var i = 1; i < chunks.Count; i++)
        {
            // The start of chunk i (its overlap) must appear at the end of chunk i-1.
            var overlapProbe = chunks[i].Text[..Math.Min(40, chunks[i].Text.Length)];
            chunks[i - 1].Text.Should().EndWith(TailAfterProbe(chunks[i - 1].Text, overlapProbe),
                $"chunk {i} should start with text repeated from the end of chunk {i - 1}");
            chunks[i - 1].Text.Should().Contain(overlapProbe);
        }
    }

    [Fact]
    public void Chunks_never_split_a_word()
    {
        var chunker = new TextChunker(chunkSize: 300, overlap: 60);
        // One huge paragraph with no sentence boundaries forces whitespace-based splitting.
        var words = Enumerable.Range(0, 400).Select(i => $"word{i:0000}").ToList();
        var page = string.Join(" ", words);

        var chunks = chunker.Chunk(new ExtractedDocument([new ExtractedPage(1, page)]));

        chunks.Count.Should().BeGreaterThan(5);
        var vocabulary = words.ToHashSet();
        foreach (var chunk in chunks)
        {
            chunk.Text.Length.Should().BeLessThanOrEqualTo(chunker.MaxSize);
            chunk.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Should().OnlyContain(w => vocabulary.Contains(w), "every token must be a whole word");
        }
    }

    [Fact]
    public void Chunks_keep_the_page_they_start_on_and_do_not_cross_pages()
    {
        var chunker = new TextChunker(chunkSize: 500, overlap: 100);
        var document = new ExtractedDocument(
        [
            new ExtractedPage(1, PageText(seed: 1, paragraphs: 4, sentences: 3)),
            new ExtractedPage(2, PageText(seed: 2, paragraphs: 4, sentences: 3)),
            new ExtractedPage(3, "Short final page.")
        ]);

        var chunks = chunker.Chunk(document);

        chunks.Where(c => c.PageNumber == 1).Should().NotBeEmpty().And.OnlyContain(c => c.Text.Contains("Sentence100x") || c.Text.Contains("Sentence10"));
        chunks.Where(c => c.PageNumber == 1).Should().OnlyContain(c => !c.Text.Contains("Sentence200x"));
        chunks.Where(c => c.PageNumber == 2).Should().NotBeEmpty().And.OnlyContain(c => !c.Text.Contains("Sentence100x"));
        chunks.Should().ContainSingle(c => c.PageNumber == 3).Which.Text.Should().Be("Short final page.");
        chunks.Select(c => c.PageNumber).Should().BeInAscendingOrder();
    }

    [Fact]
    public void Unnumbered_pages_produce_chunks_without_page_numbers()
    {
        var chunker = new TextChunker();
        var chunks = chunker.Chunk(new ExtractedDocument([new ExtractedPage(null, "Just one paragraph.")]));

        chunks.Should().ContainSingle().Which.PageNumber.Should().BeNull();
    }

    private static string TailAfterProbe(string previous, string probe)
    {
        var at = previous.LastIndexOf(probe, StringComparison.Ordinal);
        return at < 0 ? "<probe not found>" : previous[at..];
    }
}
