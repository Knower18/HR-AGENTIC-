using System.Text.Json;
using DemoDocGen;
using QuestPDF.Infrastructure;

// Usage: DemoDocGen <path-to-demo-data-folder>
// Reads <demo-data>/manifest.json and renders each "source" Markdown file into the "file" path (pdf/docx/txt).

QuestPDF.Settings.License = LicenseType.Community;

var demoDataDir = args.Length > 0
    ? Path.GetFullPath(args[0])
    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "demo-data"));

var manifestPath = Path.Combine(demoDataDir, "manifest.json");
if (!File.Exists(manifestPath))
{
    Console.Error.WriteLine($"Manifest not found: {manifestPath}");
    return 1;
}

var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
var entries = JsonSerializer.Deserialize<List<ManifestEntry>>(File.ReadAllText(manifestPath), options) ?? [];
Console.WriteLine($"Manifest: {manifestPath} ({entries.Count} documents)");

var failures = 0;
foreach (var entry in entries)
{
    var sourcePath = Path.Combine(demoDataDir, entry.Source);
    var outputPath = Path.Combine(demoDataDir, entry.File);
    try
    {
        var blocks = MarkdownParser.Parse(File.ReadAllText(sourcePath));
        var title = blocks.FirstOrDefault(b => b.Kind == BlockKind.Heading1)?.Text ?? entry.Name;
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        switch (Path.GetExtension(outputPath).ToLowerInvariant())
        {
            case ".pdf": PdfRenderer.Render(title, blocks, outputPath); break;
            case ".docx": DocxRenderer.Render(blocks, outputPath); break;
            case ".txt": TxtRenderer.Render(blocks, outputPath); break;
            default: throw new NotSupportedException($"Unsupported output format: {outputPath}");
        }

        var size = new FileInfo(outputPath).Length;
        Console.WriteLine($"  OK   {entry.File,-50} {size,8:N0} bytes  [{entry.Category}/{entry.ConfidentialityLevel}]");
    }
    catch (Exception ex)
    {
        failures++;
        Console.Error.WriteLine($"  FAIL {entry.File}: {ex.Message}");
    }
}

Console.WriteLine(failures == 0 ? "All documents generated." : $"{failures} document(s) failed.");
return failures == 0 ? 0 : 2;

public sealed class ManifestEntry
{
    public string Name { get; set; } = "";
    public string File { get; set; } = "";
    public string Source { get; set; } = "";
    public string Category { get; set; } = "";
    public string ConfidentialityLevel { get; set; } = "";
    public List<string> AllowedRoles { get; set; } = [];
    public string Description { get; set; } = "";
}
