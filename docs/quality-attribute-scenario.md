# Quality attribute scenario: performance under a burst of acceptances

When an instructor posts an assignment, many students tend to accept it within the same minute.
This scenario checks that the asynchronous acceptance workflow (ADR-003) handles that burst.

| Part | Scenario |
| --- | --- |
| **Source** | Students |
| **Stimulus** | 100 students accept the same assignment at the same moment. |
| **Artifact** | Web API (`POST /assignments/{id}/accept`), event queue, Background Worker, SQLite database |
| **Environment** | Normal operation, one API instance, an empty queue at the start |
| **Response** | Every request is accepted without error. The worker creates exactly one repository record and one notification for each student, and no duplicates. |
| **Response measure** | All 100 requests return `202 Accepted`, and all 100 repository records exist, within 5 seconds of the first request. |

## How the architecture supports it

- **Short requests.** The request only checks for a duplicate, saves one row and queues an event (ADR-003).
  The slower work happens in the worker, so requests do not wait on each other for it.
- **Duplicate safety under load.** The unique index on (StudentId, AssignmentId) in SQLite (ADR-002) rejects a
  duplicate even when two requests from the same student arrive together.
- **No lost work.** Each acceptance is saved before its event is queued, and pending acceptances are requeued when
  the worker starts.

## Measurement

`tests/MiniGitHub.Tests/QualityScenarioTests.cs` runs this scenario automatically: it creates 100 student accounts,
sends 100 acceptance requests at once, and waits for the worker. The test fails if any request is not `202`, or if
all repository records do not exist within 5 seconds.

Results on a team member's laptop (in-process test server, SQLite with connection pooling, logging at warning level):

| Run | All 100 requests answered | All 100 repository records created |
| --- | --- | --- |
| 1 | 2.14 s | 2.17 s |
| 2 | 1.96 s | 1.99 s |

**The scenario is met** with about 3 seconds to spare. The worker keeps up with the requests: the last repository
record is created about 30 ms after the last response.

## Risks and trade-offs

- SQLite allows one writer at a time, so writes queue up inside the database. Much larger bursts, or several API
  instances, would call for SQL Server or PostgreSQL and a shared queue such as RabbitMQ.
- The measurement runs the client and server on one machine. Real network latency would add time per request but
  would not change the worker's throughput.
