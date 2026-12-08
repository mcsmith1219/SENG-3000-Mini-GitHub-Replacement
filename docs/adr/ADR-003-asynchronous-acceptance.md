# ADR-003: Process assignment acceptance asynchronously

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Group 5

## Context

When a student accepts an assignment, the system must create a repository record (ACC-02) and generate a
notification. In a real system, creating a repository means calling a Git host such as GitHub, which can be slow
or temporarily unavailable. Many students tend to accept an assignment at the same time, right after it is posted.
The course also requires at least one asynchronous workflow.

## Decision

Acceptance is split into a fast synchronous part and a slower asynchronous part:

1. **In the request:** the Application layer checks that the assignment exists and that the student has not
   already accepted it, saves an `AssignmentAcceptance` with status `Pending`, and puts an
   `AssignmentAcceptedEvent` on a queue. The API returns `202 Accepted` with a `Location` of `/acceptances/{id}`.
2. **In the background:** `AssignmentAcceptedWorker`, a .NET `BackgroundService`, takes events off the queue one
   at a time. For each one it creates the `Repository` record, creates a `Notification` for the student, and marks
   the acceptance `Completed`, all in one database transaction.

The queue is an in-memory `System.Threading.Channels` channel, behind the `IEventQueue<T>` interface.

To avoid losing work, the acceptance is saved **before** the event is queued. When the worker starts, it queues
every acceptance that is still `Pending`. The handler ignores acceptances that are already `Completed`, so an event
that is delivered twice does no harm.

## Alternatives considered

- **Create the repository record inside the request.** Simplest, and the first version did this. But the student
  waits for every step, and a slow or failing Git host would make the request slow or fail.
- **RabbitMQ or Azure Service Bus.** Durable, and supports several API instances and workers. But they add a
  broker to install, run and secure, which is more than a single-instance student project needs.
- **A job library such as Hangfire.** Adds retries and a dashboard, but adds a dependency and its own database
  tables for one workflow.

## Consequences

- Accepting returns quickly, even when many students accept at once, and the API keeps answering while the worker
  catches up.
- The client must handle a two-step result: `202 Accepted`, then check `GET /acceptances/{id}` until the status is
  `Completed`. The student can also see a notification in `GET /notifications`.
- The in-memory queue lives in one process. It only works with one API instance, and queued events are lost if the
  process stops. Saving the acceptance first and requeuing pending ones at startup means no acceptance is lost.
- If the handler fails, the acceptance stays `Pending` and is retried at the next startup. There is no automatic
  retry while the process keeps running yet.
- Because the queue is behind `IEventQueue<T>`, it can be replaced by RabbitMQ or Azure Service Bus in the
  Infrastructure layer without changing the Application layer. A real GitHub call would be added in the handler.
