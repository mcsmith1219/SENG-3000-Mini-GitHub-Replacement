using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

public interface ISubmissionService
{
    Task<SubmissionCreationResult> CreateAsync(Guid studentId, Guid assignmentId, string repositoryUrl, CancellationToken ct);
    Task<SubmissionResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<SubmissionResponse?> MarkReviewedAsync(Guid id, CancellationToken ct);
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
}
