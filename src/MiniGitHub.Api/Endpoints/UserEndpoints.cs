using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.BearerToken;
using MiniGitHub.Application;
using MiniGitHub.Domain;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this WebApplication app)
    {
        app.MapPost("/users", async (CreateUserRequest request, IUserService users, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["Name is required."]
                });

            UserRole? role = request.Role switch
            {
                "Instructor" => UserRole.Instructor,
                "Student" => UserRole.Student,
                _ => null
            };
            if (role is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["role"] = ["Role must be Instructor or Student."]
                });

            if (request.Password is not null &&
                (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8 || request.Password.Length > 128))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["password"] = ["Password must be between 8 and 128 characters and not blank."]
                });

            var user = await users.CreateAsync(request.Name, role.Value, request.Password, ct);
            return Results.Created($"/users/{user.Id}", user);
        }).WithSummary("Create an account with a role");

        app.MapGet("/users/{id:guid}", async (Guid id, IUserService users, CancellationToken ct) =>
        {
            var user = await users.GetAsync(id, ct);
            return user is null ? Results.NotFound() : Results.Ok(user);
        }).WithSummary("Get an account");

        app.MapPost("/login", async (LoginRequest request, IUserService users, CancellationToken ct) =>
        {
            if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
                return Results.Unauthorized();
            var user = await users.AuthenticateAsync(request.UserId, request.Password, ct);
            if (user is null)
                return Results.Unauthorized();

            var identity = new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Role, user.Role)
            ], BearerTokenDefaults.AuthenticationScheme);
            return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
        }).RequireRateLimiting("login")
          .WithSummary("Sign in and obtain a bearer token");
    }
}

public sealed record CreateUserRequest(string? Name, string? Role, string? Password = null);

/// <summary>Account credentials used to obtain an access token.</summary>
public sealed record LoginRequest(Guid UserId, string? Password);
