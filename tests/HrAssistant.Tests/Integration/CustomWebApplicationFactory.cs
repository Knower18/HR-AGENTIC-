using HrAssistant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Tests.Integration;

/// <summary>
/// Boots the real API against a dedicated LocalDB database (HrAssistantTests). The database is dropped and
/// re-created from migrations once per test run; Program.cs then applies migrations + seeding as in production.
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    // HRASSISTANT_TEST_DB lets parallel test runs (different developers/agents) use separate databases.
    public static readonly string TestDbName =
        Environment.GetEnvironmentVariable("HRASSISTANT_TEST_DB") is { Length: > 0 } n ? n : "HrAssistantTests";
    public static readonly string TestDbFile = $@"D:\HrAssistant\data\{TestDbName}.mdf";
    public static readonly string TestConnectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database={TestDbName};AttachDbFilename={TestDbFile}" +
        ";Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    // 32+ chars; tests never read .env so the key must be supplied here.
    private const string TestJwtKey = "integration-test-signing-key-0123456789abcdef";

    private static readonly object ResetLock = new();
    private static bool _databaseReset;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // UseSetting (not ConfigureAppConfiguration) because Program.cs reads builder.Configuration eagerly;
        // these settings are applied before the minimal-hosting builder is created.
        builder.UseSetting("ConnectionStrings:Default", TestConnectionString);
        builder.UseSetting("Jwt:Key", TestJwtKey);
        builder.UseSetting("Jwt:Issuer", "HrAssistant");
        builder.UseSetting("Jwt:Audience", "HrAssistant");
        builder.UseSetting("Jwt:ExpiryMinutes", "60");
        builder.UseSetting("Seed:Enabled", "true");
        Fakes.TestServices.ConfigureHost(builder);   // Phase 3: demo documents + in-memory OpenAI/Qdrant fakes

        // Drop the test database before the host starts (Program.cs migrates + seeds afterwards).
        builder.ConfigureServices(_ => ResetDatabaseOnce());
    }

    private static void ResetDatabaseOnce()
    {
        lock (ResetLock)
        {
            if (_databaseReset) return;

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(TestConnectionString)
                .Options;
            using var db = new AppDbContext(options);
            db.Database.EnsureDeleted();
            _databaseReset = true;
        }
    }
}
