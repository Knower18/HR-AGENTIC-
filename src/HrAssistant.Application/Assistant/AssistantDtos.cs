namespace HrAssistant.Application.Assistant;

public record AskRequest(string? Question);

public record Citation(int SourceIndex, Guid DocumentId, string DocumentName, int? PageNumber, string Snippet, float Score);

public enum SecurityFlagType { PromptInjectionSuspected, UnauthorizedDocumentRequest, CrossUserAccessAttempt }

public record SecurityFlag(SecurityFlagType Type, string Detail);

public record AskResponse(
    string Answer,
    IReadOnlyList<Citation> Citations,
    bool InsufficientInformation,
    bool ConflictDetected,
    string? ConflictExplanation,
    IReadOnlyList<SecurityFlag> SecurityFlags);
