namespace MiniGitHub.Domain;

/// <summary>Where an assignment acceptance is in the asynchronous workflow.</summary>
public enum AcceptanceStatus
{
    /// <summary>Accepted by the student; the background worker has not created the repository yet.</summary>
    Pending = 1,

    /// <summary>The repository record and notification have been created.</summary>
    Completed = 2
}

/// <summary>
/// A student's acceptance of an assignment. It is recorded immediately when the student accepts,
/// and completed later by the background worker that creates the repository record.
/// A student can accept a given assignment only once.
/// </summary>
public sealed class AssignmentAcceptance
{
    private AssignmentAcceptance() { }

    public AssignmentAcceptance(Guid studentId, Guid assignmentId, DateTimeOffset acceptedAt)
    {
        if (studentId == Guid.Empty)
            throw new ArgumentException("A student is required.", nameof(studentId));
        if (assignmentId == Guid.Empty)
            throw new ArgumentException("An assignment is required.", nameof(assignmentId));

        Id = Guid.NewGuid();
        StudentId = studentId;
        AssignmentId = assignmentId;
        AcceptedAt = acceptedAt.ToUniversalTime();
        Status = AcceptanceStatus.Pending;
    }

    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid AssignmentId { get; private set; }
    public DateTimeOffset AcceptedAt { get; private set; }
    public AcceptanceStatus Status { get; private set; }
    public Guid? RepositoryId { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>The event that starts the asynchronous part of the workflow.</summary>
    public AssignmentAcceptedEvent ToEvent() => new(Id, StudentId, AssignmentId, AcceptedAt);

    /// <summary>Links the created repository record. Completing an already completed acceptance has no effect.</summary>
    public void Complete(Guid repositoryId, DateTimeOffset completedAt)
    {
        if (Status == AcceptanceStatus.Completed)
            return;
        if (repositoryId == Guid.Empty)
            throw new ArgumentException("A repository is required.", nameof(repositoryId));
        RepositoryId = repositoryId;
        CompletedAt = completedAt.ToUniversalTime();
        Status = AcceptanceStatus.Completed;
    }
}
