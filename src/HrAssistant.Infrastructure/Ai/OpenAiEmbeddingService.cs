using HrAssistant.Application.Documents.Ports;
using Microsoft.Extensions.Logging;
using OpenAI.Embeddings;

namespace HrAssistant.Infrastructure.Ai;

public class OpenAiEmbeddingService : IEmbeddingService
{
    private readonly OpenAiClientProvider _provider;
    private readonly ILogger<OpenAiEmbeddingService> _logger;

    public OpenAiEmbeddingService(OpenAiClientProvider provider, ILogger<OpenAiEmbeddingService> logger)
    {
        _provider = provider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        if (texts.Count == 0) return [];

        var options = _provider.Options;
        var client = _provider.Client.GetEmbeddingClient(options.EmbeddingModel);

        var collection = await OpenAiClientProvider.GuardAsync(async () =>
        {
            var result = await client.GenerateEmbeddingsAsync(texts, new EmbeddingGenerationOptions { Dimensions = options.EmbeddingDimensions }, ct);
            return result.Value;
        }, ct);

        _logger.LogDebug("Embedded {Count} texts with {Model} ({Tokens} tokens)", texts.Count, options.EmbeddingModel, collection.Usage?.TotalTokenCount);

        // The API returns embeddings with an index; order them explicitly rather than trusting response order.
        return collection
            .OrderBy(e => e.Index)
            .Select(e => e.ToFloats().ToArray())
            .ToList();
    }
}
