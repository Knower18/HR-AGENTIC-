using System.Text.Json;
using HrAssistant.Application.Assistant;
using HrAssistant.Application.Assistant.Tools;
using Microsoft.Extensions.Logging;
using OpenAI.Chat;

namespace HrAssistant.Infrastructure.Ai;

/// <summary>
/// OpenAI function-calling loop. This class knows nothing about HR: it converts <see cref="IAgentTool"/> definitions
/// into strict function tools, sends the conversation, and whenever the model asks for a tool it hands the call to
/// the Application-owned executor and feeds the structured result back, until the model answers in text or the
/// round limit is hit. Transport/API failures become 503 "AI service unavailable" via <see cref="OpenAiClientProvider.GuardAsync"/>.
/// </summary>
public class OpenAiAgentChatClient : IAgentChatClient
{
    private const float Temperature = 0.1f;

    private readonly OpenAiClientProvider _provider;
    private readonly ILogger<OpenAiAgentChatClient> _logger;

    public OpenAiAgentChatClient(OpenAiClientProvider provider, ILogger<OpenAiAgentChatClient> logger)
    {
        _provider = provider;
        _logger = logger;
    }

    public async Task<AgentTurn> CompleteAsync(
        IReadOnlyList<AgentMessage> messages,
        IReadOnlyList<IAgentTool> tools,
        AgentToolExecutor executeTool,
        int maxToolRounds,
        CancellationToken ct = default)
    {
        var client = _provider.Client.GetChatClient(_provider.Options.ChatModel);
        var toolsByName = tools.ToDictionary(t => t.Name, StringComparer.Ordinal);

        var options = new ChatCompletionOptions { Temperature = Temperature };
        foreach (var tool in tools)
            options.Tools.Add(ChatTool.CreateFunctionTool(tool.Name, tool.Description, BinaryData.FromString(tool.ParametersSchema), functionSchemaIsStrict: true));

        var chat = messages.Select(ToChatMessage).ToList();
        var calls = new List<AgentToolCall>();

        for (var round = 0; ; round++)
        {
            var completion = await OpenAiClientProvider.GuardAsync(async () =>
                (await client.CompleteChatAsync(chat, options, ct)).Value, ct);

            _logger.LogDebug("OpenAI agent round {Round}: finish={FinishReason}, toolCalls={ToolCalls}, tokens={Tokens}",
                round, completion.FinishReason, completion.ToolCalls.Count, completion.Usage?.TotalTokenCount);

            var wantsTools = completion.FinishReason == ChatFinishReason.ToolCalls || completion.ToolCalls.Count > 0;
            if (!wantsTools)
            {
                if (!string.IsNullOrEmpty(completion.Refusal))
                    return new AgentTurn(completion.Refusal, calls, ToolRoundLimitReached: false);

                var text = string.Concat(completion.Content.Where(p => p.Kind == ChatMessageContentPartKind.Text).Select(p => p.Text));
                return new AgentTurn(text, calls, ToolRoundLimitReached: false);
            }

            if (round >= maxToolRounds)
            {
                _logger.LogWarning("OpenAI agent exceeded {Max} tool rounds; aborting the turn", maxToolRounds);
                return new AgentTurn(string.Empty, calls, ToolRoundLimitReached: true);
            }

            chat.Add(new AssistantChatMessage(completion));

            foreach (var call in completion.ToolCalls)
            {
                var argumentsText = call.FunctionArguments?.ToString() ?? "{}";
                var result = await InvokeAsync(toolsByName, executeTool, call.FunctionName, argumentsText, ct);
                calls.Add(new AgentToolCall(call.FunctionName, argumentsText, result));
                chat.Add(new ToolChatMessage(call.Id, result.ResultJson));
            }
        }
    }

    private static async Task<ToolResult> InvokeAsync(
        IReadOnlyDictionary<string, IAgentTool> tools, AgentToolExecutor executeTool, string name, string argumentsText, CancellationToken ct)
    {
        if (!tools.TryGetValue(name, out var tool))
            return ToolResult.Error("unknown_tool", $"There is no tool named '{name}'.");

        JsonElement args;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsText) ? "{}" : argumentsText);
            args = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return ToolResult.Error("invalid_arguments", "The tool arguments were not valid JSON.");
        }

        return await executeTool(tool, args, ct);
    }

    private static ChatMessage ToChatMessage(AgentMessage m) => m.Role switch
    {
        AgentRole.System => ChatMessage.CreateSystemMessage(m.Content),
        AgentRole.Assistant => ChatMessage.CreateAssistantMessage(m.Content),
        _ => ChatMessage.CreateUserMessage(m.Content)
    };
}
