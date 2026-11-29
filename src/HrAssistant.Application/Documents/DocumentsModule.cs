using HrAssistant.Application.Assistant;
using HrAssistant.Application.Assistant.Security;
using Microsoft.Extensions.DependencyInjection;

namespace HrAssistant.Application.Documents;

public static class DocumentsModule
{
    /// <summary>
    /// Documents + RAG assistant services (Phase 3). Ports (IVectorStore, IEmbeddingService, IAnswerGenerator,
    /// ITextExtractor, ITextChunker, IDocumentStorage, IDocumentIngestionQueue) and the RagOptions/StorageOptions
    /// bindings are provided by Infrastructure.
    /// </summary>
    public static IServiceCollection AddDocumentsModule(this IServiceCollection services)
    {
        services.AddScoped<DocumentAuthorizationService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<DocumentIngestionService>();
        services.AddSingleton<PromptInjectionDetector>();
        services.AddScoped<RagService>();
        return services;
    }
}
