using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;
using Xunit.Abstractions;
using static MiniGitHub.Tests.AssignmentAcceptanceTests;

namespace MiniGitHub.Tests;

/// <summary>
/// Performance scenario from docs/quality-attribute-scenario.md: 100 students accept the same assignment at the
/// same moment. Every request must succeed with 202, and every repository record must exist, within 5 seconds.
/// </summary>
public class QualityScenarioTests(ITestOutputHelper output)
{
    private const int Students = 100;

    [Fact]
    public async Task One_hundred_simultaneous_acceptances_complete_within_five_seconds()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            // Each simulated student signs in from their own address, as real students would,
            // so the per-address login rate limit does not block the setup.
            // Logging is reduced to warnings, as in a production configuration, so console output does not skew timing.
            // Connection pooling is on, as in the deployed API (other tests turn it off so the file can be deleted).
            using var factory = CreateFactory(dbPath).WithWebHostBuilder(builder => builder
                .UseSetting("ConnectionStrings:MiniGitHub", $"Data Source={dbPath}")
                .UseSetting("Logging:LogLevel:Default", "Warning")
                .UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore", "Warning")
                .ConfigureTestServices(services => services.AddSingleton<IStartupFilter, ClientAddressFilter>()));
            using var setup = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(setup, "Instructor");
            UseToken(setup, instructor);
            var assignmentId = await CreateAssignment(setup);

            var clients = new List<HttpClient>();
            for (var i = 0; i < Students; i++)
            {
                var client = factory.CreateClient();
                client.DefaultRequestHeaders.Add("X-Test-Client-Address", $"10.0.0.{i + 1}");
                var (_, token) = await CreateUserAndLogin(client, "Student");
                UseToken(client, token);
                clients.Add(client);
            }

            var stopwatch = Stopwatch.StartNew();
            var responses = await Task.WhenAll(clients.Select(c => c.PostAsync($"/assignments/{assignmentId}/accept", null)));
            var accepted = stopwatch.Elapsed;
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));

            // Wait for the background worker to create every repository record and notification.
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MiniGitHubDbContext>();
            while (await db.AssignmentAcceptances.CountAsync(a => a.Status == AcceptanceStatus.Completed) < Students)
            {
                Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), "Not every acceptance completed within 5 seconds.");
                await Task.Delay(20);
            }
            var completed = stopwatch.Elapsed;

            Assert.Equal(Students, await db.Repositories.CountAsync(r => r.AssignmentId == assignmentId));
            Assert.Equal(Students, await db.Notifications.CountAsync());
            output.WriteLine($"All {Students} requests answered 202 in {accepted.TotalMilliseconds:F0} ms; " +
                             $"all repository records created after {completed.TotalMilliseconds:F0} ms.");
            Assert.True(completed < TimeSpan.FromSeconds(5));
            foreach (var client in clients) client.Dispose();
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(dbPath);
        }
    }

    /// <summary>Sets the connection's remote address from a test header, before the rate limiter runs.</summary>
    private sealed class ClientAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (System.Net.IPAddress.TryParse(context.Request.Headers["X-Test-Client-Address"], out var address))
                    context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
