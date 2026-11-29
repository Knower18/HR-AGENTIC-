using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Infrastructure.Ingestion;

/// <summary>
/// In-process, unbounded queue of document ids awaiting ingestion. A document that is already waiting is not
/// queued twice (e.g. seeder + startup sweep); a document being processed can be queued again (reindex).
/// </summary>
public sealed class DocumentIngestionQueue : IDocumentIngestionQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<Guid, byte> _waiting = new();

    public int WaitingCount => _waiting.Count;

    public void Enqueue(Guid documentId)
    {
        if (_waiting.TryAdd(documentId, 0))
            _channel.Writer.TryWrite(documentId);
    }

    public async IAsyncEnumerable<Guid> DequeueAllAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var documentId in _channel.Reader.ReadAllAsync(ct))
        {
            _waiting.TryRemove(documentId, out _);
            yield return documentId;
        }
    }
}
