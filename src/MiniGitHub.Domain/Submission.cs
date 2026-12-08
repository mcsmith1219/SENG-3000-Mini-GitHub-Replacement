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
        repositoryUrl = repositoryUrl?.Trim()!;
        if (!IsValidRepositoryUrl(repositoryUrl))
            throw new ArgumentException("An HTTP or HTTPS repository URL is required.", nameof(repositoryUrl));

        Id = Guid.NewGuid();
        StudentId = studentId;
        AssignmentId = assignmentId;
        RepositoryUrl = repositoryUrl;
        SubmittedAt = submittedAt.ToUniversalTime();
    }

    public const int MaxRepositoryUrlLength = 2048;

    /// <summary>True when the value is an absolute HTTP or HTTPS URL no longer than <see cref="MaxRepositoryUrlLength"/>.</summary>
    public static bool IsValidRepositoryUrl(string? repositoryUrl) =>
        !string.IsNullOrWhiteSpace(repositoryUrl) &&
        repositoryUrl.Length <= MaxRepositoryUrlLength &&
        Uri.TryCreate(repositoryUrl, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid? AssignmentId { get; private set; }
    public Assignment? Assignment { get; private set; }
    public string RepositoryUrl { get; private set; } = null!;
    public bool IsReviewed { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }

    public void MarkReviewed() => IsReviewed = true;

    /// <summary>
    /// Whether the submission was made after the assignment's due date (SUB-04). Submitting exactly at the
    /// deadline is on time. Null when the submission or the assignment has no recorded time.
    /// </summary>
    public bool? IsLate(DateTimeOffset? dueAt) =>
        SubmittedAt is not null && dueAt is not null ? SubmittedAt.Value > dueAt.Value : null;
}
