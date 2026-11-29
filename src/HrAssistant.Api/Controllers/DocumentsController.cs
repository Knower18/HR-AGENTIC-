using HrAssistant.Application.Documents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

/// <summary>
/// HR document management — HR roles only (Admin, HrManager). Employees never browse or download documents
/// directly; they reach document knowledge only through the AI assistant, whose retrieval is filtered by the
/// per-document AllowedRoles in DocumentService/DocumentAuthorizationService.
/// </summary>
[ApiController]
[Route("api/documents")]
[Authorize(Policy = AuthPolicies.HrOnly)]
public class DocumentsController : ControllerBase
{
    private readonly DocumentService _documents;

    public DocumentsController(DocumentService documents) => _documents = documents;

    [HttpGet]
    [ProducesResponseType<List<HrDocumentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<HrDocumentDto>>> List(CancellationToken ct) =>
        Ok(await _documents.ListAsync(ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<HrDocumentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<HrDocumentDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _documents.GetAsync(id, ct));

    /// <summary>multipart/form-data: file, name, category, confidentialityLevel, allowedRoles (repeatable or comma list).</summary>
    [HttpPost]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(64 * 1024 * 1024)]
    [ProducesResponseType<HrDocumentDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<HrDocumentDto>> Upload([FromForm] UploadDocumentRequest request, IFormFile? file, CancellationToken ct)
    {
        var upload = file is null ? null : new UploadedFile(file.FileName, file.Length, file.OpenReadStream);
        var created = await _documents.UploadAsync(request, upload, ct);
        return AcceptedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPost("{id:guid}/reindex")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Reindex(Guid id, CancellationToken ct)
    {
        await _documents.ReindexAsync(id, ct);
        return Accepted();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _documents.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var download = await _documents.DownloadAsync(id, ct);
        return File(download.Content, download.ContentType, download.FileName);
    }

    [HttpGet("{id:guid}/chunks")]
    [Authorize(Policy = AuthPolicies.HrOnly)]
    [ProducesResponseType<List<DocumentChunkDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<DocumentChunkDto>>> Chunks(Guid id, CancellationToken ct) =>
        Ok(await _documents.GetChunksAsync(id, ct));
}
