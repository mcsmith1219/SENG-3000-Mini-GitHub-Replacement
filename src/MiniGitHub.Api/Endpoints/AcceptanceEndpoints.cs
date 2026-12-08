using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MiniGitHub.Application;
using MiniGitHub.Domain;

public static class AcceptanceEndpoints
{
    public static void MapAcceptanceEndpoints(this WebApplication app)
    {
        app.MapPost("/assignments/{id:guid}/accept", async Task<Results<Accepted<AcceptanceResponse>, NotFound, Conflict<ProblemDetails>>> (
            Guid id, ClaimsPrincipal principal, IAcceptanceService service, CancellationToken ct) =>
        {
            var result = await service.AcceptAsync(principal.GetUserId(), id, ct);
            if (result.Outcome == AcceptOutcome.AssignmentNotFound)
                return TypedResults.NotFound();
            var acceptance = result.Acceptance ?? throw new InvalidOperationException("Acceptance is missing.");
            if (result.Outcome == AcceptOutcome.AlreadyAccepted)
            {
                var problem = new ProblemDetails
                {
                    Status = 409,
                    Title = "Assignment already accepted.",
                    Detail = acceptance.RepositoryId is { } existingRepositoryId
                        ? $"Repository {existingRepositoryId} already exists for this assignment."
                        : $"Acceptance {acceptance.Id} for this assignment is still being processed.",
                    Extensions = { ["acceptanceId"] = acceptance.Id }
                };
                if (acceptance.RepositoryId is not null)
                    problem.Extensions["repositoryId"] = acceptance.RepositoryId;
                return TypedResults.Conflict(problem);
            }
            return TypedResults.Accepted($"/acceptances/{acceptance.Id}", acceptance);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)))
          .WithSummary("Accept an assignment")
          .WithDescription("Records the acceptance and returns 202 Accepted. A background worker then creates the repository record " +
                           "and a notification; poll the Location URL until status is Completed. Accepting again returns 409.");

        app.MapGet("/acceptances", async (ClaimsPrincipal principal, IAcceptanceService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListForStudentAsync(principal.GetUserId(), ct)))
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)))
            .WithSummary("List the signed-in student's assignment acceptances, newest first")
            .WithDescription("Lets a client show which assignments the student has accepted and whether each repository is ready.");

        app.MapGet("/assignments/{id:guid}/acceptances", async Task<Results<Ok<IReadOnlyList<AcceptanceResponse>>, NotFound>> (
            Guid id, IAcceptanceService service, CancellationToken ct) =>
        {
            var list = await service.ListForAssignmentAsync(id, ct);
            return list is null ? TypedResults.NotFound() : TypedResults.Ok(list);
        }).RequireAuthorization()
          .WithSummary("List who has accepted an assignment")
          .WithDescription("Lets the class and the instructor see how many students accepted, oldest first. Account names are already public through GET /users/{id}.");

        app.MapGet("/acceptances/{id:guid}", async Task<Results<Ok<AcceptanceResponse>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, IAcceptanceService service, CancellationToken ct) =>
        {
            var acceptance = await service.GetAsync(id, ct);
            if (acceptance is null)
                return TypedResults.NotFound();
            if (!principal.IsInRole(nameof(UserRole.Instructor)) && acceptance.StudentId != principal.GetUserId())
                return TypedResults.Forbid();
            return TypedResults.Ok(acceptance);
        }).RequireAuthorization()
          .WithSummary("Get the status of an assignment acceptance");

        app.MapGet("/repositories/{id:guid}", async Task<Results<Ok<RepositoryResponse>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, IAcceptanceService service, CancellationToken ct) =>
        {
            var repository = await service.GetRepositoryAsync(id, ct);
            if (repository is null)
                return TypedResults.NotFound();
            if (!principal.IsInRole(nameof(UserRole.Instructor)) && repository.StudentId != principal.GetUserId())
                return TypedResults.Forbid();
            return TypedResults.Ok(repository);
        }).RequireAuthorization()
          .WithSummary("Get a repository record");
    }
}
