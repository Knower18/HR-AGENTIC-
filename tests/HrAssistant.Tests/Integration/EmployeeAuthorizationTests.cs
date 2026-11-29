using System.Net;
using System.Net.Http.Json;
using HrAssistant.Application.Common.Models;

namespace HrAssistant.Tests.Integration;

public class EmployeeAuthorizationTests : ApiTestBase
{
    public EmployeeAuthorizationTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Employee_cannot_list_employees()
    {
        var client = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        var response = await client.GetAsync("/api/employees");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Employee_can_read_own_profile_but_not_another_employee()
    {
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");
        var hr = await CreateAuthenticatedClientAsync("hr.manager@demo-hr.local", "Manager123!");

        // /me → 200 and it is Sara's own record
        var me = await sara.GetFromJsonAsync<EmployeeDto>("/api/employees/me", Json);
        me!.EmployeeCode.Should().Be("EMP-1001");

        // own id → 200
        var own = await sara.GetAsync($"/api/employees/{me.Id}");
        own.StatusCode.Should().Be(HttpStatusCode.OK);

        // find another employee's id through HR, then Sara asks for it → 403
        var list = await hr.GetFromJsonAsync<PagedResult<EmployeeDto>>("/api/employees?search=EMP-1002", Json);
        var other = list!.Items.Should().ContainSingle(e => e.EmployeeCode == "EMP-1002").Subject;

        var forbidden = await sara.GetAsync($"/api/employees/{other.Id}");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        forbidden.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
