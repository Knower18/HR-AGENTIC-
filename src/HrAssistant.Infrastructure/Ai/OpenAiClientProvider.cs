using System.ClientModel;
using HrAssistant.Domain.Exceptions;
using Microsoft.Extensions.Options;
using OpenAI;

namespace HrAssistant.Infrastructure.Ai;

/// <summary>
/// One lazily-created <see cref="OpenAIClient"/> for the process. Created lazily so the API still boots
/// (and reports "openai: Unhealthy") when no key is configured; callers get a 503 instead of a crash.
/// </summary>
public sealed class OpenAiClientProvider
{
    private readonly Lazy<OpenAIClient> _client;

    public OpenAiClientProvider(IOptions<OpenAiOptions> options)
    {
        Options = options.Value;
        _client = new Lazy<OpenAIClient>(() =>
        {
            if (!Options.IsConfigured)
                throw new DependencyUnavailableException("AI service", new InvalidOperationException("OPENAI_API_KEY is not configured."));

            return new OpenAIClient(new ApiKeyCredential(Options.ApiKey!), new OpenAIClientOptions
            {
                NetworkTimeout = TimeSpan.FromSeconds(Math.Max(5, Options.TimeoutSeconds))
            });
        });
    }

    public OpenAiOptions Options { get; }

    public OpenAIClient Client => _client.Value;

    /// <summary>Translates SDK/transport failures into the 503 the API contract promises. Caller cancellation is passed through.</summary>
    public static async Task<T> GuardAsync<T>(Func<Task<T>> call, CancellationToken ct)
    {
        try
        {
            return await call();
        }
        catch (ClientResultException ex)
        {
            throw new DependencyUnavailableException("AI service", new InvalidOperationException($"OpenAI returned HTTP {ex.Status}: {ex.Message}"));
        }
        catch (HttpRequestException ex)
        {
            throw new DependencyUnavailableException("AI service", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new DependencyUnavailableException("AI service", new TimeoutException("OpenAI request timed out.", ex));
        }
    }
}
