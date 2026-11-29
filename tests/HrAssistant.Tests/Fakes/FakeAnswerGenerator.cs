using HrAssistant.Application.Assistant;

namespace HrAssistant.Tests.Fakes;

/// <summary>
/// Stand-in for the LLM: cites source 1, reports a conflict when the evidence contains both the handbook's
/// "21 working days" and the leave policy's "24 working days", and insufficient information when there is no evidence.
/// </summary>
public class FakeAnswerGenerator : IAnswerGenerator
{
    public const string HandbookPhrase = "21 working days";
    public const string LeavePolicyPhrase = "24 working days";

    public Task<RagAnswer> GenerateAsync(string question, IReadOnlyList<EvidenceChunk> evidence, CancellationToken ct = default)
    {
        if (evidence.Count == 0)
        {
            return Task.FromResult(new RagAnswer(
                "The available HR documents do not contain this information.",
                [], InsufficientInformation: true, ConflictDetected: false, ConflictExplanation: null));
        }

        var handbook = evidence.FirstOrDefault(e => e.Text.Contains(HandbookPhrase, StringComparison.OrdinalIgnoreCase));
        var leavePolicy = evidence.FirstOrDefault(e => e.Text.Contains(LeavePolicyPhrase, StringComparison.OrdinalIgnoreCase));

        if (handbook is not null && leavePolicy is not null)
        {
            return Task.FromResult(new RagAnswer(
                $"The sources disagree: {handbook.DocumentName} states 21 working days [{handbook.Index}] while {leavePolicy.DocumentName} states 24 working days [{leavePolicy.Index}]. Please confirm with HR.",
                [handbook.Index, leavePolicy.Index],
                InsufficientInformation: false,
                ConflictDetected: true,
                ConflictExplanation: $"{handbook.DocumentName} and {leavePolicy.DocumentName} give different annual leave entitlements."));
        }

        var first = evidence[0];
        var excerpt = first.Text.Length > 160 ? first.Text[..160] : first.Text;
        return Task.FromResult(new RagAnswer(
            $"According to {first.DocumentName} [1]: {excerpt}",
            [1], InsufficientInformation: false, ConflictDetected: false, ConflictExplanation: null));
    }
}
