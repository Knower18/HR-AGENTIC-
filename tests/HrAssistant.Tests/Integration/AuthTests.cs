using System.Net;
using System.Net.Http.Json;
using HrAssistant.Application.Common.Models;
using HrAssistant.Domain;

namespace HrAssistant.Tests.Integration;

public class AuthTests : ApiTestBase
{
    public AuthTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Login_with_seeded_admin_returns_token_and_user()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@demo-hr.local", password = "Admin123!" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        body!.Token.Should().NotBeNullOrWhiteSpace();
        body.ExpiresAt.Should().BeAfter(DateTime.UtcNow);
        body.User.Email.Should().Be("admin@demo-hr.local");
        body.User.Role.Should().Be(Role.Admin);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401_problem_details()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@demo-hr.local", password = "nope" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Json);
        problem!.Status.Should().Be(401);
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
    }

    protected record ProblemBody(string Type, string Title, int Status, string Detail, string TraceId);
}
