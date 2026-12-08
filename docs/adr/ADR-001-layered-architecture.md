# ADR-001: Use a four-layer architecture

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Group 5

## Context

The course asks us to show separation of concerns and to justify the architecture, more than to ship many features.
The system has a small set of use cases: create and view assignments, accept them, submit work, and review it.
Three people work on it at the same time, each on different features, so we need clear places for code to go.
We also want to be able to test business rules without a web server or a real database.

The first version kept services inside the API project and called EF Core directly from them. That mixed HTTP,
business rules and database code in one place.

## Decision

We split the solution into four projects, one per layer, and allow dependencies to point only inward:

| Layer | Project | May reference |
| --- | --- | --- |
| Presentation | `MiniGitHub.Api` | Application (and Infrastructure only to register it at startup) |
| Application | `MiniGitHub.Application` | Domain |
| Domain | `MiniGitHub.Domain` | Nothing |
| Infrastructure | `MiniGitHub.Infrastructure` | Application, Domain |

The Application layer defines interfaces (ports) for what it needs, such as `IAssignmentRepository`,
`IUnitOfWork` and `IEventQueue<T>`. The Infrastructure layer implements them with EF Core, SQLite and
`System.Threading.Channels`. `LayerDependencyTests` checks the references so the rule cannot be broken by accident.

## Alternatives considered

- **One project with folders.** Fastest to start, but nothing stops a controller from querying the database or
  an entity from depending on ASP.NET Core. The layers would exist only by convention.
- **Vertical slices (one folder per feature).** Good for larger teams adding many features, but it hides the
  layering the assignment asks us to demonstrate.
- **Microservices.** Separate services for assignments, submissions and notifications would add network calls,
  deployment work and data consistency problems that a system this size does not need.

## Consequences

- Business rules, such as "a student can accept an assignment only once" and "a submission after the due date is
  late", live in the Application and Domain layers and do not change if the API or database changes.
- Switching databases (ADR-002) or queues (ADR-003) means writing new Infrastructure classes, not changing use cases.
- Team members can work in different layers with fewer merge conflicts.
- There is more code: interfaces, repository classes and mapping to response records. For a small project this is
  extra work we accept in exchange for clear boundaries.
- Some authorization checks (for example, "only the instructor who created an assignment can list its submissions")
  are still in the endpoints. They could move into the Application layer later.
