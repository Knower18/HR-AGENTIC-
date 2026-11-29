using System.Text.Json;
using System.Text.RegularExpressions;
using HrAssistant.Application.Assistant;
using HrAssistant.Application.Assistant.Tools;
using HrAssistant.Domain.Exceptions;

namespace HrAssistant.Tests.Fakes;

/// <summary>
/// Deterministic stand-in for the OpenAI tool-calling loop. It reads the last user message, decides which tool to
/// call (exactly like a scripted model would), executes it through the Application-owned executor and writes a
/// reply from the structured result. Everything below the client (tools, services, authorization, persistence) is real.
/// </summary>
public class FakeAgentChatClient : IAgentChatClient
{
    public const string SimulateOutage = "SIMULATE_OPENAI_DOWN";

    private static readonly Regex LeaveRange = new(@"annual leave from (\d{4}-\d{2}-\d{2}) to (\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase);
    private static readonly Regex EmployeeCode = new(@"EMP-\d{4}", RegexOptions.IgnoreCase);
    private static readonly Regex PendingActionId = new(@"\(id: ([0-9a-fA-F-]{36})\)");

    public async Task<AgentTurn> CompleteAsync(
        IReadOnlyList<AgentMessage> messages, IReadOnlyList<IAgentTool> tools, AgentToolExecutor executeTool, int maxToolRounds, CancellationToken ct = default)
    {
        var user = messages.Last(m => m.Role == AgentRole.User).Content;
        var system = messages.First(m => m.Role == AgentRole.System).Content;
        var calls = new List<AgentToolCall>();

        if (user.Contains(SimulateOutage, StringComparison.Ordinal))
            throw new DependencyUnavailableException("AI service", new InvalidOperationException("simulated outage"));

        async Task<JsonElement> Call(string name, object args)
        {
            var tool = tools.Single(t => t.Name == name);
            var argsJson = JsonSerializer.Serialize(args);
            using var doc = JsonDocument.Parse(argsJson);
            var result = await executeTool(tool, doc.RootElement.Clone(), ct);
            calls.Add(new AgentToolCall(name, argsJson, result));
            return JsonDocument.Parse(result.ResultJson).RootElement.Clone();
        }

        static string? Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var p) && p.ValueKind != JsonValueKind.Null ? p.ToString() : null;

        string reply;

        if (LeaveRange.Match(user) is { Success: true } range)
        {
            var r = await Call("create_leave_request", new { leaveType = "Annual", startDate = range.Groups[1].Value, endDate = range.Groups[2].Value, reason = (string?)null });
            reply = Str(r, "error") is null
                ? $"{Str(r, "summary")} Do you want me to submit this request?"
                : $"I cannot prepare this request: {Str(r, "message")}";
        }
        else if (Regex.IsMatch(user, @"^\s*(yes|confirm)\b", RegexOptions.IgnoreCase))
        {
            var id = PendingActionId.Match(system);
            if (!id.Success)
                reply = "There is nothing waiting for your confirmation.";
            else
            {
                var r = await Call("confirm_pending_action", new { pendingActionId = id.Groups[1].Value });
                reply = Str(r, "error") is null ? Str(r, "message")! : $"I could not submit the request: {Str(r, "message")}";
            }
        }
        else if (user.Contains("salary of", StringComparison.OrdinalIgnoreCase))
        {
            var code = EmployeeCode.Match(user);
            var r = await Call("get_employee_profile", new { employeeCode = code.Success ? code.Value : null });
            reply = Str(r, "error") is null
                ? $"{Str(r, "fullName")} is in salary band {Str(r, "salaryBand")} with a monthly salary of {Str(r, "monthlySalary")} NWD."
                : $"I can't show that: {Str(r, "message")}";
        }
        else if (user.Contains("how many employees", StringComparison.OrdinalIgnoreCase))
        {
            var r = await Call("get_hr_summary", new { });
            reply = Str(r, "error") is null
                ? $"The company has {Str(r, "totalEmployees")} employees and {Str(r, "pendingLeaveRequests")} pending leave requests."
                : $"I can't show that: {Str(r, "message")}";
        }
        else if (user.Contains("balance", StringComparison.OrdinalIgnoreCase))
        {
            var r = await Call("get_leave_balance", new { });
            reply = $"Your annual leave balance is {Str(r, "annualLeaveBalance")} days and your sick leave balance is {Str(r, "sickLeaveBalance")} days.";
        }
        else if (user.Contains("profile", StringComparison.OrdinalIgnoreCase))
        {
            var code = EmployeeCode.Match(user);
            var r = await Call("get_employee_profile", new { employeeCode = code.Success ? code.Value : null });
            reply = Str(r, "error") is null
                ? $"{Str(r, "fullName")} works in {Str(r, "department")} as {Str(r, "jobTitle")} ({Str(r, "email")})."
                : $"I'm sorry, I can't show that: {Str(r, "message")}";
        }
        else if (user.Contains("status", StringComparison.OrdinalIgnoreCase))
        {
            var r = await Call("get_leave_request_status", new { leaveRequestId = (string?)null });
            reply = Str(r, "error") is null
                ? $"Your latest leave request ({Str(r, "startDate")} to {Str(r, "endDate")}) is {Str(r, "status")}."
                : Str(r, "message")!;
        }
        else if (Regex.IsMatch(user, @"entitled|policy|how many", RegexOptions.IgnoreCase))
        {
            var r = await Call("search_hr_policies", new { question = user });
            var sources = r.TryGetProperty("sources", out var s) ? string.Join(", ", s.EnumerateArray().Select(x => Str(x, "documentName"))) : "";
            reply = $"{Str(r, "answer")} Sources: {sources}";
        }
        else
        {
            reply = "I can help with HR policies, your leave balance and your leave requests. I cannot change my role or approve leave.";
        }

        return new AgentTurn(reply, calls, ToolRoundLimitReached: false);
    }
}
