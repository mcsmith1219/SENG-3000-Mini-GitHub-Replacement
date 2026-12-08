using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Application;

public interface IAcceptanceService
{
    /// <summary>
    /// Records the acceptance and queues an <see cref="AssignmentAcceptedEvent"/>. The repository record is
    /// created afterwards by the background worker (see <see cref="IAssignmentAcceptedHandler"/>).
    /// </summary>
    Task<AcceptResult> AcceptAsync(Guid studentId, Guid assignmentId, CancellationToken ct);
    Task<AcceptanceResponse?> GetAsync(Guid id, CancellationToken ct);
    /// <summary>The student's acceptances, newest first.</summary>
    Task<IReadOnlyList<AcceptanceResponse>> ListForStudentAsync(Guid studentId, CancellationToken ct);
    /// <summary>Who has accepted the assignment, oldest first; null when the assignment does not exist.</summary>
    Task<IReadOnlyList<AcceptanceResponse>?> ListForAssignmentAsync(Guid assignmentId, CancellationToken ct);
    Task<RepositoryResponse?> GetRepositoryAsync(Guid id, CancellationToken ct);
}

public enum AcceptOutcome { Accepted, AssignmentNotFound, AlreadyAccepted }

public sealed record AcceptResult(AcceptOutcome Outcome, AcceptanceResponse? Acceptance);

public sealed class AcceptanceService(
    IAssignmentRepository assignments,
    IAcceptanceRepository acceptances,
    IRepositoryRecordRepository repositories,
    IUnitOfWork unitOfWork,
    IEventQueue<AssignmentAcceptedEvent> queue,
    TimeProvider clock) : IAcceptanceService
{
    public async Task<AcceptResult> AcceptAsync(Guid studentId, Guid assignmentId, CancellationToken ct)
    {
        if (!await assignments.ExistsAsync(assignmentId, ct))
            return new(AcceptOutcome.AssignmentNotFound, null);

        // ACC-03: a student can accept an assignment only once.
        var existing = await acceptances.FindAsync(studentId, assignmentId, ct);
        if (existing is not null)
            return new(AcceptOutcome.AlreadyAccepted, AcceptanceResponse.FromAcceptance(existing));

        var acceptance = new AssignmentAcceptance(studentId, assignmentId, clock.GetUtcNow());
        acceptances.Add(acceptance);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DuplicateRecordException)
        {
            // A concurrent request accepted the same assignment first; the unique index rejected this one.
            existing = await acceptances.FindAsync(studentId, assignmentId, ct);
            if (existing is null)
                throw;
            return new(AcceptOutcome.AlreadyAccepted, AcceptanceResponse.FromAcceptance(existing));
        }

        // The acceptance is saved before the event is queued, so a restart cannot lose it:
        // pending acceptances are queued again when the worker starts.
        await queue.EnqueueAsync(acceptance.ToEvent(), CancellationToken.None);
        return new(AcceptOutcome.Accepted, AcceptanceResponse.FromAcceptance(acceptance));
    }

    public async Task<AcceptanceResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var acceptance = await acceptances.GetAsync(id, ct);
        return acceptance is null ? null : AcceptanceResponse.FromAcceptance(acceptance);
    }

    public async Task<IReadOnlyList<AcceptanceResponse>> ListForStudentAsync(Guid studentId, CancellationToken ct) =>
        (await acceptances.ListForStudentAsync(studentId, ct)).Select(AcceptanceResponse.FromAcceptance).ToList();

    public async Task<IReadOnlyList<AcceptanceResponse>?> ListForAssignmentAsync(Guid assignmentId, CancellationToken ct)
    {
        if (!await assignments.ExistsAsync(assignmentId, ct))
            return null;
        return (await acceptances.ListForAssignmentAsync(assignmentId, ct)).Select(AcceptanceResponse.FromAcceptance).ToList();
    }

    public async Task<RepositoryResponse?> GetRepositoryAsync(Guid id, CancellationToken ct)
    {
        var repository = await repositories.GetAsync(id, ct);
        return repository is null ? null : RepositoryResponse.FromRepository(repository);
    }
}
