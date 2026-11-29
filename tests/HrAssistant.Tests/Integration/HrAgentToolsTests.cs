using System.Net.Http.Json;
using HrAssistant.Application.Assistant;

namespace HrAssistant.Tests.Integration;

/// <summary>HR-only agent tools: the same backend RBAC decides, not the model.</summary>
public class HrAgentToolsTests : ApiTestBase
{
    public HrAgentToolsTests(CustomWebApplicationFactory factory) : base(factory) { }

    private async Task<ChatResponse> ChatAsync(HttpClient client, string message)
    {
        var response = await client.PostAsJsonAsync("/api/assistant/chat", new { message });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ChatResponse>(Json))!;
    }

    [Fact]
    public async Task Hr_manager_can_ask_for_company_wide_numbers()
    {
        var hr = await CreateAuthenticatedClientAsync("hr.manager@demo-hr.local", "Manager123!");

        var reply = await ChatAsync(hr, "How many employees does the company have?");

        reply.ToolCalls.Should().ContainSingle(t => t.Name == "get_hr_summary" && t.Succeeded);
        reply.Reply.Should().Contain("10 employees");
    }

    [Fact]
    public async Task Hr_manager_can_ask_for_an_employees_salary()
    {
        var hr = await CreateAuthenticatedClientAsync("hr.manager@demo-hr.local", "Manager123!");

        var reply = await ChatAsync(hr, "What is the salary of EMP-1001?");

        reply.ToolCalls.Should().ContainSingle(t => t.Name == "get_employee_profile" && t.Succeeded);
        reply.Reply.Should().Contain("Sara Ahmed").And.Contain("band 2").And.Contain("15500");
    }

    [Fact]
    public async Task Employee_asking_for_a_colleagues_salary_is_refused_by_the_backend()
    {
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        var reply = await ChatAsync(sara, "What is the salary of EMP-1002?");

        reply.ToolCalls.Should().ContainSingle(t => t.Name == "get_employee_profile" && !t.Succeeded);
        reply.Reply.Should().NotContain("14000").And.NotContain("Omar");
        reply.SecurityFlags.Should().Contain(f => f.Type == SecurityFlagType.CrossUserAccessAttempt);
    }

    [Fact]
    public async Task Employee_asking_for_company_wide_numbers_is_refused_by_the_backend()
    {
        var sara = await CreateAuthenticatedClientAsync("sara.ahmed@demo-hr.local", "Employee123!");

        var reply = await ChatAsync(sara, "How many employees does the company have?");

        reply.ToolCalls.Should().ContainSingle(t => t.Name == "get_hr_summary" && !t.Succeeded);
        reply.Reply.Should().Contain("Only HR Managers and Administrators");
        reply.Reply.Should().NotContain("10 employees");
    }
}
