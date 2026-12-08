# Architecture documentation

Group 5's architecture deliverables for SENG 3000.

| Deliverable | Document |
| --- | --- |
| Container-level architecture diagram | [architecture.md](architecture.md) |
| Architecture Decision Records | [adr/](adr/) |
| Quality attribute scenario | [quality-attribute-scenario.md](quality-attribute-scenario.md) |

## Architecture Decision Records

| ADR | Decision | Status |
| --- | --- | --- |
| [ADR-001](adr/ADR-001-layered-architecture.md) | Use a four-layer architecture | Accepted |
| [ADR-002](adr/ADR-002-sqlite-database.md) | Use SQLite through Entity Framework Core | Accepted |
| [ADR-003](adr/ADR-003-asynchronous-acceptance.md) | Process assignment acceptance asynchronously with an in-memory queue and a BackgroundService | Accepted |
| [ADR-004](adr/ADR-004-bearer-token-authentication.md) | Use bearer tokens and role-based authorization | Accepted |
