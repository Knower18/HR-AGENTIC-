using System.Text;
using System.Text.Json.Serialization;
using HrAssistant.Api;
using HrAssistant.Api.Middleware;
using HrAssistant.Api.Services;
using HrAssistant.Application;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Domain;
using HrAssistant.Infrastructure;
using HrAssistant.Infrastructure.Identity;
using HrAssistant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Serilog;

// Load src/HrAssistant.Api/.env (if present) into environment variables BEFORE the host builds its
// configuration, so ConnectionStrings__Default, Jwt__Key, OPENAI_API_KEY, ... flow in like real env vars.
DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, config) => config
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// ---- Application + Infrastructure ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

// ---- Authentication (JWT bearer) ----
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException("Jwt__Key must be configured with at least 32 characters (see .env.example).");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;   // keep "sub", "email", "role" as issued
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "sub",
            RoleClaimType = JwtTokenService.RoleClaim
        };
    });

// ---- Authorization: everything requires a valid token unless [AllowAnonymous] ----
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(AuthPolicies.HrOnly, p => p.RequireRole(nameof(Role.Admin), nameof(Role.HrManager)))
    .AddPolicy(AuthPolicies.AdminOnly, p => p.RequireRole(nameof(Role.Admin)));

// ---- CORS for the Angular dev server ----
// Comma-separated list so both the default Angular port (4200) and an alternate one (4300) work without the proxy.
var clientOrigins = (builder.Configuration["Cors:ClientOrigin"] ?? "http://localhost:4200,http://localhost:4300")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
builder.Services.AddCors(options => options.AddPolicy("Client", p => p
    .WithOrigins(clientOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()));

// ---- MVC + JSON (enums as strings, camelCase) ----
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// 401/403 produced by the authorization middleware (missing token, wrong role) also come back as ProblemDetails.
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

// Make automatic 400s (malformed JSON, binding errors) look like our ProblemDetails (type + traceId).
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new ValidationProblemDetails(context.ModelState)
        {
            Type = "https://httpstatuses.io/400",
            Title = "Validation failed",
            Status = StatusCodes.Status400BadRequest,
            Detail = "The request body or parameters are invalid.",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = System.Diagnostics.Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    };
});

builder.Services.AddOpenApi();

// Keep DataProtection keys next to the app's storage (the default %LocalAppData% location is on a full C: drive here).
var storageRoot = builder.Configuration["Storage:Root"] ?? Path.Combine(builder.Environment.ContentRootPath, "storage");
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(storageRoot, "dataprotection-keys")));

var app = builder.Build();

// ---- Pipeline ----
app.UseSerilogRequestLogging();                 // outermost: logs the final status code of every request
app.UseMiddleware<ExceptionHandlingMiddleware>(); // turns exceptions into ProblemDetails before the logger sees them
app.UseCors("Client");
app.UseAuthentication();
app.UseAuthorization();

// API reference is public (the fallback policy would otherwise demand a token); served at /scalar and /scalar/v1.
app.MapOpenApi().AllowAnonymous();
app.MapScalarApiReference(options => options.WithTitle("HR Assistant API")).AllowAnonymous();
app.MapControllers();

// ---- Startup: apply migrations, then seed demo data (Development or Seed__Enabled=true) ----
await InitialiseDatabaseAsync(app);

app.Run();

static async Task InitialiseDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    logger.LogInformation("Applying database migrations...");
    await db.Database.MigrateAsync();

    var seedEnabled = app.Configuration.GetValue<bool>("Seed:Enabled") || app.Environment.IsDevelopment();
    if (seedEnabled)
    {
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
        await scope.ServiceProvider.GetRequiredService<DemoDocumentSeeder>().SeedAsync();
    }
}

/// <summary>Exposed so the integration tests can use WebApplicationFactory&lt;Program&gt;.</summary>
public partial class Program { }
