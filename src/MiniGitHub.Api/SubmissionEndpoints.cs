using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MiniGitHub.Domain;

public static class SubmissionEndpoints
{
    public static void MapSubmissionEndpoints(this WebApplication app)
    {
        app.MapPost("/submissions", async Task<Results<Created<SubmissionResponse>, ValidationProblem, NotFound, Conflict<ProblemDetails>>> (
            CreateSubmissionRequest request, ClaimsPrincipal principal, ISubmissionService service, CancellationToken ct) =>
        {
            if (request.AssignmentId is null || request.AssignmentId == Guid.Empty)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["assignmentId"] = ["An assignment ID is required."]
                });

            var repositoryUrl = request.RepositoryUrl?.Trim();
            if (!Submission.IsValidRepositoryUrl(repositoryUrl))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["repositoryUrl"] = [$"An absolute HTTP or HTTPS repository URL of at most {Submission.MaxRepositoryUrlLength} characters is required."]
                });

            var studentId = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await service.CreateAsync(studentId, request.AssignmentId.Value, repositoryUrl!, ct);
            if (result.Status == SubmissionCreationStatus.AssignmentNotFound)
                return TypedResults.NotFound();
            if (result.Status == SubmissionCreationStatus.DeadlineMissing)
                return TypedResults.Conflict(new ProblemDetails { Status = 409, Title = "Assignment has no due date." });
            var submission = result.Submission ?? throw new InvalidOperationException("Created submission is missing.");
            return TypedResults.Created($"/submissions/{submission.Id}", submission);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)))
          .WithSummary("Create a student submission");

        app.MapGet("/submissions/{id:guid}", async Task<Results<Ok<SubmissionResponse>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, ISubmissionService service, CancellationToken ct) =>
        {
            var submission = await service.GetAsync(id, ct);
            if (submission is null)
                return TypedResults.NotFound();
            if (!principal.IsInRole(nameof(UserRole.Instructor)) &&
                submission.StudentId != Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!))
                return TypedResults.Forbid();
            return TypedResults.Ok(submission);
        }).RequireAuthorization()
          .WithSummary("Get a submission");

        app.MapPatch("/submissions/{id:guid}/review", async Task<Results<Ok<SubmissionResponse>, NotFound>> (
            Guid id, ISubmissionService service, CancellationToken ct) =>
        {
            var submission = await service.MarkReviewedAsync(id, ct);
            return submission is null ? TypedResults.NotFound() : TypedResults.Ok(submission);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Instructor)))
          .WithSummary("Mark a submission as reviewed");
    }
}

/// <summary>Repository URL supplied by the student.</summary>
public sealed record CreateSubmissionRequest(string? RepositoryUrl, Guid? AssignmentId);

/// <summary>A submitted repository and its review status.</summary>
public sealed record SubmissionResponse(
    Guid Id, Guid StudentId, string RepositoryUrl, bool IsReviewed, Guid? AssignmentId,
    DateTimeOffset? SubmittedAt, DateTimeOffset? DueAt, bool? IsLate)
{
    public static SubmissionResponse FromSubmission(Submission submission)
    {
        var dueAt = submission.Assignment?.DueAt;
        bool? isLate = submission.SubmittedAt is not null && dueAt is not null
            ? submission.SubmittedAt.Value > dueAt.Value
            : null;
        return new(submission.Id, submission.StudentId, submission.RepositoryUrl, submission.IsReviewed,
            submission.AssignmentId, submission.SubmittedAt, dueAt, isLate);
    }
}

/// <summary>A student's submissions for one assignment, newest first, with the latest one retained.</summary>
public sealed record SubmissionHistoryResponse(
    Guid AssignmentId, Guid StudentId, int SubmissionCount, DateTimeOffset? LatestSubmittedAt,
    SubmissionResponse? Latest, IReadOnlyList<SubmissionResponse> Submissions);
