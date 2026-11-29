using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HrAssistant.Application.Documents;

/// <summary>
/// The ingestion pipeline for one document: extract → chunk → embed → upsert vectors → save chunk rows.
/// Called by the background worker (Infrastructure) with a fresh DI scope per job. Any failure leaves the
/// document in status Failed with a message, so HR can fix the file and POST /documents/{id}/reindex.
/// </summary>
public class DocumentIngestionService
{
    private readonly IAppDbContext _db;
    private readonly IDocumentStorage _storage;
    private readonly ITextExtractor _extractor;
    private readonly ITextChunker _chunker;
    private readonly IEmbeddingService _embeddings;
    private readonly IVectorStore _vectorStore;
    private readonly RagOptions _options;
    private readonly ILogger<DocumentIngestionService> _logger;

    public DocumentIngestionService(
        IAppDbContext db,
        IDocumentStorage storage,
        ITextExtractor extractor,
        ITextChunker chunker,
        IEmbeddingService embeddings,
        IVectorStore vectorStore,
        IOptions<RagOptions> options,
        ILogger<DocumentIngestionService> logger)
    {
        _db = db;
        _storage = storage;
        _extractor = extractor;
        _chunker = chunker;
        _embeddings = embeddings;
        _vectorStore = vectorStore;
        _options = options.Value;
        _logger = logger;
    }

    public async Task IngestAsync(Guid documentId, CancellationToken ct = default)
    {
        var document = await _db.HrDocuments.FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (document is null)
        {
            _logger.LogWarning("Ingestion skipped: document {DocumentId} no longer exists", documentId);
            return;
        }

        document.Status = DocumentStatus.Processing;
        document.ErrorMessage = null;
        await _db.SaveChangesAsync(ct);

        var started = DateTime.UtcNow;
        try
        {
            // 1. Extract page text
            ExtractedDocument extracted;
            await using (var content = _storage.OpenRead(document.StoragePath))
            {
                extracted = await _extractor.ExtractAsync(content, document.FileName, document.ContentType, ct);
            }

            // 2. Chunk
            var chunks = _chunker.Chunk(extracted);
            if (chunks.Count == 0)
                throw new InvalidOperationException("No text could be extracted from the file.");

            // 3. Embed (batched)
            var vectors = await EmbedInBatchesAsync(chunks.Select(c => c.Text).ToList(), ct);

            // 4. Replace vectors in the store
            var allowedRoles = document.GetAllowedRoles().Select(r => r.ToString()).ToList();
            var points = chunks.Select((chunk, i) => new VectorPoint(
                PointId: Guid.NewGuid(),
                Vector: vectors[i],
                DocumentId: document.Id,
                DocumentName: document.Name,
                Category: document.Category.ToString(),
                Confidentiality: document.ConfidentialityLevel.ToString(),
                AllowedRoles: allowedRoles,
                ChunkIndex: chunk.Index,
                PageNumber: chunk.PageNumber,
                Text: chunk.Text)).ToList();

            await _vectorStore.EnsureCollectionAsync(ct);
            await _vectorStore.DeleteByDocumentAsync(document.Id, ct);
            await _vectorStore.UpsertAsync(points, ct);

            // 5. Replace chunk rows (kept in SQL for auditing, re-indexing and citation lookup)
            await _db.DocumentChunks.Where(c => c.DocumentId == document.Id).ExecuteDeleteAsync(ct);
            _db.DocumentChunks.AddRange(points.Select(p => new DocumentChunk
            {
                DocumentId = document.Id,
                ChunkIndex = p.ChunkIndex,
                PageNumber = p.PageNumber,
                Text = p.Text,
                QdrantPointId = p.PointId
            }));

            document.Status = DocumentStatus.Ready;
            document.PageCount = extracted.PageCount;
            document.ChunkCount = points.Count;
            document.ErrorMessage = null;
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation(
                "Ingested document {DocumentId} '{DocumentName}': {Pages} pages, {Chunks} chunks in {ElapsedMs} ms",
                document.Id, document.Name, extracted.Pages.Count, points.Count, (DateTime.UtcNow - started).TotalMilliseconds);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutdown: leave the row in Processing; the worker re-queues it on the next start.
            throw;
        }
        catch (Exception ex)
        {
            document.Status = DocumentStatus.Failed;
            document.ErrorMessage = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            await _db.SaveChangesAsync(CancellationToken.None);

            _logger.LogError(ex, "Ingestion failed for document {DocumentId} '{DocumentName}' ({FileName})",
                document.Id, document.Name, document.FileName);
        }
    }

    private async Task<List<float[]>> EmbedInBatchesAsync(List<string> texts, CancellationToken ct)
    {
        var batchSize = Math.Max(1, _options.EmbeddingBatchSize);
        var result = new List<float[]>(texts.Count);
        for (var offset = 0; offset < texts.Count; offset += batchSize)
        {
            var batch = texts.Skip(offset).Take(batchSize).ToList();
            result.AddRange(await _embeddings.EmbedAsync(batch, ct));
        }
        return result;
    }
}
