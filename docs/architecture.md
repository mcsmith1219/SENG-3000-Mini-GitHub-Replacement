# Architecture

## Container diagram

The system is made of four containers. The Web API and the Background Worker run in the same ASP.NET Core
process, but they are separate units of work: the API answers HTTP requests, and the worker processes queued
events on its own thread.

```mermaid
flowchart TB
    student(["Student<br/>Accepts assignments and submits repository URLs"])
    instructor(["Instructor<br/>Creates assignments and reviews submissions"])

    subgraph system["Mini GitHub Replacement"]
        client["<b>Client</b><br/>Blazor<br/>Screens for creating, browsing, accepting,<br/>submitting and reviewing"]

        subgraph process["ASP.NET Core process"]
            api["<b>Web API</b><br/>ASP.NET Core Minimal API<br/>Endpoints, validation, authentication,<br/>use cases"]
            queue[["<b>Event queue</b><br/>In-memory channel<br/>AssignmentAccepted events"]]
            worker["<b>Background Worker</b><br/>.NET BackgroundService<br/>Creates repository records<br/>and notifications"]
        end

        db[("<b>Database</b><br/>SQLite via EF Core<br/>Users, assignments, acceptances,<br/>repositories, submissions, notifications")]
    end

    student -->|Uses| client
    instructor -->|Uses| client
    client -->|"JSON over HTTPS<br/>Bearer token"| api
    api -->|"Reads and writes<br/>EF Core"| db
    api -->|"Enqueues AssignmentAccepted"| queue
    queue -->|"Dequeues events"| worker
    worker -->|"Writes repository, notification,<br/>completes acceptance"| db
```

There are no external services. Repository records are stored in the database, not created on a real Git host.
A real Git host such as GitHub would be added as an external service called by the worker (see ADR-003).

| Container | Technology | Responsibility |
| --- | --- | --- |
| Client | Blazor | The user interface for Students and Instructors. Calls the Web API. |
| Web API | ASP.NET Core 10 Minimal API | HTTP endpoints, request validation, sign-in and role checks, and the use cases in the Application layer. |
| Event queue | `System.Threading.Channels` | Holds `AssignmentAcceptedEvent`s between the API request and the worker. |
| Background Worker | `BackgroundService` | Creates the repository record and the notification for each acceptance. Requeues pending acceptances at startup. |
| Database | SQLite with EF Core migrations | Stores all data in one file, `minigithub.db`. |

## Layers inside the Web API

Each layer is its own .NET project. Dependencies point inward toward the Domain layer, and
`LayerDependencyTests` fails if the Domain or Application project references an outer layer.

```mermaid
flowchart TB
    presentation["<b>Presentation</b> · MiniGitHub.Api<br/>Endpoints, request validation, authentication, composition root"]
    application["<b>Application</b> · MiniGitHub.Application<br/>Use-case services, business rules, workflow orchestration, ports"]
    domain["<b>Domain</b> · MiniGitHub.Domain<br/>User, Assignment, AssignmentAcceptance, Repository,<br/>Submission, Notification, AssignmentAcceptedEvent"]
    infrastructure["<b>Infrastructure</b> · MiniGitHub.Infrastructure<br/>EF Core DbContext and repositories, SQLite,<br/>in-memory queue, background worker, password hashing"]

    presentation --> application
    application --> domain
    infrastructure -->|implements ports| application
    infrastructure --> domain
    presentation -.->|wires up at startup| infrastructure
```

| Layer | What it contains | Example |
| --- | --- | --- |
| Presentation | Endpoint mapping, input checks, HTTP status codes | `AcceptanceEndpoints` returns 202, 404 or 409 |
| Application | One service per use case, and interfaces for what it needs from outside | `AcceptanceService.AcceptAsync`, `IEventQueue<T>`, `IAcceptanceRepository` |
| Domain | Entities that protect their own rules | `Submission.IsLate(dueAt)`, `AssignmentAcceptance.Complete(...)` |
| Infrastructure | Implementations of the Application interfaces | `AcceptanceRepository` (EF Core), `InMemoryEventQueue<T>`, `AssignmentAcceptedWorker` |

## Asynchronous acceptance workflow

```mermaid
sequenceDiagram
    autonumber
    actor S as Student
    participant API as Web API
    participant DB as SQLite
    participant Q as Event queue
    participant W as Background Worker

    S->>API: POST /assignments/{id}/accept
    API->>DB: Check assignment exists and not already accepted
    API->>DB: Save AssignmentAcceptance (Pending)
    API->>Q: Enqueue AssignmentAcceptedEvent
    API-->>S: 202 Accepted, Location /acceptances/{id}
    Q->>W: Dequeue event
    W->>DB: Create Repository record
    W->>DB: Create Notification, mark acceptance Completed (one transaction)
    S->>API: GET /acceptances/{id}
    API-->>S: status Completed, repositoryId
```

If the process stops between steps 4 and 6, the acceptance stays `Pending` in the database. When the worker starts
again it puts every pending acceptance back on the queue. The handler does nothing for an acceptance that is
already `Completed`, so an event that is processed twice causes no harm.

## Requirement traceability

| Requirement | Where it is met |
| --- | --- |
| USER-01, USER-02 | `UserRole`, `User` constructor, `POST /users` |
| ASG-01, ASG-02, ASG-03 | `Assignment`, `POST /assignments`, `GET /assignments` |
| ACC-01 | `POST /assignments/{id}/accept` |
| ACC-02 | `AssignmentAcceptedHandler` creates the `Repository` record |
| ACC-03 | `AcceptanceService` duplicate check plus unique index on (StudentId, AssignmentId) |
| SUB-01, SUB-02 | `POST /submissions`, server-recorded `SubmittedAt` |
| SUB-03 | `GET /assignments/{id}/submissions/mine` (history and latest timestamp) |
| SUB-04 | `Submission.IsLate`, returned as `isLate` |
| REV-01 | `GET /submissions`, `GET /assignments/{id}/submissions` |
| REV-02 | `PATCH /submissions/{id}/review` |
| REV-03 | `GET /assignments/{id}/submissions` (newest first) and `/latest` |
