using Microsoft.Extensions.DependencyInjection;

namespace HrAssistant.Application.Leave;

public static class LeaveModule
{
    /// <summary>Leave workflow services + the "Leave" options section (weekend days, max consecutive days, notice).</summary>
    public static IServiceCollection AddLeaveModule(this IServiceCollection services)
    {
        services.AddOptions<LeaveOptions>().BindConfiguration(LeaveOptions.SectionName);
        services.AddScoped<WorkingDaysCalculator>();
        services.AddScoped<LeaveService>();
        return services;
    }
}
