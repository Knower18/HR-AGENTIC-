namespace HrAssistant.Domain.Entities;

public class DocumentChunk
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public HrDocument? Document { get; set; }
    public int ChunkIndex { get; set; }
    public int? PageNumber { get; set; }
    public string Text { get; set; } = string.Empty;
    /// <summary>Id of the point in the Qdrant collection holding this chunk's embedding.</summary>
    public Guid QdrantPointId { get; set; }
}
