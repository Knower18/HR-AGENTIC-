using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using HrAssistant.Application.Documents;
using HrAssistant.Domain;

namespace HrAssistant.Tests.Integration;

public class DocumentTests : ApiTestBase
{
    public DocumentTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Hr_sees_all_demo_documents_and_employees_cannot_list_documents_at_all()
    {
        var hr = await CreateAuthenticatedClientAsync("hr.manager@demo-hr.local", "Manager123!");
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        var all = await DocumentTestHelpers.WaitForDocumentsReadyAsync(hr, Json, DocumentTestHelpers.DemoDocumentCount);
        var hrVisible = all.Where(d => d.Name.StartsWith("Test upload") == false).ToList();

        hrVisible.Should().HaveCountGreaterThanOrEqualTo(DocumentTestHelpers.DemoDocumentCount);
        hrVisible.Should().Contain(d => d.Name == DocumentTestHelpers.ConfidentialDocumentName);
        hrVisible.Should().OnlyContain(d => d.ChunkCount > 0);
        hrVisible.Where(d => d.FileName.EndsWith(".pdf")).Should().OnlyContain(d => d.PageCount > 0, "PDFs have numbered pages");

        // Document management is an HR feature: employees get documents only through the role-filtered assistant.
        var employeeList = await sara.GetAsync("/api/documents");
        employeeList.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        employeeList.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Employee_cannot_download_or_inspect_any_document()
    {
        var hr = await CreateAuthenticatedClientAsync("hr.manager@demo-hr.local", "Manager123!");
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        var all = await DocumentTestHelpers.WaitForDocumentsReadyAsync(hr, Json, DocumentTestHelpers.DemoDocumentCount);
        var confidential = all.Single(d => d.Name == DocumentTestHelpers.ConfidentialDocumentName);
        var shared = all.First(d => d.AllowedRoles.Contains(Role.Employee));

        foreach (var doc in new[] { confidential, shared })
        {
            var download = await sara.GetAsync($"/api/documents/{doc.Id}/download");
            download.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"employees must not download '{doc.Name}' directly");
            download.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

            (await sara.GetAsync($"/api/documents/{doc.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await sara.GetAsync($"/api/documents/{doc.Id}/chunks")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // HR can download it.
        var hrDownload = await hr.GetAsync($"/api/documents/{confidential.Id}/download");
        hrDownload.StatusCode.Should().Be(HttpStatusCode.OK);
        hrDownload.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
    }

    [Fact]
    public async Task Employee_cannot_upload_documents()
    {
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        using var form = BuildUploadForm("Test upload by employee", "Nobody should see this.");
        var response = await sara.PostAsync("/api/documents", form);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Hr_upload_is_ingested_then_deleted_with_its_chunks()
    {
        var admin = await CreateAuthenticatedClientAsync("admin@demo-hr.local", "Admin123!");
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        using var form = BuildUploadForm("Test upload - Parking Policy",
            "Parking Policy\n\nEmployees may park in the underground car park on a first-come basis.\n\n--- Page 2 ---\n\nMotorbikes use the side entrance.");
        var upload = await admin.PostAsync("/api/documents", form);

        upload.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var created = (await upload.Content.ReadFromJsonAsync<HrDocumentDto>(Json))!;
        created.Status.Should().Be(DocumentStatus.Pending);
        created.AllowedRoles.Should().BeEquivalentTo([Role.Admin, Role.HrManager, Role.Employee]);

        var all = await DocumentTestHelpers.WaitForDocumentsReadyAsync(admin, Json, DocumentTestHelpers.DemoDocumentCount + 1);
        var ready = all.Single(d => d.Id == created.Id);
        ready.Status.Should().Be(DocumentStatus.Ready);
        ready.PageCount.Should().Be(2);
        ready.ChunkCount.Should().BeGreaterThan(0);

        var chunks = await admin.GetFromJsonAsync<List<DocumentChunkDto>>($"/api/documents/{created.Id}/chunks", Json);
        chunks!.Should().HaveCount(ready.ChunkCount);
        chunks.Select(c => c.PageNumber).Should().Contain(2);

        // Even though it is allowed for Employee, direct download stays HR-only; employees reach it via the assistant.
        (await sara.GetAsync($"/api/documents/{created.Id}/download")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.GetAsync($"/api/documents/{created.Id}/download")).StatusCode.Should().Be(HttpStatusCode.OK);

        var delete = await admin.DeleteAsync($"/api/documents/{created.Id}");
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/documents/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_validation_rejects_unsupported_files()
    {
        var admin = await CreateAuthenticatedClientAsync("admin@demo-hr.local", "Admin123!");

        using var form = BuildUploadForm("Test upload - bad", "binary", fileName: "virus.exe");
        var response = await admin.PostAsync("/api/documents", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"file\"");
    }

    private static MultipartFormDataContent BuildUploadForm(string name, string text, string fileName = "test.txt")
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        return new MultipartFormDataContent
        {
            { new StringContent(name), "name" },
            { new StringContent("Other"), "category" },
            { new StringContent("Internal"), "confidentialityLevel" },
            { new StringContent("Admin,HrManager"), "allowedRoles" },
            { new StringContent("Employee"), "allowedRoles" },
            { file, "file", fileName }
        };
    }
}
