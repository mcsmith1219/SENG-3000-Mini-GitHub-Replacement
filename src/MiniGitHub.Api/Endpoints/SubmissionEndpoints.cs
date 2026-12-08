using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MiniGitHub.Application;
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

            var studentId = principal.GetUserId();
            var result = await service.CreateAsync(studentId, request.AssignmentId.Value, repositoryUrl!, ct);
            if (result.Status == SubmissionCreationStatus.AssignmentNotFound)
                return TypedResults.NotFound();
            if (result.Status == SubmissionCreationStatus.DeadlineMissing)
                return TypedResults.Conflict(new ProblemDetails { Status = 409, Title = "Assignment has no due date." });
            var submission = result.Submission ?? throw new InvalidOperationException("Created submission is missing.");
            return TypedResults.Created($"/submissions/{submission.Id}", submission);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)))
          .WithSummary("Create a student submission");

        app.MapGet("/submissions", async (ClaimsPrincipal principal, ISubmissionService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListForInstructorAsync(principal.GetUserId(), ct)))
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Instructor)))
            .WithSummary("List all submissions to the signed-in instructor's assignments")
            .WithDescription("Returns every submission across the instructor's assignments, newest first, with review and late status.");

        app.MapGet("/submissions/{id:guid}", async Task<Results<Ok<SubmissionResponse>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, ISubmissionService service, CancellationToken ct) =>
        {
            var submission = await service.GetAsync(id, ct);
            if (submission is null)
                return TypedResults.NotFound();
            if (!principal.IsInRole(nameof(UserRole.Instructor)) &&
                submission.StudentId != principal.GetUserId())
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
