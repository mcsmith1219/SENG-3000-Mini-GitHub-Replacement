using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

public interface IRepositoryService
{
    Task<AcceptanceResult> AcceptAsync(Guid studentId, Guid assignmentId, CancellationToken ct);
    Task<RepositoryResponse?> GetAsync(Guid id, CancellationToken ct);
}

public enum AcceptanceStatus { Created, AssignmentNotFound, AlreadyAccepted }

public sealed record AcceptanceResult(AcceptanceStatus Status, RepositoryResponse? Repository);

public sealed class RepositoryService(MiniGitHubDbContext db, TimeProvider clock) : IRepositoryService
{
    public async Task<AcceptanceResult> AcceptAsync(Guid studentId, Guid assignmentId, CancellationToken ct)
    {
        if (!await db.Assignments.AnyAsync(a => a.Id == assignmentId, ct))
            return new(AcceptanceStatus.AssignmentNotFound, null);
        var existing = await FindExistingAsync(studentId, assignmentId, ct);
        if (existing is not null)
            return new(AcceptanceStatus.AlreadyAccepted, existing);

        var repository = new Repository(studentId, assignmentId, clock.GetUtcNow());
        db.Repositories.Add(repository);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent request accepted the same assignment first; the unique index rejected this one.
            db.Entry(repository).State = EntityState.Detached;
            existing = await FindExistingAsync(studentId, assignmentId, ct);
            if (existing is null)
                throw;
            return new(AcceptanceStatus.AlreadyAccepted, existing);
        }
        return new(AcceptanceStatus.Created, RepositoryResponse.FromRepository(repository));
    }

    private async Task<RepositoryResponse?> FindExistingAsync(Guid studentId, Guid assignmentId, CancellationToken ct)
    {
        var repository = await db.Repositories.AsNoTracking()
            .SingleOrDefaultAsync(r => r.StudentId == studentId && r.AssignmentId == assignmentId, ct);
        return repository is null ? null : RepositoryResponse.FromRepository(repository);
    }

    public async Task<RepositoryResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var repository = await db.Repositories.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        return repository is null ? null : RepositoryResponse.FromRepository(repository);
    }
}
