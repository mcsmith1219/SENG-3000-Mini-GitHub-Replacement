namespace MiniGitHub.Domain;

/// <summary>A message for a user, such as telling a student their repository is ready.</summary>
public sealed class Notification
{
    private Notification() { }

    public Notification(Guid recipientId, string message, DateTimeOffset createdAt, Guid? repositoryId = null)
    {
        if (recipientId == Guid.Empty)
            throw new ArgumentException("A recipient is required.", nameof(recipientId));
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Id = Guid.NewGuid();
        RecipientId = recipientId;
        Message = message.Trim();
        CreatedAt = createdAt.ToUniversalTime();
        RepositoryId = repositoryId;
    }

    public Guid Id { get; private set; }
    public Guid RecipientId { get; private set; }
    public string Message { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? RepositoryId { get; private set; }
}
