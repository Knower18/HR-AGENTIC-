using System.Net.Http.Json;
using System.Text.Json;
using HrAssistant.Application.Documents;
using HrAssistant.Domain;

namespace HrAssistant.Tests.Integration;

public static class DocumentTestHelpers
{
    public const string ConfidentialDocumentName = "Compensation Bands and Salary Review Policy";
    public const int DemoDocumentCount = 9;

    /// <summary>Polls GET /api/documents (as HR) until every document is Ready or Failed; fails the test on Failed or timeout.</summary>
    public static async Task<List<HrDocumentDto>> WaitForDocumentsReadyAsync(HttpClient hrClient, JsonSerializerOptions json, int expectedCount, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(120));
        List<HrDocumentDto> documents = [];

        while (DateTime.UtcNow < deadline)
        {
            documents = await hrClient.GetFromJsonAsync<List<HrDocumentDto>>("/api/documents", json) ?? [];

            var failed = documents.Where(d => d.Status == DocumentStatus.Failed).ToList();
            failed.Should().BeEmpty("ingestion must not fail: " + string.Join("; ", failed.Select(f => $"{f.Name}: {f.ErrorMessage}")));

            if (documents.Count >= expectedCount && documents.All(d => d.Status == DocumentStatus.Ready))
                return documents;

            await Task.Delay(500);
        }

        throw new TimeoutException("Documents were not ingested in time: " +
            string.Join(", ", documents.Select(d => $"{d.Name}={d.Status}")));
    }
}
