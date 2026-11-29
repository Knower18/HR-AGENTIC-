namespace HrAssistant.Application.Documents.Ports;

/// <summary>Where uploaded files live. Paths are relative to the storage root so the DB rows stay portable.</summary>
public interface IDocumentStorage
{
    /// <summary>Copies <paramref name="content"/> to <paramref name="relativePath"/> (e.g. "documents/{id}.pdf") and returns that path.</summary>
    Task<string> SaveAsync(Stream content, string relativePath, CancellationToken ct = default);

    Stream OpenRead(string relativePath);

    /// <summary>Deletes the file if it exists; never throws for a missing file.</summary>
    void Delete(string relativePath);
}
