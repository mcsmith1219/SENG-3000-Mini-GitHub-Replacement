using Microsoft.EntityFrameworkCore;
using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Infrastructure.Persistence;

// EF Core implementations of the Application layer's persistence ports.

internal sealed class UserRepository(MiniGitHubDbContext db) : IUserRepository
{
    public Task<User?> GetAsync(Guid id, CancellationToken ct) => db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
    public void Add(User user) => db.Users.Add(user);
}

internal sealed class AssignmentRepository(MiniGitHubDbContext db) : IAssignmentRepository
{
    public Task<Assignment?> GetAsync(Guid id, CancellationToken ct) => db.Assignments.SingleOrDefaultAsync(a => a.Id == id, ct);
    public Task<bool> ExistsAsync(Guid id, CancellationToken ct) => db.Assignments.AnyAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<Assignment>> ListAsync(CancellationToken ct) =>
        await db.Assignments.AsNoTracking().OrderBy(a => a.Title).ThenBy(a => a.Id).ToListAsync(ct);

    public void Add(Assignment assignment) => db.Assignments.Add(assignment);
}

internal sealed class SubmissionRepository(MiniGitHubDbContext db) : ISubmissionRepository
{
    public Task<Submission?> GetAsync(Guid id, CancellationToken ct) =>
        db.Submissions.Include(s => s.Assignment).SingleOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<Submission>> ListForAssignmentAsync(Guid assignmentId, CancellationToken ct) =>
        await db.Submissions.AsNoTracking().Include(s => s.Assignment)
            .Where(s => s.AssignmentId == assignmentId).ToListAsync(ct);

    public async Task<IReadOnlyList<Submission>> ListForStudentAsync(Guid assignmentId, Guid studentId, CancellationToken ct) =>
        await db.Submissions.AsNoTracking().Include(s => s.Assignment)
            .Where(s => s.AssignmentId == assignmentId && s.StudentId == studentId).ToListAsync(ct);

    public async Task<IReadOnlyList<Submission>> ListForInstructorAsync(Guid instructorId, CancellationToken ct) =>
        await db.Submissions.AsNoTracking().Include(s => s.Assignment)
            .Where(s => s.Assignment != null && s.Assignment.InstructorId == instructorId).ToListAsync(ct);

    public void Add(Submission submission) => db.Submissions.Add(submission);
}

internal sealed class RepositoryRecordRepository(MiniGitHubDbContext db) : IRepositoryRecordRepository
{
    public Task<Repository?> GetAsync(Guid id, CancellationToken ct) => db.Repositories.SingleOrDefaultAsync(r => r.Id == id, ct);

    public Task<Repository?> FindAsync(Guid studentId, Guid assignmentId, CancellationToken ct) =>
        db.Repositories.SingleOrDefaultAsync(r => r.StudentId == studentId && r.AssignmentId == assignmentId, ct);

    public void Add(Repository repository) => db.Repositories.Add(repository);
}

internal sealed class AcceptanceRepository(MiniGitHubDbContext db) : IAcceptanceRepository
{
    public Task<AssignmentAcceptance?> GetAsync(Guid id, CancellationToken ct) =>
        db.AssignmentAcceptances.SingleOrDefaultAsync(a => a.Id == id, ct);

    public Task<AssignmentAcceptance?> FindAsync(Guid studentId, Guid assignmentId, CancellationToken ct) =>
        db.AssignmentAcceptances.SingleOrDefaultAsync(a => a.StudentId == studentId && a.AssignmentId == assignmentId, ct);

    public async Task<IReadOnlyList<AssignmentAcceptance>> ListPendingAsync(CancellationToken ct) =>
        await db.AssignmentAcceptances.AsNoTracking().Where(a => a.Status == AcceptanceStatus.Pending).ToListAsync(ct);

    public async Task<IReadOnlyList<AssignmentAcceptance>> ListForStudentAsync(Guid studentId, CancellationToken ct) =>
        (await db.AssignmentAcceptances.AsNoTracking().Where(a => a.StudentId == studentId).ToListAsync(ct))
            .OrderByDescending(a => a.AcceptedAt).ToList();

    public async Task<IReadOnlyList<AssignmentAcceptance>> ListForAssignmentAsync(Guid assignmentId, CancellationToken ct) =>
        (await db.AssignmentAcceptances.AsNoTracking().Where(a => a.AssignmentId == assignmentId).ToListAsync(ct))
            .OrderBy(a => a.AcceptedAt).ToList();

    public void Add(AssignmentAcceptance acceptance) => db.AssignmentAcceptances.Add(acceptance);
}

internal sealed class NotificationRepository(MiniGitHubDbContext db) : INotificationRepository
{
    public async Task<IReadOnlyList<Notification>> ListForRecipientAsync(Guid recipientId, CancellationToken ct)
    {
        var notifications = await db.Notifications.AsNoTracking().Where(n => n.RecipientId == recipientId).ToListAsync(ct);
        // SQLite cannot order by DateTimeOffset in SQL, so order in memory.
        return notifications.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).ToList();
    }

    public void Add(Notification notification) => db.Notifications.Add(notification);
}

internal sealed class UnitOfWork(MiniGitHubDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 })
        {
            // SQLITE_CONSTRAINT: stop tracking the rejected entities so later queries in this scope see only saved data.
            foreach (var entry in ex.Entries)
                entry.State = EntityState.Detached;
            throw new DuplicateRecordException(ex);
        }
    }
}
