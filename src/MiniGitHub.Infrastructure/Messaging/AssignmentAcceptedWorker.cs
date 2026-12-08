using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniGitHub.Application;
using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Infrastructure.Messaging;

/// <summary>
/// Background worker for the assignment acceptance workflow. It takes <see cref="AssignmentAcceptedEvent"/>s off the
/// queue one at a time and hands each to <see cref="IAssignmentAcceptedHandler"/>, which creates the repository record
/// and the notification. On startup it queues any acceptances still pending, so none are lost if the process stopped.
/// </summary>
internal sealed class AssignmentAcceptedWorker(
    IEventQueue<AssignmentAcceptedEvent> queue,
    IServiceScopeFactory scopeFactory,
    ILogger<AssignmentAcceptedWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RequeuePendingAsync(stoppingToken);

        await foreach (var acceptedEvent in queue.DequeueAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<IAssignmentAcceptedHandler>();
                await handler.HandleAsync(acceptedEvent, stoppingToken);
                logger.LogInformation("Processed acceptance {AcceptanceId} for assignment {AssignmentId}.",
                    acceptedEvent.AcceptanceId, acceptedEvent.AssignmentId);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // The acceptance stays Pending and is retried the next time the worker starts.
                logger.LogError(ex, "Failed to process acceptance {AcceptanceId}.", acceptedEvent.AcceptanceId);
            }
        }
    }

    private async Task RequeuePendingAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IAssignmentAcceptedHandler>();
            var pending = await handler.GetPendingEventsAsync(ct);
            foreach (var acceptedEvent in pending)
                await queue.EnqueueAsync(acceptedEvent, ct);
            if (pending.Count > 0)
                logger.LogInformation("Requeued {Count} pending acceptance(s).", pending.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to requeue pending acceptances.");
        }
    }
}
