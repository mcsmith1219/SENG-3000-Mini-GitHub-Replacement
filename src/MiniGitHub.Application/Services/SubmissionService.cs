using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Application;

public interface ISubmissionService
{
    Task<SubmissionCreationResult> CreateAsync(Guid studentId, Guid assignmentId, string repositoryUrl, CancellationToken ct);
    Task<SubmissionResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<SubmissionResponse?> MarkReviewedAsync(Guid id, CancellationToken ct);
    Task<SubmissionHistoryResponse?> GetHistoryAsync(Guid assignmentId, Guid studentId, CancellationToken ct);
    /// <summary>Every submission to the instructor's assignments, newest first.</summary>
    Task<IReadOnlyList<SubmissionResponse>> ListForInstructorAsync(Guid instructorId, CancellationToken ct);
}

public enum SubmissionCreationStatus { Created, AssignmentNotFound, DeadlineMissing }

public sealed record SubmissionCreationResult(SubmissionCreationStatus Status, SubmissionResponse? Submission);

public sealed class SubmissionService(
    IAssignmentRepository assignments, ISubmissionRepository submissions, IUnitOfWork unitOfWork, TimeProvider clock) : ISubmissionService
{
    public async Task<SubmissionCreationResult> CreateAsync(Guid studentId, Guid assignmentId, string repositoryUrl, CancellationToken ct)
    {
        var assignment = await assignments.GetAsync(assignmentId, ct);
        if (assignment is null)
            return new(SubmissionCreationStatus.AssignmentNotFound, null);
        if (assignment.DueAt is null)
            return new(SubmissionCreationStatus.DeadlineMissing, null);
        // SUB-02: the server records the submission time; clients cannot choose it.
        var submission = new Submission(studentId, assignmentId, repositoryUrl, clock.GetUtcNow());
        submissions.Add(submission);
        await unitOfWork.SaveChangesAsync(ct);
        return new(SubmissionCreationStatus.Created, SubmissionResponse.FromSubmission(submission));
    }

    public async Task<SubmissionResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var submission = await submissions.GetAsync(id, ct);
        return submission is null ? null : SubmissionResponse.FromSubmission(submission);
    }

    public async Task<SubmissionResponse?> MarkReviewedAsync(Guid id, CancellationToken ct)
    {
        var submission = await submissions.GetAsync(id, ct);
        if (submission is null)
            return null;
        submission.MarkReviewed();
        await unitOfWork.SaveChangesAsync(ct);
        return SubmissionResponse.FromSubmission(submission);
    }

    public async Task<SubmissionHistoryResponse?> GetHistoryAsync(Guid assignmentId, Guid studentId, CancellationToken ct)
    {
        if (!await assignments.ExistsAsync(assignmentId, ct))
            return null;
        var history = SubmissionOrdering.NewestFirst(await submissions.ListForStudentAsync(assignmentId, studentId, ct))
            .Select(SubmissionResponse.FromSubmission).ToList();
        var latest = history.FirstOrDefault();
        return new SubmissionHistoryResponse(assignmentId, studentId, history.Count, latest?.SubmittedAt, latest, history);
    }

    public async Task<IReadOnlyList<SubmissionResponse>> ListForInstructorAsync(Guid instructorId, CancellationToken ct) =>
        SubmissionOrdering.NewestFirst(await submissions.ListForInstructorAsync(instructorId, ct))
            .Select(SubmissionResponse.FromSubmission).ToList();
}

public static class SubmissionOrdering
{
    /// <summary>
    /// Orders submissions from most recent to oldest. Submissions without a recorded timestamp
    /// (created before timing was tracked) come last; ties are broken by ID so the order is stable.
    /// </summary>
    public static IEnumerable<Submission> NewestFirst(IEnumerable<Submission> submissions) =>
        submissions.OrderByDescending(s => s.SubmittedAt.HasValue)
            .ThenByDescending(s => s.SubmittedAt)
            .ThenByDescending(s => s.Id);
}
