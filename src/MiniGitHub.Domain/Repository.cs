namespace MiniGitHub.Domain;

/// <summary>A student's repository for an assignment, created when the student accepts it.</summary>
public sealed class Repository
{
    private Repository() { }

    public Repository(Guid studentId, Guid assignmentId, DateTimeOffset createdAt)
    {
        if (studentId == Guid.Empty)
            throw new ArgumentException("A student is required.", nameof(studentId));
        if (assignmentId == Guid.Empty)
            throw new ArgumentException("An assignment is required.", nameof(assignmentId));

        Id = Guid.NewGuid();
        StudentId = studentId;
        AssignmentId = assignmentId;
        CreatedAt = createdAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid AssignmentId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
