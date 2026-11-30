using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

public interface IRepositoryService
{
    Task<AcceptanceResult> AcceptAsync(Guid studentId, Guid assignmentId, CancellationToken ct);
    Task<RepositoryResponse?> GetAsync(Guid id, CancellationToken ct);
}

public enum AcceptanceStatus { Created, AssignmentNotFound }

public sealed record AcceptanceResult(AcceptanceStatus Status, RepositoryResponse? Repository);

public sealed class RepositoryService(MiniGitHubDbContext db, TimeProvider clock) : IRepositoryService
{
    public async Task<AcceptanceResult> AcceptAsync(Guid studentId, Guid assignmentId, CancellationToken ct)
    {
        if (!await db.Assignments.AnyAsync(a => a.Id == assignmentId, ct))
            return new(AcceptanceStatus.AssignmentNotFound, null);
        var repository = new Repository(studentId, assignmentId, clock.GetUtcNow());
        db.Repositories.Add(repository);
        await db.SaveChangesAsync(ct);
        return new(AcceptanceStatus.Created, RepositoryResponse.FromRepository(repository));
    }

    public async Task<RepositoryResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var repository = await db.Repositories.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        return repository is null ? null : RepositoryResponse.FromRepository(repository);
    }
}
