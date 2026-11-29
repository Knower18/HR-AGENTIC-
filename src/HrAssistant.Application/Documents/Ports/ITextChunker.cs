namespace HrAssistant.Application.Documents.Ports;

/// <summary>A piece of a document small enough to embed. <see cref="PageNumber"/> is the page where the chunk starts.</summary>
public record TextChunk(int Index, int? PageNumber, string Text);

public interface ITextChunker
{
    IReadOnlyList<TextChunk> Chunk(ExtractedDocument document);
}
