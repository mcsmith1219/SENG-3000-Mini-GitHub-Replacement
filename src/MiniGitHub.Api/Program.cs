using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<MiniGitHubDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("MiniGitHub")));
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddAuthorization();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<ISubmissionService, SubmissionService>();
builder.Services.AddScoped<IAssignmentService, AssignmentService>();
builder.Services.AddScoped<IRepositoryService, RepositoryService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MiniGitHubDbContext>();
    db.Database.Migrate();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapPost("/users", async (CreateUserRequest request, MiniGitHubDbContext db, IPasswordHasher<User> hasher) =>
{
    if (string.IsNullOrWhiteSpace(request.Name))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = ["Name is required."]
        });
    }

    UserRole? role = request.Role switch
    {
        "Instructor" => UserRole.Instructor,
        "Student" => UserRole.Student,
        _ => null
    };
    if (role is null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["role"] = ["Role must be Instructor or Student."]
        });
    }

    if (request.Password is not null &&
        (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8 || request.Password.Length > 128))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["password"] = ["Password must be between 8 and 128 characters and not blank."]
        });
    }

    var user = new User(request.Name, role.Value);
    if (request.Password is not null)
        user.SetPasswordHash(hasher.HashPassword(user, request.Password));
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Created($"/users/{user.Id}", UserResponse.FromUser(user));
});

app.MapGet("/users/{id:guid}", async (Guid id, MiniGitHubDbContext db) =>
{
    var user = await db.Users.FindAsync(id);
    return user is null ? Results.NotFound() : Results.Ok(UserResponse.FromUser(user));
});

app.MapPost("/login", async (LoginRequest request, MiniGitHubDbContext db, IPasswordHasher<User> hasher, CancellationToken ct) =>
{
    var user = await db.Users.FindAsync([request.UserId], ct);
    if (user?.PasswordHash is null || string.IsNullOrEmpty(request.Password) || request.Password.Length > 128 ||
        hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    var identity = new ClaimsIdentity([
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Role, user.Role.ToString())
    ], BearerTokenDefaults.AuthenticationScheme);
    return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
}).RequireRateLimiting("login")
  .WithSummary("Sign in and obtain a bearer token");

app.MapSubmissionEndpoints();
app.MapAssignmentEndpoints();
app.MapRepositoryEndpoints();

app.Run();

public sealed record CreateUserRequest(string? Name, string? Role, string? Password = null);

/// <summary>Account credentials used to obtain an access token.</summary>
public sealed record LoginRequest(Guid UserId, string? Password);

public sealed record UserResponse(Guid Id, string Name, string Role)
{
    public static UserResponse FromUser(User user) => new(user.Id, user.Name, user.Role.ToString());
}

public partial class Program { }
