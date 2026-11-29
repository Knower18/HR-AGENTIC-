using HrAssistant.Application.Assistant.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace HrAssistant.Application.Assistant;

public static class AssistantModule
{
    /// <summary>
    /// Agent services (Phase 4). <see cref="IAgentChatClient"/> is provided by Infrastructure. Tools are scoped so
    /// each one resolves the same per-request services (and therefore the same ICurrentUser) as the controllers.
    /// </summary>
    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        services.AddScoped<ConversationService>();
        services.AddScoped<PendingActionService>();
        services.AddScoped<AgentService>();

        services.AddScoped<IAgentTool, GetEmployeeProfileTool>();
        services.AddScoped<IAgentTool, GetLeaveBalanceTool>();
        services.AddScoped<IAgentTool, SearchHrPoliciesTool>();
        services.AddScoped<IAgentTool, CreateLeaveRequestTool>();
        services.AddScoped<IAgentTool, ConfirmPendingActionTool>();
        services.AddScoped<IAgentTool, GetLeaveRequestStatusTool>();
        services.AddScoped<IAgentTool, ListMyLeaveRequestsTool>();
        // HR-only tools (the services behind them throw ForbiddenException for employees)
        services.AddScoped<IAgentTool, SearchEmployeesTool>();
        services.AddScoped<IAgentTool, ListPendingLeaveRequestsTool>();
        services.AddScoped<IAgentTool, GetHrSummaryTool>();
        return services;
    }
}
