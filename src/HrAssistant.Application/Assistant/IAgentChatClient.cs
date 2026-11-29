using System.Text.Json;
using HrAssistant.Application.Assistant.Tools;

namespace HrAssistant.Application.Assistant;

public enum AgentRole { System, User, Assistant }

public sealed record AgentMessage(AgentRole Role, string Content);

/// <summary>A tool call the model made during the turn, with the result the orchestrator produced for it.</summary>
public sealed record AgentToolCall(string Name, string Arguments, ToolResult Result);

/// <summary>Outcome of one model turn. <see cref="ToolRoundLimitReached"/> means the model kept asking for tools past the limit.</summary>
public sealed record AgentTurn(string Reply, IReadOnlyList<AgentToolCall> ToolCalls, bool ToolRoundLimitReached);

/// <summary>Executes a tool on behalf of the chat client. Owned by the Application layer so Infrastructure never touches business services.</summary>
public delegate Task<ToolResult> AgentToolExecutor(IAgentTool tool, JsonElement arguments, CancellationToken ct);

/// <summary>
/// LLM port for the agent. The implementation runs the provider-specific tool-calling loop (send messages + tool
/// definitions, execute requested tools through <paramref name="executeTool"/>, feed results back) and must map
/// transport failures to <c>DependencyUnavailableException("AI service")</c>.
/// </summary>
public interface IAgentChatClient
{
    Task<AgentTurn> CompleteAsync(
        IReadOnlyList<AgentMessage> messages,
        IReadOnlyList<IAgentTool> tools,
        AgentToolExecutor executeTool,
        int maxToolRounds,
        CancellationToken ct = default);
}
