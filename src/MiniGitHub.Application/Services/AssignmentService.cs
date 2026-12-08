using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Application;

public interface IAssignmentService
{
    Task<AssignmentResponse> CreateAsync(Guid instructorId, string title, string description, DateTimeOffset dueAt, CancellationToken ct);
    Task<IReadOnlyList<AssignmentResponse>> ListAsync(CancellationToken ct);
    Task<AssignmentResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<AssignmentResponse?> SetDueAtAsync(Guid id, DateTimeOffset dueAt, CancellationToken ct);
    /// <summary>Every submission for the assignment (its full submission history), newest first.</summary>
    Task<IReadOnlyList<SubmissionResponse>> GetSubmissionsAsync(Guid id, CancellationToken ct);
    /// <summary>Only each student's most recent submission for the assignment.</summary>
    Task<IReadOnlyList<SubmissionResponse>> GetLatestSubmissionsAsync(Guid id, CancellationToken ct);
}

public sealed class AssignmentService(
    IAssignmentRepository assignments, ISubmissionRepository submissions, IUnitOfWork unitOfWork) : IAssignmentService
{
    public async Task<AssignmentResponse> CreateAsync(Guid instructorId, string title, string description, DateTimeOffset dueAt, CancellationToken ct)
    {
        var assignment = new Assignment(instructorId, title, description, dueAt);
        assignments.Add(assignment);
        await unitOfWork.SaveChangesAsync(ct);
        return AssignmentResponse.FromAssignment(assignment);
    }

    public async Task<IReadOnlyList<AssignmentResponse>> ListAsync(CancellationToken ct) =>
        (await assignments.ListAsync(ct)).Select(AssignmentResponse.FromAssignment).ToList();

    public async Task<AssignmentResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var assignment = await assignments.GetAsync(id, ct);
        return assignment is null ? null : AssignmentResponse.FromAssignment(assignment);
    }

    public async Task<AssignmentResponse?> SetDueAtAsync(Guid id, DateTimeOffset dueAt, CancellationToken ct)
    {
        var assignment = await assignments.GetAsync(id, ct);
        if (assignment is null)
            return null;
        assignment.SetDueAt(dueAt);
        await unitOfWork.SaveChangesAsync(ct);
        return AssignmentResponse.FromAssignment(assignment);
    }

    public async Task<IReadOnlyList<SubmissionResponse>> GetSubmissionsAsync(Guid id, CancellationToken ct) =>
        SubmissionOrdering.NewestFirst(await submissions.ListForAssignmentAsync(id, ct))
            .Select(SubmissionResponse.FromSubmission).ToList();

    public async Task<IReadOnlyList<SubmissionResponse>> GetLatestSubmissionsAsync(Guid id, CancellationToken ct) =>
        (await submissions.ListForAssignmentAsync(id, ct))
            .GroupBy(s => s.StudentId)
            .Select(g => SubmissionOrdering.NewestFirst(g).First())
            .OrderBy(s => s.StudentId)
            .Select(SubmissionResponse.FromSubmission).ToList();
}
