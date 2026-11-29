using HrAssistant.Application.Assistant;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Documents;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Infrastructure.Ai;
using HrAssistant.Infrastructure.Documents;
using HrAssistant.Infrastructure.Identity;
using HrAssistant.Infrastructure.Ingestion;
using HrAssistant.Infrastructure.Persistence;
using HrAssistant.Infrastructure.Services;
using HrAssistant.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Qdrant.Client;

namespace HrAssistant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings__Default is not configured (see .env.example).");

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<DbSeeder>();
        services.AddScoped<DemoDocumentSeeder>();

        services.AddDocumentPipeline(configuration);
        services.AddOpenAi(configuration);
        services.AddQdrant(configuration);

        services.AddScoped<IHealthContributor, DatabaseHealthContributor>();
        services.AddSingleton<IHealthContributor, QdrantHealthContributor>();
        services.AddSingleton<IHealthContributor, OpenAiHealthContributor>();

        return services;
    }

    /// <summary>File storage, text extraction, chunking and the background ingestion queue/worker.</summary>
    private static IServiceCollection AddDocumentPipeline(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<RagOptions>(configuration.GetSection(RagOptions.SectionName));

        services.AddSingleton<IDocumentStorage, FileSystemDocumentStorage>();
        services.AddSingleton<ITextExtractor>(_ => CompositeTextExtractor.CreateDefault());
        services.AddSingleton<ITextChunker, TextChunker>();

        services.AddSingleton<DocumentIngestionQueue>();
        services.AddSingleton<IDocumentIngestionQueue>(sp => sp.GetRequiredService<DocumentIngestionQueue>());
        services.AddHostedService<DocumentIngestionWorker>();

        return services;
    }

    private static IServiceCollection AddOpenAi(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OpenAiOptions>(configuration.GetSection(OpenAiOptions.SectionName));
        // The key may come from OpenAi:ApiKey or, more commonly, the OPENAI_API_KEY environment variable (.env).
        services.PostConfigure<OpenAiOptions>(o =>
        {
            if (string.IsNullOrWhiteSpace(o.ApiKey))
                o.ApiKey = configuration[OpenAiOptions.ApiKeyEnvironmentVariable];
        });

        services.AddSingleton<OpenAiClientProvider>();
        services.AddSingleton<IEmbeddingService, OpenAiEmbeddingService>();
        services.AddSingleton<IAnswerGenerator, OpenAiAnswerGenerator>();
        services.AddSingleton<IAgentChatClient, OpenAiAgentChatClient>();
        return services;
    }

    private static IServiceCollection AddQdrant(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<QdrantOptions>(configuration.GetSection(QdrantOptions.SectionName));
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<QdrantOptions>>().Value;
            return new QdrantClient(o.Host, o.GrpcPort, https: false, grpcTimeout: TimeSpan.FromSeconds(o.TimeoutSeconds));
        });
        services.AddSingleton<IVectorStore, QdrantVectorStore>();
        return services;
    }
}
