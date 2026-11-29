using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Documents;
using HrAssistant.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HrAssistant.Infrastructure.Ingestion;

/// <summary>
/// Single background consumer of <see cref="DocumentIngestionQueue"/>. Each job runs in its own DI scope
/// (own DbContext). On startup it re-queues documents left in Pending/Processing by a previous run.
/// Nothing thrown by a job can stop the loop.
/// </summary>
public class DocumentIngestionWorker : BackgroundService
{
    private readonly DocumentIngestionQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DocumentIngestionWorker> _logger;

    public DocumentIngestionWorker(DocumentIngestionQueue queue, IServiceScopeFactory scopeFactory, ILogger<DocumentIngestionWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();   // let the host finish starting before we touch the database
        await RequeueUnfinishedAsync(stoppingToken);

        await foreach (var documentId in _queue.DequeueAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var ingestion = scope.ServiceProvider.GetRequiredService<DocumentIngestionService>();
                await ingestion.IngestAsync(documentId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // IngestAsync already records failures on the document; this catches anything outside it (e.g. DB down).
                _logger.LogError(ex, "Ingestion job for document {DocumentId} crashed", documentId);
            }
        }

        _logger.LogInformation("Document ingestion worker stopped");
    }

    private async Task RequeueUnfinishedAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var unfinished = await db.HrDocuments
                .Where(d => d.Status == DocumentStatus.Pending || d.Status == DocumentStatus.Processing)
                .Select(d => d.Id)
                .ToListAsync(ct);

            foreach (var id in unfinished) _queue.Enqueue(id);

            if (unfinished.Count > 0)
                _logger.LogInformation("Re-queued {Count} unfinished document(s) for ingestion", unfinished.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not re-queue unfinished documents at startup");
        }
    }
}
