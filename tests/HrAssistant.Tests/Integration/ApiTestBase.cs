using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HrAssistant.Application.Common.Models;

namespace HrAssistant.Tests.Integration;

[Collection(ApiCollection.Name)]
public abstract class ApiTestBase
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    protected CustomWebApplicationFactory Factory { get; }

    protected ApiTestBase(CustomWebApplicationFactory factory) => Factory = factory;

    protected HttpClient CreateClient() => Factory.CreateClient();

    protected async Task<HttpClient> CreateAuthenticatedClientAsync(string email, string password)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }
}

/// <summary>Shares one API host (and therefore one database reset) across all integration test classes.</summary>
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<CustomWebApplicationFactory>
{
    public const string Name = "Api";
}
