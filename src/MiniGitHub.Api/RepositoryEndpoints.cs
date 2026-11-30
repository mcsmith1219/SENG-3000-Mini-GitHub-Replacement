using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MiniGitHub.Domain;

public static class RepositoryEndpoints
{
    public static void MapRepositoryEndpoints(this WebApplication app)
    {
        app.MapPost("/assignments/{id:guid}/accept", async Task<Results<Created<RepositoryResponse>, NotFound, Conflict<ProblemDetails>>> (
            Guid id, ClaimsPrincipal principal, IRepositoryService service, CancellationToken ct) =>
        {
            var studentId = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await service.AcceptAsync(studentId, id, ct);
            if (result.Status == AcceptanceStatus.AssignmentNotFound)
                return TypedResults.NotFound();
            if (result.Status == AcceptanceStatus.AlreadyAccepted)
                return TypedResults.Conflict(new ProblemDetails
                {
                    Status = 409,
                    Title = "Assignment already accepted.",
                    Detail = $"Repository {result.Repository!.Id} already exists for this assignment.",
                    Extensions = { ["repositoryId"] = result.Repository.Id }
                });
            var repository = result.Repository ?? throw new InvalidOperationException("Created repository is missing.");
            return TypedResults.Created($"/repositories/{repository.Id}", repository);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)))
          .WithSummary("Accept an assignment")
          .WithDescription("Creates a repository record linking the signed-in student to the assignment. Accepting the same assignment again returns 409 with the existing repository ID.");

        app.MapGet("/repositories/{id:guid}", async Task<Results<Ok<RepositoryResponse>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, IRepositoryService service, CancellationToken ct) =>
        {
            var repository = await service.GetAsync(id, ct);
            if (repository is null)
                return TypedResults.NotFound();
            if (!principal.IsInRole(nameof(UserRole.Instructor)) &&
                repository.StudentId != Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!))
                return TypedResults.Forbid();
            return TypedResults.Ok(repository);
        }).RequireAuthorization()
          .WithSummary("Get a repository record");
    }
}

/// <summary>A student's repository record for an assignment.</summary>
public sealed record RepositoryResponse(Guid Id, Guid StudentId, Guid AssignmentId, DateTimeOffset CreatedAt)
{
    public static RepositoryResponse FromRepository(Repository repository) =>
        new(repository.Id, repository.StudentId, repository.AssignmentId, repository.CreatedAt);
}
