using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using MiniGitHub.Domain;

public static class AssignmentEndpoints
{
    public static void MapAssignmentEndpoints(this WebApplication app)
    {
        app.MapPost("/assignments", async Task<Results<Created<AssignmentResponse>, ValidationProblem>> (
            CreateAssignmentRequest request, ClaimsPrincipal principal, IAssignmentService service, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Title))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["title"] = ["Title is required."]
                });

            if (string.IsNullOrWhiteSpace(request.Description))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["description"] = ["Description is required."]
                });

            if (!TryParseDueAt(request.DueAt, out var dueAt))
                return DueAtProblem();

            var instructorId = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var assignment = await service.CreateAsync(instructorId, request.Title, request.Description, dueAt, ct);
            return TypedResults.Created($"/assignments/{assignment.Id}", assignment);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Instructor)))
          .WithSummary("Create an assignment");

        app.MapGet("/assignments", async (IAssignmentService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(ct)))
            .RequireAuthorization()
            .WithSummary("Browse available assignments");

        app.MapGet("/assignments/{id:guid}", async Task<Results<Ok<AssignmentResponse>, NotFound>> (
            Guid id, IAssignmentService service, CancellationToken ct) =>
        {
            var assignment = await service.GetAsync(id, ct);
            return assignment is null ? TypedResults.NotFound() : TypedResults.Ok(assignment);
        }).RequireAuthorization()
          .WithSummary("Get an assignment");

        app.MapPatch("/assignments/{id:guid}/due-date", async Task<Results<Ok<AssignmentResponse>, NotFound, ForbidHttpResult, ValidationProblem>> (
            Guid id, UpdateAssignmentDueDateRequest request, ClaimsPrincipal principal, IAssignmentService service, CancellationToken ct) =>
        {
            if (!TryParseDueAt(request.DueAt, out var dueAt))
                return DueAtProblem();
            var assignment = await service.GetAsync(id, ct);
            if (assignment is null)
                return TypedResults.NotFound();
            if (assignment.InstructorId != Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!))
                return TypedResults.Forbid();
            var updated = await service.SetDueAtAsync(id, dueAt, ct);
            return updated is null ? TypedResults.NotFound() : TypedResults.Ok(updated);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Instructor)))
          .WithSummary("Set or change an assignment due date");

        app.MapGet("/assignments/{id:guid}/submissions", async Task<Results<Ok<IReadOnlyList<SubmissionResponse>>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, IAssignmentService service, CancellationToken ct) =>
        {
            var assignment = await service.GetAsync(id, ct);
            if (assignment is null)
                return TypedResults.NotFound();
            if (assignment.InstructorId != Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!))
                return TypedResults.Forbid();
            return TypedResults.Ok(await service.GetSubmissionsAsync(id, ct));
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Instructor)))
          .WithSummary("List submissions for an assignment")
          .WithDescription("Returns all submissions for the assignment to its creating instructor.");

        app.MapGet("/assignments/{id:guid}/submissions/latest", async Task<Results<Ok<IReadOnlyList<SubmissionResponse>>, NotFound, ForbidHttpResult>> (
            Guid id, ClaimsPrincipal principal, IAssignmentService service, CancellationToken ct) =>
        {
            var assignment = await service.GetAsync(id, ct);
            if (assignment is null)
                return TypedResults.NotFound();
            if (assignment.InstructorId != Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!))
                return TypedResults.Forbid();
            return TypedResults.Ok(await service.GetLatestSubmissionsAsync(id, ct));
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Instructor)))
          .WithSummary("List each student's latest submission for an assignment")
          .WithDescription("Returns only the most recent submission from each student, to the assignment's creating instructor.");

        app.MapGet("/assignments/{id:guid}/submissions/mine", async Task<Results<Ok<SubmissionHistoryResponse>, NotFound>> (
            Guid id, ClaimsPrincipal principal, ISubmissionService service, CancellationToken ct) =>
        {
            var studentId = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var history = await service.GetHistoryAsync(id, studentId, ct);
            return history is null ? TypedResults.NotFound() : TypedResults.Ok(history);
        }).RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)))
          .WithSummary("Get the signed-in student's submission history for an assignment")
          .WithDescription("Returns every submission the student made for the assignment, newest first, plus the latest submission and its timestamp.");
    }

    private static bool TryParseDueAt(string? value, out DateTimeOffset dueAt) =>
        DateTimeOffset.TryParseExact(value,
            ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dueAt);

    private static ValidationProblem DueAtProblem() => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        ["dueAt"] = ["Due date must be an ISO 8601 timestamp with seconds and an explicit offset."]
    });
}

/// <summary>Title, description, and deadline for a new assignment.</summary>
public sealed record CreateAssignmentRequest(string? Title, string? Description, string? DueAt);

/// <summary>Deadline to set on an existing assignment.</summary>
public sealed record UpdateAssignmentDueDateRequest(string? DueAt);

/// <summary>An assignment and its creating instructor.</summary>
public sealed record AssignmentResponse(Guid Id, Guid InstructorId, string Title, string Description, DateTimeOffset? DueAt);
