namespace HrAssistant.Application.Documents.Ports;

/// <summary>Text → dense vector. Implementations must throw <c>DependencyUnavailableException("AI service")</c> on transport failures.</summary>
public interface IEmbeddingService
{
    /// <summary>Returns one vector per input, in the same order.</summary>
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}
