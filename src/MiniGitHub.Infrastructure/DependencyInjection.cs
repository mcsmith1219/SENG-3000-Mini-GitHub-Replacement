using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure.Messaging;
using MiniGitHub.Infrastructure.Persistence;
using MiniGitHub.Infrastructure.Security;

namespace MiniGitHub.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers SQLite persistence, the in-memory event queue, its background worker, and password hashing.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<MiniGitHubDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAssignmentRepository, AssignmentRepository>();
        services.AddScoped<ISubmissionRepository, SubmissionRepository>();
        services.AddScoped<IRepositoryRecordRepository, RepositoryRecordRepository>();
        services.AddScoped<IAcceptanceRepository, AcceptanceRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<IPasswordHashService, PasswordHashService>();
        services.AddSingleton<IEventQueue<AssignmentAcceptedEvent>, InMemoryEventQueue<AssignmentAcceptedEvent>>();
        services.AddHostedService<AssignmentAcceptedWorker>();
        return services;
    }

    /// <summary>Creates or upgrades the database by applying EF Core migrations.</summary>
    public static void MigrateDatabase(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MiniGitHubDbContext>().Database.Migrate();
    }
}
