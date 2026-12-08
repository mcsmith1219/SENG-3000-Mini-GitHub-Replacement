namespace MiniGitHub.Client.Services;

// Shapes of the JSON the MiniGitHub API returns. They mirror the API's response records so the client
// does not need a reference to the server projects.

public sealed record UserDto(Guid Id, string Name, string Role);

public sealed record TokenDto(string TokenType, string AccessToken, int ExpiresIn, string? RefreshToken);

public sealed record AssignmentDto(Guid Id, Guid InstructorId, string Title, string Description, DateTimeOffset? DueAt);

public sealed record AcceptanceDto(
    Guid Id, Guid StudentId, Guid AssignmentId, DateTimeOffset AcceptedAt, string Status,
    Guid? RepositoryId, DateTimeOffset? CompletedAt)
{
    public bool IsCompleted => Status == "Completed";
}

public sealed record RepositoryDto(Guid Id, Guid StudentId, Guid AssignmentId, DateTimeOffset CreatedAt);

public sealed record NotificationDto(Guid Id, string Message, DateTimeOffset CreatedAt, Guid? RepositoryId);

public sealed record SubmissionDto(
    Guid Id, Guid StudentId, string RepositoryUrl, bool IsReviewed, Guid? AssignmentId,
    DateTimeOffset? SubmittedAt, DateTimeOffset? DueAt, bool? IsLate);

public sealed record SubmissionHistoryDto(
    Guid AssignmentId, Guid StudentId, int SubmissionCount, DateTimeOffset? LatestSubmittedAt,
    SubmissionDto? Latest, IReadOnlyList<SubmissionDto> Submissions);

/// <summary>An API call that failed, with the message to show the user.</summary>
public sealed class ApiException(int statusCode, string message, IReadOnlyDictionary<string, object?>? extensions = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public IReadOnlyDictionary<string, object?> Extensions { get; } = extensions ?? new Dictionary<string, object?>();
}
