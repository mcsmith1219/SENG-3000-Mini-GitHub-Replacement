using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

public interface ISubmissionService
{
    Task<SubmissionCreationResult> CreateAsync(Guid studentId, Guid assignmentId, string repositoryUrl, CancellationToken ct);
    Task<SubmissionResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<SubmissionResponse?> MarkReviewedAsync(Guid id, CancellationToken ct);
    Task<SubmissionHistoryResponse?> GetHistoryAsync(Guid assignmentId, Guid studentId, CancellationToken ct);
}

public enum SubmissionCreationStatus { Created, AssignmentNotFound, DeadlineMissing }

public sealed record SubmissionCreationResult(SubmissionCreationStatus Status, SubmissionResponse? Submission);

public sealed class SubmissionService(MiniGitHubDbContext db, TimeProvider clock) : ISubmissionService
{
    public async Task<SubmissionCreationResult> CreateAsync(Guid studentId, Guid assignmentId, string repositoryUrl, CancellationToken ct)
    {
        var assignment = await db.Assignments.SingleOrDefaultAsync(a => a.Id == assignmentId, ct);
        if (assignment is null)
            return new(SubmissionCreationStatus.AssignmentNotFound, null);
        if (assignment.DueAt is null)
            return new(SubmissionCreationStatus.DeadlineMissing, null);
        var submission = new Submission(studentId, assignmentId, repositoryUrl, clock.GetUtcNow());
        db.Submissions.Add(submission);
        await db.SaveChangesAsync(ct);
        return new(SubmissionCreationStatus.Created, SubmissionResponse.FromSubmission(submission));
    }

    public async Task<SubmissionResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var submission = await db.Submissions.AsNoTracking().Include(s => s.Assignment).SingleOrDefaultAsync(s => s.Id == id, ct);
        return submission is null ? null : SubmissionResponse.FromSubmission(submission);
    }

    public async Task<SubmissionResponse?> MarkReviewedAsync(Guid id, CancellationToken ct)
    {
        var submission = await db.Submissions.Include(s => s.Assignment).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (submission is null)
            return null;
        submission.MarkReviewed();
        await db.SaveChangesAsync(ct);
        return SubmissionResponse.FromSubmission(submission);
    }

    public async Task<SubmissionHistoryResponse?> GetHistoryAsync(Guid assignmentId, Guid studentId, CancellationToken ct)
    {
        if (!await db.Assignments.AnyAsync(a => a.Id == assignmentId, ct))
            return null;
        var submissions = await db.Submissions.AsNoTracking().Include(s => s.Assignment)
            .Where(s => s.AssignmentId == assignmentId && s.StudentId == studentId).ToListAsync(ct);
        var history = SubmissionOrdering.NewestFirst(submissions).Select(SubmissionResponse.FromSubmission).ToList();
        var latest = history.FirstOrDefault();
        return new SubmissionHistoryResponse(assignmentId, studentId, history.Count, latest?.SubmittedAt, latest, history);
    }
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
