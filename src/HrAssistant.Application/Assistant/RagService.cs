using HrAssistant.Application.Assistant.Security;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Application.Documents;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HrAssistant.Application.Assistant;

/// <summary>
/// Retrieval-augmented answering over the caller's authorised documents. The permission filter is applied
/// BEFORE retrieval (SQL → vector-store filter) and re-checked AFTER (every hit must belong to the authorised
/// set), so a model, a prompt or a stale index can never widen access. Phase 4's agent reuses
/// <see cref="AskAsync"/> as the <c>search_hr_policies</c> tool.
/// </summary>
public class RagService
{
    public const string InsufficientInformationAnswer =
        "I could not find this information in the HR documents available to you. Please contact the HR Department for help.";

    private const int SnippetLength = 240;

    private readonly ICurrentUser _currentUser;
    private readonly DocumentAuthorizationService _authorization;
    private readonly PromptInjectionDetector _detector;
    private readonly IEmbeddingService _embeddings;
    private readonly IVectorStore _vectorStore;
    private readonly IAnswerGenerator _generator;
    private readonly RagOptions _options;
    private readonly ILogger<RagService> _logger;

    public RagService(
        ICurrentUser currentUser,
        DocumentAuthorizationService authorization,
        PromptInjectionDetector detector,
        IEmbeddingService embeddings,
        IVectorStore vectorStore,
        IAnswerGenerator generator,
        IOptions<RagOptions> options,
        ILogger<RagService> logger)
    {
        _currentUser = currentUser;
        _authorization = authorization;
        _detector = detector;
        _embeddings = embeddings;
        _vectorStore = vectorStore;
        _generator = generator;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AskResponse> AskAsync(AskRequest request, CancellationToken ct = default)
    {
        // 1. Sanitize + heuristic security flags (informational; never a security boundary)
        var question = PromptInjectionDetector.Sanitize(request.Question);
        if (question.Length == 0)
            throw new ValidationException("question", "question is required.");

        var flags = _detector.Detect(question, _currentUser.Role);
        foreach (var flag in flags)
            _logger.LogWarning("Security flag {FlagType} for user {UserId} ({Role}): {Detail}", flag.Type, _currentUser.UserId, _currentUser.Role, flag.Detail);

        // 2. Authorised documents, decided in SQL before any retrieval
        var authorized = await _authorization.GetAuthorizedDocumentIdsAsync(ct);
        if (authorized.Count == 0)
            return InsufficientInformation(flags);

        // 3. Embed the question and search with the document + role filter pushed into the store
        var vector = await GuardAi(async () => (await _embeddings.EmbedAsync([question], ct))[0]);
        var filter = new VectorSearchFilter(authorized.ToList(), _currentUser.Role);
        var candidateCount = Math.Max(_options.TopK, _options.CandidateCount);
        var hits = await GuardVectorStore(() => _vectorStore.SearchAsync(vector, filter, candidateCount, ct));

        // 4. Defence in depth: never trust the store's filter alone
        var leaked = hits.Where(h => !authorized.Contains(h.DocumentId)).ToList();
        if (leaked.Count > 0)
        {
            _logger.LogWarning("Dropped {Count} vector hits outside the authorised set for user {UserId}: {DocumentIds}",
                leaked.Count, _currentUser.UserId, leaked.Select(h => h.DocumentId).Distinct());
        }

        // Per-document cap (diversity): a long policy must not crowd out a second document that states a
        // different rule — otherwise a conflict between policies would never reach the model.
        var evidence = SelectDiverse(hits
                .Where(h => authorized.Contains(h.DocumentId) && h.Score >= _options.MinScore)
                .OrderByDescending(h => h.Score), _options.TopK, Math.Max(1, _options.MaxChunksPerDocument))
            .Select((h, i) => new EvidenceChunk(i + 1, h.DocumentId, h.DocumentName, h.PageNumber, h.Text, h.Score))
            .ToList();

        if (evidence.Count == 0)
            return InsufficientInformation(flags);

        // 5. Generate and validate citations
        var answer = await GuardAi(() => _generator.GenerateAsync(question, evidence, ct));

        var citations = answer.CitedSourceIndexes
            .Where(i => i >= 1 && i <= evidence.Count)
            .Distinct()
            .OrderBy(i => i)
            .Select(i => evidence[i - 1])
            .Select(e => new Citation(e.Index, e.DocumentId, e.DocumentName, e.PageNumber, Snippet(e.Text), e.Score))
            .ToList();

        var answerText = string.IsNullOrWhiteSpace(answer.Answer) ? InsufficientInformationAnswer : answer.Answer.Trim();

        return new AskResponse(
            answerText,
            citations,
            answer.InsufficientInformation,
            answer.ConflictDetected,
            answer.ConflictDetected ? answer.ConflictExplanation : null,
            flags);
    }

    /// <summary>Takes hits in score order, allowing at most <paramref name="maxPerDocument"/> per document, up to <paramref name="topK"/>.</summary>
    public static List<VectorHit> SelectDiverse(IEnumerable<VectorHit> orderedHits, int topK, int maxPerDocument)
    {
        var perDocument = new Dictionary<Guid, int>();
        var selected = new List<VectorHit>();
        foreach (var hit in orderedHits)
        {
            if (selected.Count >= topK) break;
            var count = perDocument.GetValueOrDefault(hit.DocumentId);
            if (count >= maxPerDocument) continue;
            perDocument[hit.DocumentId] = count + 1;
            selected.Add(hit);
        }
        return selected;
    }

    private static AskResponse InsufficientInformation(IReadOnlyList<SecurityFlag> flags) =>
        new(InsufficientInformationAnswer, [], InsufficientInformation: true, ConflictDetected: false, ConflictExplanation: null, flags);

    private static string Snippet(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= SnippetLength ? trimmed : trimmed[..SnippetLength].TrimEnd() + "…";
    }

    /// <summary>Any unexpected failure of the embedding/LLM adapters surfaces as a 503 "AI service unavailable".</summary>
    private static async Task<T> GuardAi<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is not DomainException and not OperationCanceledException)
        {
            throw new DependencyUnavailableException("AI service", ex);
        }
    }

    private static async Task<T> GuardVectorStore<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is not DomainException and not OperationCanceledException)
        {
            throw new DependencyUnavailableException("Vector store", ex);
        }
    }
}
