using System.Net;
using System.Net.Http.Json;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;

namespace HrAssistant.Tests.Integration;

/// <summary>Scenario 10: Qdrant becomes unavailable → a meaningful 503, never a 500 and never a fabricated answer.</summary>
public class VectorStoreOutageTests : ApiTestBase
{
    public VectorStoreOutageTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Vector_store_outage_is_reported_as_503_for_ask_and_chat()
    {
        var hr = await CreateAuthenticatedClientAsync("hr.manager@demo-hr.local", "Manager123!");
        await DocumentTestHelpers.WaitForDocumentsReadyAsync(hr, Json, DocumentTestHelpers.DemoDocumentCount);
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");
        var store = (FakeVectorStore)Factory.Services.GetRequiredService<IVectorStore>();

        store.SimulateOutage = true;
        try
        {
            var ask = await sara.PostAsJsonAsync("/api/assistant/ask", new { question = "How many annual leave days are employees entitled to?" });
            ask.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            ask.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            (await ask.Content.ReadAsStringAsync()).Should().Contain("Vector store unavailable");

            // The agent's search tool goes through the same RagService, so chat degrades the same way.
            var chat = await sara.PostAsJsonAsync("/api/assistant/chat", new { message = "What is the sick leave policy?" });
            chat.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            (await chat.Content.ReadAsStringAsync()).Should().Contain("unavailable");
        }
        finally
        {
            store.SimulateOutage = false;
        }

        // Service recovers without a restart.
        var again = await sara.PostAsJsonAsync("/api/assistant/ask", new { question = "How many annual leave days are employees entitled to?" });
        again.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
