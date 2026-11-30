namespace MiniGitHub.Domain;

public sealed class Assignment
{
    private Assignment() { }

    public Assignment(Guid instructorId, string title, string description, DateTimeOffset dueAt)
    {
        if (instructorId == Guid.Empty)
            throw new ArgumentException("An instructor is required.", nameof(instructorId));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        Id = Guid.NewGuid();
        InstructorId = instructorId;
        Title = title.Trim();
        Description = description.Trim();
        DueAt = dueAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid InstructorId { get; private set; }
    public string Title { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public DateTimeOffset? DueAt { get; private set; }

    public void SetDueAt(DateTimeOffset dueAt) => DueAt = dueAt.ToUniversalTime();
}
