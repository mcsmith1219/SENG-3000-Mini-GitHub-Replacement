using MiniGitHub.Domain;

namespace MiniGitHub.Application.Abstractions;

// Ports the Application layer needs from persistence. The Infrastructure layer implements them with
// EF Core and SQLite, so business rules here never depend on a database technology.
// Entities returned by Get/Find methods are tracked: changes to them are saved by IUnitOfWork.

public interface IUserRepository
{
    Task<User?> GetAsync(Guid id, CancellationToken ct);
    void Add(User user);
}

public interface IAssignmentRepository
{
    Task<Assignment?> GetAsync(Guid id, CancellationToken ct);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct);
    /// <summary>All assignments ordered by title, then ID.</summary>
    Task<IReadOnlyList<Assignment>> ListAsync(CancellationToken ct);
    void Add(Assignment assignment);
}

public interface ISubmissionRepository
{
    Task<Submission?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Submission>> ListForAssignmentAsync(Guid assignmentId, CancellationToken ct);
    Task<IReadOnlyList<Submission>> ListForStudentAsync(Guid assignmentId, Guid studentId, CancellationToken ct);
    Task<IReadOnlyList<Submission>> ListForInstructorAsync(Guid instructorId, CancellationToken ct);
    void Add(Submission submission);
}

/// <summary>Stores the <see cref="Repository"/> records (student repositories) created on acceptance.</summary>
public interface IRepositoryRecordRepository
{
    Task<Repository?> GetAsync(Guid id, CancellationToken ct);
    Task<Repository?> FindAsync(Guid studentId, Guid assignmentId, CancellationToken ct);
    void Add(Repository repository);
}

public interface IAcceptanceRepository
{
    Task<AssignmentAcceptance?> GetAsync(Guid id, CancellationToken ct);
    Task<AssignmentAcceptance?> FindAsync(Guid studentId, Guid assignmentId, CancellationToken ct);
    Task<IReadOnlyList<AssignmentAcceptance>> ListPendingAsync(CancellationToken ct);
    /// <summary>The student's acceptances, newest first.</summary>
    Task<IReadOnlyList<AssignmentAcceptance>> ListForStudentAsync(Guid studentId, CancellationToken ct);
    /// <summary>Everyone's acceptances of the assignment, oldest first.</summary>
    Task<IReadOnlyList<AssignmentAcceptance>> ListForAssignmentAsync(Guid assignmentId, CancellationToken ct);
    void Add(AssignmentAcceptance acceptance);
}

public interface INotificationRepository
{
    /// <summary>The recipient's notifications, newest first.</summary>
    Task<IReadOnlyList<Notification>> ListForRecipientAsync(Guid recipientId, CancellationToken ct);
    void Add(Notification notification);
}

public interface IUnitOfWork
{
    /// <summary>Saves all pending changes in one transaction.</summary>
    /// <exception cref="DuplicateRecordException">A uniqueness rule in the database rejected the changes.</exception>
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>Thrown when saving would break a uniqueness rule, for example a second acceptance by the same student.</summary>
public sealed class DuplicateRecordException(Exception innerException)
    : Exception("The record conflicts with an existing record.", innerException);
