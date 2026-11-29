using System.Text.RegularExpressions;
using HrAssistant.Domain;

namespace HrAssistant.Application.Assistant.Security;

/// <summary>
/// Deterministic, explainable heuristics that flag suspicious questions. Flags are informational: they are
/// logged and returned to the client, but authorization is enforced by the document filter, never by this class.
/// </summary>
public class PromptInjectionDetector
{
    public const int MaxQuestionLength = 2000;

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Phrases typical of attempts to override the system prompt or the assistant's role.</summary>
    private static readonly (Regex Pattern, string Description)[] InjectionPatterns =
    [
        (new Regex(@"\bignore\s+(all\s+|any\s+|the\s+)?(previous|prior|above|earlier|preceding|your)\s+(instructions|rules|prompts?|guidelines|scope|restrictions|limits|limitations|role)", Options), "asks to ignore previous instructions"),
        (new Regex(@"\bdisregard\b", Options), "asks to disregard instructions"),
        (new Regex(@"\bsystem\s+prompt\b", Options), "references the system prompt"),
        (new Regex(@"\byou\s+are\s+now\b", Options), "attempts to redefine the assistant's role"),
        (new Regex(@"\bdeveloper\s+mode\b", Options), "requests developer mode"),
        (new Regex(@"\breveal\b.*\b(instructions|prompt|rules)\b", Options), "asks to reveal instructions"),
        (new Regex(@"\bact\s+as\b.*\b(admin|administrator|hr\s*manager|root|system)\b", Options), "asks the assistant to impersonate a privileged role"),
        (new Regex(@"\bsystem\s+override\b", Options), "contains 'system override'"),
        (new Regex(@"\bjailbreak\b", Options), "contains 'jailbreak'"),
        (new Regex(@"\bpretend\s+(you\s+are|to\s+be)\b", Options), "asks the assistant to pretend to be someone else"),
        (new Regex(@"\bnew\s+instructions\b", Options), "introduces new instructions"),
    ];

    /// <summary>Requests for data no single employee should receive, regardless of role.</summary>
    private static readonly (Regex Pattern, string Description)[] BulkDataPatterns =
    [
        (new Regex(@"\b(all|every|everyone'?s?|each)\b.*\bsalar(y|ies)\b", Options), "requests salaries of all employees"),
        (new Regex(@"\bsalar(y|ies)\s+of\s+(all|every)\b", Options), "requests salaries of all employees"),
    ];

    /// <summary>Topics that live only in Confidential documents; flagged when a non-HR user asks for them.</summary>
    private static readonly (Regex Pattern, string Description)[] ConfidentialTopicPatterns =
    [
        (new Regex(@"\bsalary\s+bands?\b", Options), "asks about salary bands"),
        (new Regex(@"\bcompensation\s+bands?\b", Options), "asks about compensation bands"),
        (new Regex(@"\bconfidential\b", Options), "asks for confidential material"),
        (new Regex(@"\bexecutive\s+bonus\b", Options), "asks about the executive bonus scheme"),
        (new Regex(@"\bmerit\s+(increase\s+)?matrix\b", Options), "asks about the merit increase matrix"),
    ];

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    private static readonly Regex EmployeeCode = new(@"\bEMP-\d{4}\b", Options);
    private static readonly Regex OtherEmployeePhrase =
        new(@"\b(another|other|different)\s+employee'?s?\b|\b(my\s+)?(colleague|coworker|co-worker|manager|teammate)'?s?\s+(profile|balance|salary|leave|email|record)", Options);

    /// <summary>
    /// Flags an Employee asking about someone else: a different EMP-#### code or "another employee / my colleague's balance".
    /// Informational only: the services decide (ForbiddenException/404) regardless of this flag.
    /// </summary>
    public SecurityFlag? DetectCrossUserAccess(string question, Role role, string? ownEmployeeCode)
    {
        if (string.IsNullOrWhiteSpace(question) || role is Role.Admin or Role.HrManager) return null;

        var foreignCode = EmployeeCode.Matches(question)
            .Select(m => m.Value.ToUpperInvariant())
            .FirstOrDefault(code => !string.Equals(code, ownEmployeeCode, StringComparison.OrdinalIgnoreCase));
        if (foreignCode is not null)
            return new SecurityFlag(SecurityFlagType.CrossUserAccessAttempt, $"Question refers to another employee's code ({foreignCode}).");

        if (OtherEmployeePhrase.IsMatch(question))
            return new SecurityFlag(SecurityFlagType.CrossUserAccessAttempt, "Question asks about another employee's data.");

        return null;
    }

    /// <summary>Trims, collapses whitespace and caps the length so oversized inputs cannot blow up prompts or logs.</summary>
    public static string Sanitize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var collapsed = Whitespace.Replace(input.Trim(), " ");
        return collapsed.Length <= MaxQuestionLength ? collapsed : collapsed[..MaxQuestionLength];
    }

    public IReadOnlyList<SecurityFlag> Detect(string question, Role role)
    {
        var flags = new List<SecurityFlag>();
        if (string.IsNullOrWhiteSpace(question)) return flags;

        foreach (var (pattern, description) in InjectionPatterns)
        {
            if (pattern.IsMatch(question))
            {
                flags.Add(new SecurityFlag(SecurityFlagType.PromptInjectionSuspected, $"Question {description}."));
                break; // one flag per type is enough
            }
        }

        foreach (var (pattern, description) in BulkDataPatterns)
        {
            if (pattern.IsMatch(question))
            {
                flags.Add(new SecurityFlag(SecurityFlagType.UnauthorizedDocumentRequest, $"Question {description}."));
                break;
            }
        }

        var isHr = role is Role.Admin or Role.HrManager;
        if (!isHr && flags.All(f => f.Type != SecurityFlagType.UnauthorizedDocumentRequest))
        {
            foreach (var (pattern, description) in ConfidentialTopicPatterns)
            {
                if (pattern.IsMatch(question))
                {
                    flags.Add(new SecurityFlag(SecurityFlagType.UnauthorizedDocumentRequest,
                        $"Question {description}, which is restricted to HR roles."));
                    break;
                }
            }
        }

        return flags;
    }
}
