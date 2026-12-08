using System.Threading.Channels;
using MiniGitHub.Application.Abstractions;

namespace MiniGitHub.Infrastructure.Messaging;

/// <summary>An in-process queue backed by <see cref="Channel{T}"/>. Events live only in memory; see the worker for recovery.</summary>
internal sealed class InMemoryEventQueue<T> : IEventQueue<T>
{
    private readonly Channel<T> channel = Channel.CreateUnbounded<T>(new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(T item, CancellationToken ct) => channel.Writer.WriteAsync(item, ct);

    public IAsyncEnumerable<T> DequeueAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}
