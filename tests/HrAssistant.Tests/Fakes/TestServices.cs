using HrAssistant.Application.Assistant;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Infrastructure.Ai;
using HrAssistant.Infrastructure.VectorStore;
using HrAssistant.Tests.Integration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HrAssistant.Tests.Fakes;

/// <summary>
/// Wires the RAG fakes into the integration host: OpenAI and Qdrant are replaced by deterministic in-memory
/// implementations, the demo documents are seeded from demo-data/ and ingested by the real worker through the
/// real extractors/chunker, and uploads land in a per-database test storage folder.
/// </summary>
public static class TestServices
{
    public static readonly string DemoDataPath = @"D:\HrAssistant\demo-data";
    public static readonly string StorageRoot = $@"D:\HrAssistant\data\test-storage-{CustomWebApplicationFactory.TestDbName}";

    private static readonly object InitLock = new();
    private static bool _storageReset;

    public static void ConfigureHost(IWebHostBuilder builder)
    {
        ResetStorageOnce();

        builder.UseSetting("Seed:DemoDataPath", DemoDataPath);
        builder.UseSetting("Storage:Root", StorageRoot);
        builder.ConfigureTestServices(ReplaceExternalDependencies);
    }

    private static void ReplaceExternalDependencies(IServiceCollection services)
    {
        services.RemoveAll<IEmbeddingService>();
        services.RemoveAll<IVectorStore>();
        services.RemoveAll<IAnswerGenerator>();
        services.RemoveAll<IAgentChatClient>();
        services.AddSingleton<IEmbeddingService, FakeEmbeddingService>();
        services.AddSingleton<IVectorStore, FakeVectorStore>();
        services.AddSingleton<IAnswerGenerator, FakeAnswerGenerator>();
        services.AddSingleton<IAgentChatClient, FakeAgentChatClient>();   // Phase 4: scripted tool-calling model

        // Keep the database check real; swap the external ones.
        foreach (var descriptor in services
                     .Where(d => d.ServiceType == typeof(IHealthContributor) &&
                                 d.ImplementationType is { } t && (t == typeof(OpenAiHealthContributor) || t == typeof(QdrantHealthContributor)))
                     .ToList())
        {
            services.Remove(descriptor);
        }
        services.AddSingleton<IHealthContributor>(new FakeHealthContributor("qdrant"));
        services.AddSingleton<IHealthContributor>(new FakeHealthContributor("openai"));
    }

    private static void ResetStorageOnce()
    {
        lock (InitLock)
        {
            if (_storageReset) return;
            if (Directory.Exists(StorageRoot)) Directory.Delete(StorageRoot, recursive: true);
            _storageReset = true;
        }
    }
}
