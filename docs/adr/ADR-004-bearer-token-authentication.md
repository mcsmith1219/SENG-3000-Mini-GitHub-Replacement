# ADR-004: Use bearer tokens and role-based authorization

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Group 5

## Context

Instructors and Students may do different things (USER-01): only Instructors create assignments and review
submissions, and only Students accept assignments and submit work. The API must know who is calling and which role
they have. The client is a separate application that calls the API over HTTP.

## Decision

Users sign in with `POST /login` using their account ID and password. Passwords are hashed with ASP.NET Core
Identity's `PasswordHasher` (PBKDF2), wrapped behind the `IPasswordHashService` interface. The API returns an
ASP.NET Core bearer token containing the user's ID and role. Endpoints declare the role they need with
`RequireAuthorization(policy => policy.RequireRole(...))`. Sign-in is rate limited to five attempts per minute
per address.

## Alternatives considered

- **No authentication, passing the user ID in each request.** Easy to demo, but anyone could act as any user,
  so the role rules would mean nothing.
- **JSON Web Tokens (JWT).** Widely used and readable by other services, but needs key management. We have one
  API, so ASP.NET Core's built-in bearer tokens are enough.
- **Full ASP.NET Core Identity with cookies.** Adds user management features we do not need and fits a
  separate client less well than tokens.

## Consequences

- Role rules are enforced by the API, not only hidden in the client.
- The client must store the token and send it as `Authorization: Bearer <token>`.
- Anyone can create an Instructor account. This is acceptable for a course demo but would need an invitation or
  admin approval step in real use.
- Tokens are protected with ASP.NET Core data protection keys, which must be persisted if the API runs on more
  than one machine.
