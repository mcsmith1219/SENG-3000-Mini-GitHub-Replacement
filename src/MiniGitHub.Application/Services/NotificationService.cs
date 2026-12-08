using MiniGitHub.Application.Abstractions;

namespace MiniGitHub.Application;

public interface INotificationService
{
    Task<IReadOnlyList<NotificationResponse>> ListAsync(Guid recipientId, CancellationToken ct);
}

public sealed class NotificationService(INotificationRepository notifications) : INotificationService
{
    public async Task<IReadOnlyList<NotificationResponse>> ListAsync(Guid recipientId, CancellationToken ct) =>
        (await notifications.ListForRecipientAsync(recipientId, ct)).Select(NotificationResponse.FromNotification).ToList();
}
