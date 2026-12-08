using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace MiniGitHub.Tests;

public class AssignmentAcceptanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Accepting_an_assignment_creates_a_repository_record_for_the_student()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            Guid studentId;
            RepositoryResponse repository;
            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
                (studentId, var student) = await CreateUserAndLogin(client, "Student");
                var (_, otherStudent) = await CreateUserAndLogin(client, "Student");

                UseToken(client, instructor);
                var assignmentId = await CreateAssignment(client);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/assignments/{assignmentId}/accept", null)).StatusCode);

                UseToken(client, student);
                var response = await client.PostAsync($"/assignments/{assignmentId}/accept", null);
                Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                var acceptance = (await response.Content.ReadFromJsonAsync<AcceptanceResponse>())!;
                Assert.Equal($"/acceptances/{acceptance.Id}", response.Headers.Location?.OriginalString);
                Assert.Equal(studentId, acceptance.StudentId);
                Assert.Equal(assignmentId, acceptance.AssignmentId);
                Assert.Equal(Now, acceptance.AcceptedAt);

                // The background worker completes the acceptance by creating the repository record.
                var completed = await WaitForCompletion(client, acceptance.Id);
                Assert.Equal("Completed", completed.Status);
                repository = (await client.GetFromJsonAsync<RepositoryResponse>($"/repositories/{completed.RepositoryId}"))!;
                Assert.Equal(studentId, repository.StudentId);
                Assert.Equal(assignmentId, repository.AssignmentId);
                Assert.Equal(Now, repository.CreatedAt);

                // ...and a notification for the student.
                var notification = Assert.Single((await client.GetFromJsonAsync<NotificationResponse[]>("/notifications"))!);
                Assert.Equal(repository.Id, notification.RepositoryId);
                Assert.Contains("Assignment", notification.Message);

                Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/assignments/{Guid.NewGuid()}/accept", null)).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/repositories/{Guid.NewGuid()}")).StatusCode);

                UseToken(client, otherStudent);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/repositories/{repository.Id}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/acceptances/{acceptance.Id}")).StatusCode);
                Assert.Empty((await client.GetFromJsonAsync<NotificationResponse[]>("/notifications"))!);

                UseToken(client, instructor);
                var viewed = await client.GetFromJsonAsync<RepositoryResponse>($"/repositories/{repository.Id}");
                Assert.Equal(repository, viewed);

                client.DefaultRequestHeaders.Authorization = null;
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/assignments/{assignmentId}/accept", null)).StatusCode);
            }

            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                UseToken(client, await Login(client, studentId));
                var persisted = await client.GetFromJsonAsync<RepositoryResponse>($"/repositories/{repository.Id}");
                Assert.Equal(repository, persisted);
            }
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    /// <summary>Polls the acceptance until the background worker has completed it.</summary>
    internal static async Task<AcceptanceResponse> WaitForCompletion(HttpClient client, Guid acceptanceId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var acceptance = (await client.GetFromJsonAsync<AcceptanceResponse>($"/acceptances/{acceptanceId}"))!;
            if (acceptance.Status == "Completed")
            {
                Assert.NotNull(acceptance.RepositoryId);
                return acceptance;
            }
            Assert.True(DateTime.UtcNow < deadline, "The background worker did not complete the acceptance in time.");
            await Task.Delay(25);
        }
    }

    /// <summary>Accepts the assignment as the signed-in student and waits for its repository record.</summary>
    internal static async Task<RepositoryResponse> AcceptAndWait(HttpClient client, Guid assignmentId)
    {
        var response = await client.PostAsync($"/assignments/{assignmentId}/accept", null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var acceptance = (await response.Content.ReadFromJsonAsync<AcceptanceResponse>())!;
        var completed = await WaitForCompletion(client, acceptance.Id);
        return (await client.GetFromJsonAsync<RepositoryResponse>($"/repositories/{completed.RepositoryId}"))!;
    }

    internal static async Task<Guid> CreateAssignment(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "Assignment", dueAt = Now.AddDays(7).ToString("O") });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssignmentResponse>())!.Id;
    }

    internal static async Task<(Guid Id, string Token)> CreateUserAndLogin(HttpClient client, string role)
    {
        var response = await client.PostAsJsonAsync("/users", new { name = role, role, password = "valid-password" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        return (user!.Id, await Login(client, user.Id));
    }

    internal static async Task<string> Login(HttpClient client, Guid userId)
    {
        var response = await client.PostAsJsonAsync("/login", new { userId, password = "valid-password" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    internal static void UseToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    internal static WebApplicationFactory<Program> CreateFactory(string path) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MiniGitHub", new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Pooling = false
            }.ToString());
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider()));
        });

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record TokenResponse(string AccessToken);
}
