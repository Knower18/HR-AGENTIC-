namespace HrAssistant.Infrastructure.VectorStore;

/// <summary>Bound from the "Qdrant" configuration section.</summary>
public class QdrantOptions
{
    public const string SectionName = "Qdrant";

    public string Host { get; set; } = "localhost";
    public int GrpcPort { get; set; } = 6334;
    public int HttpPort { get; set; } = 6333;
    public string Collection { get; set; } = "hr_documents";
    public int VectorSize { get; set; } = 1536;
    public int TimeoutSeconds { get; set; } = 30;
}
