using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Application;

/// <summary>The asynchronous half of assignment acceptance, run by the background worker.</summary>
public interface IAssignmentAcceptedHandler
{
    Task HandleAsync(AssignmentAcceptedEvent acceptedEvent, CancellationToken ct);

    /// <summary>Events for acceptances that were saved but not completed, for example because the process stopped.</summary>
    Task<IReadOnlyList<AssignmentAcceptedEvent>> GetPendingEventsAsync(CancellationToken ct);
}

public sealed class AssignmentAcceptedHandler(
    IAcceptanceRepository acceptances,
    IAssignmentRepository assignments,
    IRepositoryRecordRepository repositories,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IAssignmentAcceptedHandler
{
    public async Task HandleAsync(AssignmentAcceptedEvent acceptedEvent, CancellationToken ct)
    {
        var acceptance = await acceptances.GetAsync(acceptedEvent.AcceptanceId, ct);
        // Handling is idempotent: an event delivered twice does nothing the second time.
        if (acceptance is null || acceptance.Status == AcceptanceStatus.Completed)
            return;

        var now = clock.GetUtcNow();
        // ACC-02: create the repository record for the student and assignment (reusing one if it already exists).
        var repository = await repositories.FindAsync(acceptance.StudentId, acceptance.AssignmentId, ct);
        if (repository is null)
        {
            repository = new Repository(acceptance.StudentId, acceptance.AssignmentId, now);
            repositories.Add(repository);
        }

        var assignment = await assignments.GetAsync(acceptance.AssignmentId, ct);
        var title = assignment?.Title ?? "your assignment";
        notifications.Add(new Notification(acceptance.StudentId, $"Your repository for \"{title}\" is ready.", now, repository.Id));

        acceptance.Complete(repository.Id, now);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AssignmentAcceptedEvent>> GetPendingEventsAsync(CancellationToken ct) =>
        (await acceptances.ListPendingAsync(ct)).Select(a => a.ToEvent()).ToList();
}
