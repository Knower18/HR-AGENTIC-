using System.Text.Json;
using System.Text.Json.Serialization;
using HrAssistant.Application.Leave;

namespace HrAssistant.Application.Assistant.Tools;

/// <summary>
/// A function the model may call. Every tool runs as the authenticated caller through the same Application
/// services the REST controllers use, so the model can neither pass a user id nor bypass RBAC/ownership rules.
/// <see cref="ParametersSchema"/> is a strict JSON schema (additionalProperties:false, every property required,
/// optional values expressed as ["string","null"]) so the model cannot invent arguments.
/// </summary>
public interface IAgentTool
{
    string Name { get; }
    string Description { get; }

    /// <summary>JSON schema document for the arguments (converted to the provider's type by Infrastructure).</summary>
    string ParametersSchema { get; }

    /// <summary>True for tools that propose a state change; such tools only ever create a PendingAction.</summary>
    bool IsConsequential { get; }

    Task<ToolResult> ExecuteAsync(JsonElement args, AgentContext ctx, CancellationToken ct);
}

/// <summary>Per-turn context handed to tools (never user-controlled).</summary>
public sealed record AgentContext(Guid ConversationId);

/// <summary>
/// What a tool hands back: the JSON the model sees (<see cref="ResultJson"/>) plus typed side-channels that the
/// orchestrator surfaces to the client without trusting the model to repeat them (citations, pending action).
/// </summary>
public sealed record ToolResult(
    bool Succeeded,
    string ResultJson,
    IReadOnlyList<Citation>? Citations = null,
    PendingActionDto? PendingAction = null,
    LeaveRequestDto? CreatedLeaveRequest = null)
{
    public static ToolResult Ok(object payload, IReadOnlyList<Citation>? citations = null, PendingActionDto? pendingAction = null, LeaveRequestDto? createdLeaveRequest = null) =>
        new(true, ToolJson.Serialize(payload), citations, pendingAction, createdLeaveRequest);

    public static ToolResult Fail(object payload) => new(false, ToolJson.Serialize(payload));

    public static ToolResult Error(string code, string message) => Fail(new { error = code, message });
}

/// <summary>Shared JSON conventions for tool results (camelCase, enums as strings) and argument helpers.</summary>
public static class ToolJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(object payload) => JsonSerializer.Serialize(payload, Options);

    public static string? GetString(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;

    /// <summary>Strict schema for a tool without parameters.</summary>
    public const string NoParameters = """
        { "type": "object", "properties": {}, "required": [], "additionalProperties": false }
        """;
}
