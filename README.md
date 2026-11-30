# SENG-3000-Mini-GitHub-Replacement

A small assignment-management system built for **SENG 3000 — Software Architecture and Design**. Instructors create assignments, students accept them and submit repository URLs, and instructors review the submissions.

> **Status:** Early development. Accounts, basic assignments, assignment acceptance, submissions, and review status are implemented; the client is planned.

## Features

- Create account records with an Instructor or Student role
- Instructors can create assignments and list their submissions
- Students can submit repository URLs; Instructors can mark submissions as reviewed
- Submission responses indicate whether they were submitted late
- Students can resubmit; their history and latest submission timestamp are retained
- Students can accept assignments, which creates a repository record for them
- Planned: the client

The API uses password-based sign-in and role-based authorization for submissions.
However, anyone can create an Instructor account, so this is not secure Instructor
provisioning. Do not expose it to untrusted users. Use HTTPS when sending passwords
or bearer tokens, and configure persistent, protected ASP.NET Core data-protection
keys for the deployment.

Requirements and user stories are tracked on the project's issue board.

## Tech Stack

- ASP.NET Core Web API
- Entity Framework Core with SQLite
- `BackgroundService` with an in-memory queue for asynchronous processing
- Blazor client

## Planned Architecture

The solution uses a layered architecture (Presentation, Application, Domain, Infrastructure), with all dependencies pointing toward the Domain layer.

```mermaid
flowchart LR
    client["Blazor Client"] -->|HTTPS / JSON| api["Web API"]
    api -->|reads / writes| db[("SQLite")]
    api -->|AssignmentAccepted| queue[["In-memory Queue"]]
    queue --> worker["Background Worker"]
    worker -->|repository + notification records| db
```

Assignment acceptance creates the repository record directly in the API request. The queue, background worker,
notification records, and Blazor client are not implemented yet.

## Project Structure

```text
mini-github-replacement/
├── src/
│   ├── MiniGitHub.Api/              # Web API
│   ├── MiniGitHub.Domain/           # Entities and domain rules
│   └── MiniGitHub.Infrastructure/   # EF Core and SQLite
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

# Run the API
dotnet run --project src/MiniGitHub.Api
```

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
`{"title":"Assignment 1","dueAt":"2027-01-30T23:59:00Z"}`. A due date is required;
it must be an ISO 8601 date and time with seconds and an explicit offset, such as
`Z` or `-05:00`. The response includes the due date, ID, and creator's ID.
Authenticated users can retrieve it with `GET /assignments/{id}`.
The creating Instructor can set or change it with `PATCH /assignments/{id}/due-date`
and `{"dueAt":"2027-02-01T23:59:00Z"}`.

An authenticated Student accepts an assignment with `POST /assignments/{id}/accept`
(no body). This creates a repository record linking the student to the assignment and
returns `201 Created` with its `id`, `studentId`, `assignmentId`, and server-recorded
`createdAt`. Unknown assignments return 404 and Instructors receive 403. The student who
owns it, or any Instructor, can read it with `GET /repositories/{id}`; other students receive 403.
Each student can accept an assignment only once: accepting it again returns `409 Conflict`
with the existing `repositoryId`, and no duplicate record is created. A unique database index
on student and assignment also blocks duplicates from simultaneous requests.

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
Unknown assignments return 404; another Instructor receives 403. The existing
individual submission read and review endpoints still permit any Instructor.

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

## Team

Group 5, which includes the following members:
- Matthew Smith
- Chris Truong 
- Cameron Suslik
