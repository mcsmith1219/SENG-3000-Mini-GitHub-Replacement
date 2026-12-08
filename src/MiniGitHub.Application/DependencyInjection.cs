using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiniGitHub.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use-case services of the Application layer.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAssignmentService, AssignmentService>();
        services.AddScoped<IAcceptanceService, AcceptanceService>();
        services.AddScoped<IAssignmentAcceptedHandler, AssignmentAcceptedHandler>();
        services.AddScoped<ISubmissionService, SubmissionService>();
        services.AddScoped<INotificationService, NotificationService>();
        return services;
    }
}
