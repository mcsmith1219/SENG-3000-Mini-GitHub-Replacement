using MiniGitHub.Domain;

namespace MiniGitHub.Application.Abstractions;

/// <summary>Hashes and verifies account passwords.</summary>
public interface IPasswordHashService
{
    string Hash(User user, string password);
    bool Verify(User user, string passwordHash, string password);
}

/// <summary>A queue of events handled outside the request that raised them.</summary>
public interface IEventQueue<T>
{
    ValueTask EnqueueAsync(T item, CancellationToken ct);
    IAsyncEnumerable<T> DequeueAllAsync(CancellationToken ct);
}
