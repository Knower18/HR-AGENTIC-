namespace HrAssistant.Application.Assistant;

/// <summary>A retrieved chunk as shown to the model. <see cref="Index"/> is 1-based and is what the model cites.</summary>
public record EvidenceChunk(int Index, Guid DocumentId, string DocumentName, int? PageNumber, string Text, float Score);

/// <summary>Structured model output. <see cref="CitedSourceIndexes"/> refer to <see cref="EvidenceChunk.Index"/> and are validated by the caller.</summary>
public record RagAnswer(
    string Answer,
    IReadOnlyList<int> CitedSourceIndexes,
    bool InsufficientInformation,
    bool ConflictDetected,
    string? ConflictExplanation);

/// <summary>LLM port: answers a question strictly from the evidence. Throws <c>DependencyUnavailableException("AI service")</c> on transport failures.</summary>
public interface IAnswerGenerator
{
    Task<RagAnswer> GenerateAsync(string question, IReadOnlyList<EvidenceChunk> evidence, CancellationToken ct = default);
}
