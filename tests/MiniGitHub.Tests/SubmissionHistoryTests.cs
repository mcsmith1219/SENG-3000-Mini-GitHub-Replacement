using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace MiniGitHub.Tests;

public class SubmissionHistoryTests
{
    private static readonly DateTimeOffset Start = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Student_can_resubmit_and_the_latest_timestamp_is_retained()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        var clock = new SteppingTimeProvider(Start);
        try
        {
            using var factory = CreateFactory(dbPath, clock);
            using var client = factory.CreateClient();
            var instructor = await CreateAndLogin(client, "Instructor");
            var otherInstructor = await CreateAndLogin(client, "Instructor");
            var student = await CreateAndLogin(client, "Student");
            var otherStudent = await CreateAndLogin(client, "Student");

            UseToken(client, instructor);
            var assignment = await CreateAssignment(client, Start.AddMinutes(30).ToString("O"));

            UseToken(client, student);
            var empty = await client.GetFromJsonAsync<SubmissionHistoryResponse>($"/assignments/{assignment.Id}/submissions/mine");
            Assert.Equal(0, empty!.SubmissionCount);
            Assert.Null(empty.Latest);
            Assert.Null(empty.LatestSubmittedAt);
            Assert.Empty(empty.Submissions);

            var first = await Submit(client, assignment.Id, "https://example.com/student/v1");
            clock.Advance(TimeSpan.FromMinutes(10));
            var second = await Submit(client, assignment.Id, "https://example.com/student/v2");
            clock.Advance(TimeSpan.FromMinutes(25));
            var third = await Submit(client, assignment.Id, "https://example.com/student/v3");
            Assert.False(first.IsLate);
            Assert.False(second.IsLate);
            Assert.True(third.IsLate);

            UseToken(client, otherStudent);
            clock.Advance(TimeSpan.FromMinutes(1));
            var otherSubmission = await Submit(client, assignment.Id, "https://example.com/other/v1");

            UseToken(client, student);
            var history = await client.GetFromJsonAsync<SubmissionHistoryResponse>($"/assignments/{assignment.Id}/submissions/mine");
            Assert.NotNull(history);
            Assert.Equal(3, history.SubmissionCount);
            Assert.Equal([third.Id, second.Id, first.Id], history.Submissions.Select(s => s.Id));
            Assert.Equal(third.Id, history.Latest!.Id);
            Assert.Equal(Start.AddMinutes(35), history.LatestSubmittedAt);
            Assert.Equal("https://example.com/student/v3", history.Latest.RepositoryUrl);
            Assert.All(history.Submissions, s => Assert.Equal(history.StudentId, s.StudentId));

            Assert.Equal(HttpStatusCode.NotFound,
                (await client.GetAsync($"/assignments/{Guid.NewGuid()}/submissions/mine")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.GetAsync($"/assignments/{assignment.Id}/submissions/latest")).StatusCode);

            UseToken(client, instructor);
            var all = await client.GetFromJsonAsync<SubmissionResponse[]>($"/assignments/{assignment.Id}/submissions");
            Assert.Equal(4, all!.Length);
            var latest = await client.GetFromJsonAsync<SubmissionResponse[]>($"/assignments/{assignment.Id}/submissions/latest");
            Assert.Equal(
                new[] { third.Id, otherSubmission.Id }.Order(),
                latest!.Select(s => s.Id).Order());
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.GetAsync($"/assignments/{assignment.Id}/submissions/mine")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.GetAsync($"/assignments/{Guid.NewGuid()}/submissions/latest")).StatusCode);

            UseToken(client, otherInstructor);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.GetAsync($"/assignments/{assignment.Id}/submissions/latest")).StatusCode);

            client.DefaultRequestHeaders.Authorization = null;
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.GetAsync($"/assignments/{assignment.Id}/submissions/mine")).StatusCode);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    private static async Task<string> CreateAndLogin(HttpClient client, string role)
    {
        var response = await client.PostAsJsonAsync("/users", new { name = role, role, password = "valid-password" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        var login = await client.PostAsJsonAsync("/login", new { userId = user!.Id, password = "valid-password" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    private static async Task<AssignmentResponse> CreateAssignment(HttpClient client, string dueAt)
    {
        var response = await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "Assignment", dueAt });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssignmentResponse>())!;
    }

    private static async Task<SubmissionResponse> Submit(HttpClient client, Guid assignmentId, string repositoryUrl)
    {
        var response = await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SubmissionResponse>())!;
    }

    private static void UseToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static WebApplicationFactory<Program> CreateFactory(string path, TimeProvider clock) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MiniGitHub", new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Pooling = false
            }.ToString());
            builder.ConfigureTestServices(services => services.AddSingleton(clock));
        });

    private sealed class SteppingTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed record TokenResponse(string AccessToken);
}
