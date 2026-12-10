# SENG-3000-Mini-GitHub-Replacement

A small assignment-management system built for **SENG 3000 — Software Architecture and Design**. Instructors create assignments, students accept them and submit repository URLs, and instructors review the submissions.

> **Status:** The API implements every functional requirement (USER, ASG, ACC, SUB, REV), the four-layer architecture, and the asynchronous acceptance workflow. A Blazor web client covers the student and instructor flows.

## Features

- Create account records with an Instructor or Student role
- Instructors can create assignments with a title, description, and due date and list their submissions
- Signed-in students can browse available assignments without knowing their IDs
- Students can submit repository URLs; Instructors can mark submissions as reviewed
- Submission responses indicate whether they were submitted late
- Students can resubmit; their history and latest submission timestamp are retained
- Students can accept assignments; a background worker then creates their repository record and a notification
- Instructors can list every submission to their assignments in one request
- Blazor web client for both roles, styled in ECU purple and gold

The API uses password-based sign-in and role-based authorization for submissions.
However, anyone can create an Instructor account, so this is not secure Instructor
provisioning. Do not expose it to untrusted users. Use HTTPS when sending passwords
or bearer tokens, and configure persistent, protected ASP.NET Core data-protection
keys for the deployment.

Requirements and user stories are tracked on the project's issue board.

## Screenshots

Screens from the Blazor web client, captured with sample data (one instructor, three students).

### Sign in

![Sign-in page](screenshots/login.png)

### Student

| Dashboard | Assignments |
| --- | --- |
| ![Student dashboard](screenshots/student-dashboard.png) | ![Assignment list](screenshots/assignments.png) |

| Assignment detail and submission | Submission history |
| --- | --- |
| ![Assignment detail with the submit form](screenshots/assignment-detail.png) | ![Student submissions](screenshots/submissions.png) |

![Repository created after accepting an assignment](screenshots/repository.png)

### Instructor

| Dashboard | Create an assignment |
| --- | --- |
| ![Instructor dashboard](screenshots/instructor-dashboard.png) | ![Create assignment form](screenshots/create-assignment.png) |

![Reviewing submissions with on-time and late indicators](screenshots/review-submissions.png)

## Tech Stack

- ASP.NET Core Web API
- Entity Framework Core with SQLite
- `BackgroundService` with an in-memory queue for asynchronous processing
- Blazor client

## Architecture

See [docs/architecture.md](docs/architecture.md) for the container diagram, layer diagram, and acceptance sequence.

The solution uses a layered architecture (Presentation, Application, Domain, Infrastructure), with all dependencies pointing toward the Domain layer.

```mermaid
flowchart LR
    client["Blazor Client"] -->|HTTPS / JSON| api["Web API"]
    api -->|reads / writes| db[("SQLite")]
    api -->|AssignmentAccepted| queue[["In-memory Queue"]]
    queue --> worker["Background Worker"]
    worker -->|repository + notification records| db
```

| Layer | Project | Responsibility |
| --- | --- | --- |
| Presentation | `MiniGitHub.Api` | Minimal API endpoints, request validation, authentication, and composition root (`Program.cs`) |
| Application | `MiniGitHub.Application` | Use-case services, business rules, workflow orchestration, and the ports (interfaces) it needs |
| Domain | `MiniGitHub.Domain` | Entities (`User`, `Assignment`, `AssignmentAcceptance`, `Repository`, `Submission`, `Notification`), domain rules, and the `AssignmentAcceptedEvent` |
| Infrastructure | `MiniGitHub.Infrastructure` | EF Core + SQLite persistence, repository implementations, the in-memory queue, the background worker, and password hashing |

The Domain project references nothing; Application references only Domain; Infrastructure implements Application's
interfaces. `LayerDependencyTests` fails the build's tests if these rules are broken.

### Asynchronous acceptance workflow

1. A student calls `POST /assignments/{id}/accept`. The Application layer checks for a duplicate, saves an
   `AssignmentAcceptance` with status `Pending`, and the API returns `202 Accepted`.
2. An `AssignmentAcceptedEvent` is placed on an in-memory queue (`System.Threading.Channels`).
3. `AssignmentAcceptedWorker`, a `BackgroundService`, takes the event off the queue.
4. It creates the `Repository` record for the student and assignment.
5. It creates a `Notification` for the student and marks the acceptance `Completed`, all in one transaction.

The acceptance is saved before the event is queued, so if the process stops, the worker queues any `Pending`
acceptances again when it starts. Handling is idempotent, so an event processed twice does no harm.
The Blazor client shows this as it happens: after **Accept** it shows `202 Accepted`, polls
`GET /acceptances/{id}` until the status is `Completed`, and then links the new repository.
`GET /acceptances` lists the signed-in student's acceptances so the client knows which assignments they accepted.

## Project Structure

```text
mini-github-replacement/
├── src/
│   ├── MiniGitHub.Client/           # Blazor web client (calls the API from the server)
│   ├── MiniGitHub.Api/              # Presentation: endpoints, validation, auth
│   ├── MiniGitHub.Application/      # Application: use cases and ports
│   ├── MiniGitHub.Domain/           # Domain: entities, rules, events
│   └── MiniGitHub.Infrastructure/   # Infrastructure: EF Core, SQLite, queue, worker
├── tests/                           # API integration tests
└── MiniGitHub.sln
```

## Getting Started

### Prerequisites

- [.NET SDK](https://dotnet.microsoft.com/download) 10.0 or later

### Setup

```bash
git clone <repository-url>
cd mini-github-replacement
dotnet restore

# Run the API (http://localhost:5035)
dotnet run --project src/MiniGitHub.Api --launch-profile http

# In a second terminal, run the web client (http://localhost:5272)
dotnet run --project src/MiniGitHub.Client --launch-profile http
```

Open http://localhost:5272, create an account on the **Create account** tab, and save the
account ID it shows; you sign in with that ID and your password. The client calls the API
from its own server process, so the API needs no CORS policy. Set `Api:BaseUrl` in
`src/MiniGitHub.Client/appsettings.json` if the API runs at another address. Due dates are
shown in Eastern time.

The API creates `minigithub.db` automatically in its working directory. Override the
`ConnectionStrings:MiniGitHub` configuration setting to use another SQLite database.
EF Core migrations are applied on startup, including an upgrade from the original
`EnsureCreated` user schema. Back up existing databases before upgrading.

### Create an account

Send `POST /users` with JSON such as:

```json
{"name":"Alex","role":"Student","password":"example-password"}
```

`name` must not be blank, and `role` must be exactly `Instructor` or `Student`.
The response is `201 Created` with an `id`, `name`, and `role`. Retrieve the
record using `GET /users/{id}`. Invalid input returns `400 Bad Request`.
Passwords are optional for backward compatibility. If supplied, they must be
8–128 characters and not blank. Accounts created without one cannot sign in;
there is currently no password recovery or password-setting flow.

### Submit and review

Sign in using `POST /login` with `{"userId":"<account-id>","password":"<password>"}`.
Use the returned `accessToken` as `Authorization: Bearer <accessToken>`.
Login is limited to five attempts per IP per minute per API instance.

An authenticated Instructor creates an assignment using `POST /assignments` with
`{"title":"Assignment 1","description":"Build and test the assignment API.","dueAt":"2027-01-30T23:59:00Z"}`.
`title` (the assignment name) and `description` are required and cannot be blank;
surrounding whitespace is trimmed. Missing or invalid required fields return 400.
A due date is required;
it must be an ISO 8601 date and time with seconds and an explicit offset, such as
`Z` or `-05:00`. The response includes `id`, `instructorId`, `title`, `description`, and `dueAt`.
Authenticated users, including Students, can browse with `GET /assignments` (200 with
an array ordered by title then ID, or `[]` when empty), and retrieve an individual
assignment with `GET /assignments/{id}`. Both reads include the saved description.
Anonymous requests receive 401; Students cannot create assignments (403).
The description migration preserves existing assignments and their relationships,
using an empty description for legacy rows because no description was previously recorded.
The creating Instructor can set or change it with `PATCH /assignments/{id}/due-date`
and `{"dueAt":"2027-02-01T23:59:00Z"}`.

An authenticated Student accepts an assignment with `POST /assignments/{id}/accept`
(no body). This returns `202 Accepted` with the acceptance (`id`, `studentId`, `assignmentId`,
`acceptedAt`, `status: "Pending"`) and a `Location` of `/acceptances/{id}`. The background worker
then creates the repository record and a notification; `GET /acceptances/{id}` shows
`status: "Completed"` and the `repositoryId` once it has. Unknown assignments return 404 and
Instructors receive 403. The student who owns it, or any Instructor, can read the repository with
`GET /repositories/{id}`; other students receive 403. `GET /notifications` lists the signed-in
user's notifications, newest first.
Each student can accept an assignment only once: accepting it again returns `409 Conflict`
with the `acceptanceId` (and the `repositoryId` once created), and no duplicate record is created.
Unique database indexes on student and assignment also block duplicates from simultaneous requests.

An authenticated Student can `POST /submissions` with
`{"assignmentId":"<assignment-id>","repositoryUrl":"https://example.com/repository"}`.
The repository URL must be an absolute `http` or `https` URL of at most 2048 characters;
surrounding whitespace is trimmed. An assignment ID is required and must identify an existing assignment. The response includes an
ID and `isReviewed: false`. The student or an Instructor can read the record at
`GET /submissions/{id}`. An authenticated Instructor marks it reviewed with
`PATCH /submissions/{id}/review`; the response and subsequent reads show
`isReviewed: true`. Reviewing again is safe. Unknown submission IDs return 404;
unauthenticated requests return 401 and the wrong role returns 403.

The creating Instructor can list all submissions for an assignment with
`GET /assignments/{id}/submissions`. This returns an array containing student IDs,
repository URLs, and review statuses, or an empty array if there are no submissions.
The list is the assignment's full submission history, newest first.
Unknown assignments return 404; another Instructor receives 403. The existing
individual submission read and review endpoints still permit any Instructor.
`GET /submissions` lists every submission to the signed-in Instructor's assignments, newest first.

Students may submit more than once for the same assignment; every submission is kept
with its own `submittedAt`. A Student reads their own history with
`GET /assignments/{id}/submissions/mine`, which returns `submissionCount`, the `latest`
submission, its `latestSubmittedAt`, and all of their `submissions` newest first.
The creating Instructor can list only each student's most recent submission with
`GET /assignments/{id}/submissions/latest`, so the latest version is the one considered.
Submissions without a recorded timestamp sort after timestamped ones.

The server records `submittedAt` in UTC; clients cannot choose the submission time.
Submission responses include `submittedAt`, the current assignment `dueAt`, and
`isLate`: `false` means submitted on or before the deadline, and `true` means after.
Changing an assignment's due date changes the reported timing for its submissions.
Assignments created before due dates were introduced have no due date; their owner
must set one before new submissions can be accepted (otherwise the API returns 409).
Existing submissions have no recorded timestamp, so their `submittedAt` and
`isLate` remain `null` rather than an invented status.

Submissions created before assignments were introduced remain unlinked and do not
appear in assignment lists. They remain accessible through their individual IDs.
There is currently no flow to link them to an assignment. See
[Submissions.http](src/MiniGitHub.Api/Submissions.http) for example requests.
In development, the OpenAPI document is available at `/openapi/v1.json`.

### Tests

```bash
dotnet test
```

### VS Code demo for issues #9–12

1. Run `dotnet test`, then `dotnet run --project src/MiniGitHub.Api` in the terminal.
2. Open `src/MiniGitHub.Api/Submissions.http` with the REST Client extension. Confirm
   `baseUrl` matches the API's listening URL. Run the two account creation requests.
3. Sign in with each returned account ID and its example password. Copy each
   `accessToken` into `instructorToken` or `studentToken` at the top of the file.
4. Run both assignment creation requests, then browse as the Student. The list
   includes both IDs, titles, descriptions, and due dates. Copy an ID into `assignmentId`.
5. Retrieve that assignment, accept it (202), and repeat acceptance (409).
   Copy the acceptance ID into `acceptanceId` and check its status (Completed, with a `repositoryId`).
   Copy that into `repositoryId` to inspect the student/assignment link, then view the student's notifications.
6. Try creating an assignment with the student token (403), or with a blank
   description and the instructor token (400). An invalid or omitted account role returns 400.

### Remaining group deliverables

The container-level architecture diagram, ADRs, and quality attribute scenario are in [docs/](docs/README.md).
The Blazor client is in `src/MiniGitHub.Client` (see Setup above).

## Team

Group 5, which includes the following members:
- Matthew Smith
- Chris Truong 
- Cameron Suslik
