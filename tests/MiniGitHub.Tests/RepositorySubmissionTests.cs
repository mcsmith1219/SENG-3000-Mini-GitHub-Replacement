using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MiniGitHub.Domain;

namespace MiniGitHub.Tests;

public class RepositorySubmissionTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 15, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Student_submits_repository_url_and_timestamp_is_recorded()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            Guid studentId;
            Guid submissionId;
            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                var instructor = await CreateAndLogin(client, "Instructor");
                (studentId, var student) = await CreateUserAndLogin(client, "Student");

                UseToken(client, instructor);
                var assignment = await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "Repo", dueAt = Now.AddDays(1).ToString("O") });
                var assignmentId = (await assignment.Content.ReadFromJsonAsync<AssignmentResponse>())!.Id;

                UseToken(client, student);
                var response = await client.PostAsJsonAsync("/submissions", new
                {
                    assignmentId,
                    repositoryUrl = "  https://example.com/student/repo  "
                });
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                var submission = await response.Content.ReadFromJsonAsync<SubmissionResponse>();
                Assert.NotNull(submission);
                Assert.Equal($"/submissions/{submission.Id}", response.Headers.Location?.OriginalString);
                Assert.Equal("https://example.com/student/repo", submission.RepositoryUrl);
                Assert.Equal(studentId, submission.StudentId);
                Assert.Equal(assignmentId, submission.AssignmentId);
                Assert.Equal(Now, submission.SubmittedAt);
                Assert.False(submission.IsReviewed);
                submissionId = submission.Id;

                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = "   " })).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = "not a url" })).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = "ftp://example.com/repo" })).StatusCode);
                var tooLong = "https://example.com/" + new string('a', Submission.MaxRepositoryUrlLength);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = tooLong })).StatusCode);

                client.DefaultRequestHeaders.Authorization = null;
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = "https://example.com/repo" })).StatusCode);
            }

            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                UseToken(client, await Login(client, studentId));
                var persisted = await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{submissionId}");
                Assert.Equal("https://example.com/student/repo", persisted!.RepositoryUrl);
                Assert.Equal(Now, persisted.SubmittedAt);
            }
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public void Domain_rejects_invalid_repository_urls()
    {
        var studentId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new Submission(studentId, assignmentId, "javascript:alert(1)", Now));
        Assert.Throws<ArgumentException>(() => new Submission(studentId, assignmentId, "", Now));
        Assert.Throws<ArgumentException>(() => new Submission(studentId, assignmentId,
            "https://example.com/" + new string('a', Submission.MaxRepositoryUrlLength), Now));
        var submission = new Submission(studentId, assignmentId, " https://example.com/repo ", Now);
        Assert.Equal("https://example.com/repo", submission.RepositoryUrl);
        Assert.Equal(Now, submission.SubmittedAt);
    }

    private static async Task<string> CreateAndLogin(HttpClient client, string role) =>
        (await CreateUserAndLogin(client, role)).Token;

    private static async Task<(Guid Id, string Token)> CreateUserAndLogin(HttpClient client, string role)
    {
        var response = await client.PostAsJsonAsync("/users", new { name = role, role, password = "valid-password" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        return (user!.Id, await Login(client, user.Id));
    }

    private static async Task<string> Login(HttpClient client, Guid userId)
    {
        var response = await client.PostAsJsonAsync("/login", new { userId, password = "valid-password" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    private static void UseToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static WebApplicationFactory<Program> CreateFactory(string path) =>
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
