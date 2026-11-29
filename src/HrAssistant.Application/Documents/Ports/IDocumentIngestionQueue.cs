namespace HrAssistant.Application.Documents.Ports;

/// <summary>Hands a document id to the background ingestion worker. Enqueueing is fire-and-forget and never blocks.</summary>
public interface IDocumentIngestionQueue
{
    void Enqueue(Guid documentId);
}
