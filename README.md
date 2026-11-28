# SENG-3000-Mini-GitHub-Replacement

A small assignment-management system built for **SENG 3000 — Software Architecture and Design**. Instructors create assignments, students accept them and submit repository URLs, and instructors review the submissions.

> **Status:** Planning. Development has not started yet.

## Features

- Instructor and Student accounts
- Create and browse assignments
- Accept an assignment (a repository record is created in the background)
- Submit a repository URL, with on-time/late detection
- Review submissions and view submission history

Requirements and user stories are tracked on the project's issue board.

## Tech Stack

- ASP.NET Core Web API
- Entity Framework Core with SQLite
- `BackgroundService` with an in-memory queue for asynchronous processing
- Blazor client

## Architecture

The solution uses a layered architecture (Presentation, Application, Domain, Infrastructure), with all dependencies pointing toward the Domain layer.

```mermaid
flowchart LR
    client["Blazor Client"] -->|HTTPS / JSON| api["Web API"]
    api -->|reads / writes| db[("SQLite")]
    api -->|AssignmentAccepted| queue[["In-memory Queue"]]
    queue --> worker["Background Worker"]
    worker -->|repository + notification records| db
```

Accepting an assignment is handled asynchronously. The API puts an `AssignmentAccepted` event on a queue and responds right away. A background worker then creates the repository and notification records.

## Project Structure

```text
mini-github-replacement/
├── src/
│   ├── MiniGitHub.Api/              # Presentation: Web API
│   ├── MiniGitHub.Web/              # Presentation: Blazor client
│   ├── MiniGitHub.Application/      # Use cases and interfaces
│   ├── MiniGitHub.Domain/           # Entities and domain rules
│   └── MiniGitHub.Infrastructure/   # EF Core, repositories, queue, background worker
├── tests/
├── docs/
│   ├── adr/                         # Architecture Decision Records
│   ├── architecture/                # Container diagram
│   └── quality-attributes.md        # Quality attribute scenario
└── MiniGitHub.sln
```

## Getting Started

### Prerequisites

- [.NET SDK](https://dotnet.microsoft.com/download) 8.0 or later
- EF Core CLI: `dotnet tool install --global dotnet-ef`

### Setup

```bash
git clone <repository-url>
cd mini-github-replacement
dotnet restore

# Create the SQLite database
dotnet ef database update --project src/MiniGitHub.Infrastructure --startup-project src/MiniGitHub.Api

# Run the API (also hosts the background worker)
dotnet run --project src/MiniGitHub.Api

# Run the Blazor client in a second terminal
dotnet run --project src/MiniGitHub.Web
```

### Tests

```bash
dotnet test
```

## Documentation

- [Architecture diagram](docs/architecture/)
- [Architecture Decision Records](docs/adr/)
- [Quality attribute analysis](docs/quality-attributes.md)

## Team

Group 5, which includes the following members:
- Matthew Smith
- Chris Truong 
- Cameron Suslik
