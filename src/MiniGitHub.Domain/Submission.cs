namespace MiniGitHub.Domain;

public sealed class Submission
{
    private Submission() { }

    public Submission(Guid studentId, Guid assignmentId, string repositoryUrl, DateTimeOffset submittedAt)
    {
        if (studentId == Guid.Empty)
            throw new ArgumentException("A student is required.", nameof(studentId));
        if (assignmentId == Guid.Empty)
            throw new ArgumentException("An assignment is required.", nameof(assignmentId));
        if (!Uri.TryCreate(repositoryUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("An HTTP or HTTPS repository URL is required.", nameof(repositoryUrl));

        Id = Guid.NewGuid();
        StudentId = studentId;
        AssignmentId = assignmentId;
        RepositoryUrl = repositoryUrl;
        SubmittedAt = submittedAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid? AssignmentId { get; private set; }
    public Assignment? Assignment { get; private set; }
    public string RepositoryUrl { get; private set; } = null!;
    public bool IsReviewed { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }

    public void MarkReviewed() => IsReviewed = true;
}
