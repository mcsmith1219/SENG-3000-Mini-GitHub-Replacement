# ADR-002: Use SQLite through Entity Framework Core

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Group 5

## Context

The system must store users, assignments, acceptances, repository records, submissions and notifications.
The course allows SQLite, SQL Server or PostgreSQL. The application runs on each team member's laptop and in a
classroom demonstration. The data volume is small: one course, tens to hundreds of students.
Team members use Windows and do not all have a database server installed.

## Decision

We use **SQLite** as the database, accessed through **Entity Framework Core 10**. The schema is managed with
EF Core migrations, which the API applies automatically on startup. The connection string is the setting
`ConnectionStrings:MiniGitHub` (default `Data Source=minigithub.db`).

## Alternatives considered

- **SQL Server.** Strong tooling and concurrency, but it needs a server (or LocalDB, which is Windows-only)
  on every machine, which makes setup harder for a three-person student team.
- **PostgreSQL.** A good production choice with strong concurrency, but it needs a running server or Docker,
  which is more setup than the project needs.

## Consequences

- Setup is just `dotnet run`. The database is one file that is created on first start, which makes the
  demonstration and the tests simple. Each test uses its own temporary database file.
- SQLite enforces our rules in the database: a unique index on (StudentId, AssignmentId) stops duplicate
  acceptances even when two requests arrive at once, and foreign keys stop orphaned records.
- SQLite allows only one writer at a time. This is fine at our scale (see the quality attribute scenario, where
  100 simultaneous acceptances complete in about 2 seconds) but would limit a system with many concurrent writers.
- SQLite cannot sort by `DateTimeOffset` in SQL, so some lists (submission history, notifications) are sorted in
  memory after loading. This is acceptable for small lists.
- Because only the Infrastructure layer knows about SQLite (ADR-001), moving to SQL Server or PostgreSQL means
  changing the EF Core provider and creating new migrations, without changing the Application or Domain code.
