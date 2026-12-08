using MiniGitHub.Domain;

namespace MiniGitHub.Application;

public sealed record UserResponse(Guid Id, string Name, string Role)
{
    public static UserResponse FromUser(User user) => new(user.Id, user.Name, user.Role.ToString());
}

/// <summary>An assignment and its creating instructor.</summary>
public sealed record AssignmentResponse(Guid Id, Guid InstructorId, string Title, string Description, DateTimeOffset? DueAt)
{
    public static AssignmentResponse FromAssignment(Assignment a) => new(a.Id, a.InstructorId, a.Title, a.Description, a.DueAt);
}

/// <summary>A student's repository record for an assignment.</summary>
public sealed record RepositoryResponse(Guid Id, Guid StudentId, Guid AssignmentId, DateTimeOffset CreatedAt)
{
    public static RepositoryResponse FromRepository(Repository repository) =>
        new(repository.Id, repository.StudentId, repository.AssignmentId, repository.CreatedAt);
}

/// <summary>An assignment acceptance and, once the background worker has run, its repository record.</summary>
public sealed record AcceptanceResponse(
    Guid Id, Guid StudentId, Guid AssignmentId, DateTimeOffset AcceptedAt, string Status,
    Guid? RepositoryId, DateTimeOffset? CompletedAt)
{
    public static AcceptanceResponse FromAcceptance(AssignmentAcceptance a) =>
        new(a.Id, a.StudentId, a.AssignmentId, a.AcceptedAt, a.Status.ToString(), a.RepositoryId, a.CompletedAt);
}

/// <summary>A notification for the signed-in user.</summary>
public sealed record NotificationResponse(Guid Id, string Message, DateTimeOffset CreatedAt, Guid? RepositoryId)
{
    public static NotificationResponse FromNotification(Notification n) => new(n.Id, n.Message, n.CreatedAt, n.RepositoryId);
}

/// <summary>A submitted repository and its review status.</summary>
public sealed record SubmissionResponse(
    Guid Id, Guid StudentId, string RepositoryUrl, bool IsReviewed, Guid? AssignmentId,
    DateTimeOffset? SubmittedAt, DateTimeOffset? DueAt, bool? IsLate)
{
    public static SubmissionResponse FromSubmission(Submission submission)
    {
        var dueAt = submission.Assignment?.DueAt;
        return new(submission.Id, submission.StudentId, submission.RepositoryUrl, submission.IsReviewed,
            submission.AssignmentId, submission.SubmittedAt, dueAt, submission.IsLate(dueAt));
    }
}

/// <summary>A student's submissions for one assignment, newest first, with the latest one retained.</summary>
public sealed record SubmissionHistoryResponse(
    Guid AssignmentId, Guid StudentId, int SubmissionCount, DateTimeOffset? LatestSubmittedAt,
    SubmissionResponse? Latest, IReadOnlyList<SubmissionResponse> Submissions);
