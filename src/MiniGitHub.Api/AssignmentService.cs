using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

public interface IAssignmentService
{
    Task<AssignmentResponse> CreateAsync(Guid instructorId, string title, DateTimeOffset dueAt, CancellationToken ct);
    Task<AssignmentResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<AssignmentResponse?> SetDueAtAsync(Guid id, DateTimeOffset dueAt, CancellationToken ct);
    Task<IReadOnlyList<SubmissionResponse>> GetSubmissionsAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<SubmissionResponse>> GetLatestSubmissionsAsync(Guid id, CancellationToken ct);
}

public sealed class AssignmentService(MiniGitHubDbContext db) : IAssignmentService
{
    public async Task<AssignmentResponse> CreateAsync(Guid instructorId, string title, DateTimeOffset dueAt, CancellationToken ct)
    {
        var assignment = new Assignment(instructorId, title, dueAt);
        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(ct);
        return new AssignmentResponse(assignment.Id, assignment.InstructorId, assignment.Title, assignment.DueAt);
    }

    public Task<AssignmentResponse?> GetAsync(Guid id, CancellationToken ct) =>
        db.Assignments.AsNoTracking().Where(a => a.Id == id)
            .Select(a => new AssignmentResponse(a.Id, a.InstructorId, a.Title, a.DueAt)).SingleOrDefaultAsync(ct);

    public async Task<AssignmentResponse?> SetDueAtAsync(Guid id, DateTimeOffset dueAt, CancellationToken ct)
    {
        var assignment = await db.Assignments.FindAsync([id], ct);
        if (assignment is null)
            return null;
        assignment.SetDueAt(dueAt);
        await db.SaveChangesAsync(ct);
        return new AssignmentResponse(assignment.Id, assignment.InstructorId, assignment.Title, assignment.DueAt);
    }

    public async Task<IReadOnlyList<SubmissionResponse>> GetSubmissionsAsync(Guid id, CancellationToken ct)
    {
        var submissions = await db.Submissions.AsNoTracking().Include(s => s.Assignment)
            .Where(s => s.AssignmentId == id).OrderBy(s => s.Id).ToListAsync(ct);
        return submissions.Select(SubmissionResponse.FromSubmission).ToList();
    }

    public async Task<IReadOnlyList<SubmissionResponse>> GetLatestSubmissionsAsync(Guid id, CancellationToken ct)
    {
        var submissions = await db.Submissions.AsNoTracking().Include(s => s.Assignment)
            .Where(s => s.AssignmentId == id).ToListAsync(ct);
        return submissions.GroupBy(s => s.StudentId)
            .Select(g => SubmissionOrdering.NewestFirst(g).First())
            .OrderBy(s => s.StudentId)
            .Select(SubmissionResponse.FromSubmission).ToList();
    }
}
