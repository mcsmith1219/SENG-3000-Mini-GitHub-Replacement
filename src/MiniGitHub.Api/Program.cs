using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.BearerToken;
using MiniGitHub.Application;
using MiniGitHub.Infrastructure;

// Presentation layer and composition root: HTTP endpoints, request validation, authentication,
// and wiring the Application and Infrastructure layers together.
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("MiniGitHub"));
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddAuthorization();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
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
app.Services.MigrateDatabase();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapUserEndpoints();
app.MapSubmissionEndpoints();
app.MapAssignmentEndpoints();
app.MapAcceptanceEndpoints();
app.MapNotificationEndpoints();

app.Run();

public partial class Program { }
