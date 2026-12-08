using System.Security.Claims;
using MiniGitHub.Application;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this WebApplication app)
    {
        app.MapGet("/notifications", async (ClaimsPrincipal principal, INotificationService notifications, CancellationToken ct) =>
            TypedResults.Ok(await notifications.ListAsync(principal.GetUserId(), ct)))
            .RequireAuthorization()
            .WithSummary("List the signed-in user's notifications, newest first");
    }
}
