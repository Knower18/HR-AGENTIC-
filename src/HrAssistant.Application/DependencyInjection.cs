using HrAssistant.Application.Assistant;
using HrAssistant.Application.Auth;
using HrAssistant.Application.Dashboard;
using HrAssistant.Application.Documents;
using HrAssistant.Application.Employees;
using HrAssistant.Application.Leave;
using HrAssistant.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace HrAssistant.Application;

public static class DependencyInjection
{
    /// <summary>Registers application services. Ports (IAppDbContext, ICurrentUser, ...) are provided by Infrastructure/Api.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<AuthService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<DashboardService>();
        services.AddLeaveModule();
        services.AddDocumentsModule();
        services.AddAssistantModule();
        return services;
    }
}
