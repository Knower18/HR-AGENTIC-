using System.Text.Json;
using System.Text.Json.Serialization;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Documents.Ports;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace HrAssistant.Infrastructure.Persistence;

/// <summary>
/// Registers the synthetic policy documents from demo-data/manifest.json as HR documents (uploaded by the
/// admin account) and queues them for ingestion. Keyed by document name, so it is idempotent: documents that
/// already exist (Ready or otherwise) are left untouched and never re-embedded.
/// </summary>
public class DemoDocumentSeeder
{
    private const string ManifestFileName = "manifest.json";
    private const string DemoDataFolder = "demo-data";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AppDbContext _db;
    private readonly IDocumentStorage _storage;
    private readonly IDocumentIngestionQueue _queue;
    private readonly IDateTimeProvider _clock;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DemoDocumentSeeder> _logger;

    public DemoDocumentSeeder(
        AppDbContext db,
        IDocumentStorage storage,
        IDocumentIngestionQueue queue,
        IDateTimeProvider clock,
        IConfiguration configuration,
        ILogger<DemoDocumentSeeder> logger)
    {
        _db = db;
        _storage = storage;
        _queue = queue;
        _clock = clock;
        _configuration = configuration;
        _logger = logger;
    }

    private sealed record ManifestEntry(
        string Name,
        string File,
        DocumentCategory Category,
        ConfidentialityLevel ConfidentialityLevel,
        List<string> AllowedRoles,
        string? Description);

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var demoDataPath = _configuration["Seed:DemoDataPath"] is { Length: > 0 } configured
            ? Path.GetFullPath(configured)
            : FindDemoDataDirectory();

        if (demoDataPath is null || !File.Exists(Path.Combine(demoDataPath, ManifestFileName)))
        {
            _logger.LogWarning("Demo documents not seeded: {Manifest} not found (set Seed:DemoDataPath)", ManifestFileName);
            return;
        }

        var manifest = JsonSerializer.Deserialize<List<ManifestEntry>>(
            await File.ReadAllTextAsync(Path.Combine(demoDataPath, ManifestFileName), ct), JsonOptions) ?? [];

        var existingNames = (await _db.HrDocuments.Select(d => d.Name).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var admin = await _db.Users.Where(u => u.Role == Role.Admin).OrderBy(u => u.CreatedAt).FirstOrDefaultAsync(ct);
        if (admin is null)
        {
            _logger.LogWarning("Demo documents not seeded: no Admin user exists yet");
            return;
        }

        var created = new List<HrDocument>();
        foreach (var entry in manifest)
        {
            if (existingNames.Contains(entry.Name)) continue;

            var sourcePath = Path.Combine(demoDataPath, entry.File.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(sourcePath))
            {
                _logger.LogWarning("Demo document '{Name}' skipped: file {File} not found", entry.Name, sourcePath);
                continue;
            }

            var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
            var document = new HrDocument
            {
                Name = entry.Name,
                Category = entry.Category,
                ConfidentialityLevel = entry.ConfidentialityLevel,
                FileName = Path.GetFileName(sourcePath),
                ContentType = ContentTypeFor(extension),
                SizeBytes = new FileInfo(sourcePath).Length,
                UploadedByUserId = admin.Id,
                UploadDate = _clock.UtcNow,
                Status = DocumentStatus.Pending
            };
            document.SetAllowedRoles(entry.AllowedRoles
                .Select(r => Enum.TryParse<Role>(r, ignoreCase: true, out var role) ? role : (Role?)null)
                .Where(r => r.HasValue)
                .Select(r => r!.Value));

            await using (var source = File.OpenRead(sourcePath))
            {
                document.StoragePath = await _storage.SaveAsync(source, $"documents/{document.Id}{extension}", ct);
            }

            _db.HrDocuments.Add(document);
            created.Add(document);
        }

        if (created.Count == 0)
        {
            _logger.LogInformation("Demo documents already present; nothing to seed");
            return;
        }

        await _db.SaveChangesAsync(ct);
        foreach (var document in created) _queue.Enqueue(document.Id);

        _logger.LogInformation("Seeded {Count} demo documents from {Path}; ingestion queued", created.Count, demoDataPath);
    }

    private static string ContentTypeFor(string extension) => extension switch
    {
        ".pdf" => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        _ => "text/plain"
    };

    /// <summary>Walks up from the app's base directory and the current directory looking for demo-data/manifest.json.</summary>
    private static string? FindDemoDataDirectory()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, DemoDataFolder);
                if (File.Exists(Path.Combine(candidate, ManifestFileName))) return candidate;
            }
        }
        return null;
    }
}
