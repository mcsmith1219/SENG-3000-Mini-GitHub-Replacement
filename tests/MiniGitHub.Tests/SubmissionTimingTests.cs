using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

namespace MiniGitHub.Tests;

public class SubmissionTimingTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Server_time_is_compared_to_current_deadline_across_all_responses()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var instructor = await CreateAndLogin(client, "Instructor");
            var otherInstructor = await CreateAndLogin(client, "Instructor");
            var student = await CreateAndLogin(client, "Student");
            UseToken(client, instructor);

            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "No deadline" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "Ambiguous", dueAt = "2026-06-01T12:00:00" })).StatusCode);

            var before = await CreateAssignment(client, Now.AddTicks(1).ToString("O"));
            var exact = await CreateAssignment(client, "2026-06-01T08:00:00-04:00");
            var after = await CreateAssignment(client, Now.AddTicks(-1).ToString("O"));
            Assert.Equal(Now, exact.DueAt);
            UseToken(client, student);
            var early = await Submit(client, before.Id);
            var atDeadline = await Submit(client, exact.Id);
            var late = await Submit(client, after.Id);
            Assert.False(early.IsLate);
            Assert.False(atDeadline.IsLate);
            Assert.True(late.IsLate);
            Assert.Equal(Now, early.SubmittedAt);
            Assert.Equal(Now, late.SubmittedAt);
            Assert.Equal(after.DueAt, late.DueAt);

            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/assignments/{before.Id}/due-date", new { dueAt = Now.ToString("O") })).StatusCode);
            UseToken(client, otherInstructor);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/assignments/{before.Id}/due-date", new { dueAt = Now.ToString("O") })).StatusCode);
            UseToken(client, instructor);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync($"/assignments/{before.Id}/due-date", new { dueAt = "not-a-date" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync($"/assignments/{Guid.NewGuid()}/due-date", new { dueAt = Now.ToString("O") })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/assignments/{before.Id}/due-date", new { dueAt = Now.AddTicks(-1).ToString("O") })).StatusCode);

            var reviewed = await client.PatchAsync($"/submissions/{early.Id}/review", null);
            Assert.True((await reviewed.Content.ReadFromJsonAsync<SubmissionResponse>())!.IsLate);
            var list = await client.GetFromJsonAsync<SubmissionResponse[]>($"/assignments/{before.Id}/submissions");
            Assert.True(Assert.Single(list!).IsLate);
            UseToken(client, student);
            var updated = await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{early.Id}");
            Assert.True(updated!.IsLate);
            Assert.Equal(Now, updated.SubmittedAt);

            using var restartedFactory = CreateFactory(dbPath);
            using var restartedClient = restartedFactory.CreateClient();
            UseToken(restartedClient, await Login(restartedClient, early.StudentId));
            var persisted = await restartedClient.GetFromJsonAsync<SubmissionResponse>($"/submissions/{early.Id}");
            Assert.Equal(Now, persisted!.SubmittedAt);
            Assert.True(persisted.IsLate);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Old_records_remain_unknown_and_new_submissions_require_a_deadline()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        var submissionId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        try
        {
            var options = new DbContextOptionsBuilder<MiniGitHubDbContext>().UseSqlite(ConnectionString(dbPath)).Options;
            Guid instructorId;
            Guid studentId;
            await using (var db = new MiniGitHubDbContext(options))
            {
                await db.GetService<IMigrator>().MigrateAsync("20261130021900_AddAssignments");
                var instructor = CreateUser("Instructor", UserRole.Instructor);
                var student = CreateUser("Student", UserRole.Student);
                db.Users.AddRange(instructor, student);
                await db.SaveChangesAsync();
                instructorId = instructor.Id;
                studentId = student.Id;
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Assignments (Id, InstructorId, Title) VALUES ({assignmentId}, {instructorId}, {"Legacy"})");
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Submissions (Id, StudentId, AssignmentId, RepositoryUrl, IsReviewed) VALUES ({submissionId}, {studentId}, {assignmentId}, {"https://example.com/legacy"}, {false})");
            }

            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var studentToken = await Login(client, studentId);
            var instructorToken = await Login(client, instructorId);
            UseToken(client, studentToken);
            var old = await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{submissionId}");
            Assert.NotNull(old);
            Assert.Null(old.SubmittedAt);
            Assert.Null(old.DueAt);
            Assert.Null(old.IsLate);
            Assert.Equal(HttpStatusCode.Conflict,
                (await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = "https://example.com/new" })).StatusCode);

            UseToken(client, instructorToken);
            Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/assignments/{assignmentId}/due-date", new { dueAt = Now.ToString("O") })).StatusCode);
            UseToken(client, studentToken);
            var submitted = await Submit(client, assignmentId);
            Assert.False(submitted.IsLate);
            old = await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{submissionId}");
            Assert.NotNull(old);
            Assert.Equal(Now, old.DueAt);
            Assert.Null(old.SubmittedAt);
            Assert.Null(old.IsLate);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    private static User CreateUser(string name, UserRole role)
    {
        var user = new User(name, role);
        user.SetPasswordHash(new PasswordHasher<User>().HashPassword(user, "valid-password"));
        return user;
    }

    private static async Task<string> CreateAndLogin(HttpClient client, string role)
    {
        var response = await client.PostAsJsonAsync("/users", new { name = role, role, password = "valid-password" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        return await Login(client, user!.Id);
    }

    private static async Task<string> Login(HttpClient client, Guid userId)
    {
        var response = await client.PostAsJsonAsync("/login", new { userId, password = "valid-password" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    private static async Task<AssignmentResponse> CreateAssignment(HttpClient client, string dueAt)
    {
        var response = await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "Assignment", dueAt });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssignmentResponse>())!;
    }

    private static async Task<SubmissionResponse> Submit(HttpClient client, Guid assignmentId)
    {
        var response = await client.PostAsJsonAsync("/submissions", new
        {
            assignmentId,
            repositoryUrl = "https://example.com/repo",
            submittedAt = "2000-01-01T00:00:00Z"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SubmissionResponse>())!;
    }

    private static void UseToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static string ConnectionString(string path) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Pooling = false
    }.ToString();

    private static WebApplicationFactory<Program> CreateFactory(string path) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MiniGitHub", ConnectionString(path));
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider()));
        });

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record TokenResponse(string AccessToken);
}
