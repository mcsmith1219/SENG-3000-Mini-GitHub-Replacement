namespace MiniGitHub.Domain;

/// <summary>Raised when a student accepts an assignment. It is queued and handled by a background worker.</summary>
public sealed record AssignmentAcceptedEvent(Guid AcceptanceId, Guid StudentId, Guid AssignmentId, DateTimeOffset AcceptedAt);
