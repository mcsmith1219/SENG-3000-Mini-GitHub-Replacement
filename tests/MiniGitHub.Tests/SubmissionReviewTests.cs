using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;

namespace MiniGitHub.Tests;

public class SubmissionReviewTests
{
    [Fact]
    public async Task Owner_lists_only_submissions_for_the_requested_assignment()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var instructor = await CreateAndLogin(client, "Instructor");
            var otherInstructor = await CreateAndLogin(client, "Instructor");
            var student = await CreateAndLogin(client, "Student");
            var otherStudent = await CreateAndLogin(client, "Student");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructor);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = " " })).StatusCode);
            var firstAssignment = await CreateAssignment(client, "First");
            var secondAssignment = await CreateAssignment(client, "Second");
            var emptyAssignment = await CreateAssignment(client, "Empty");
            var assignment = await client.GetFromJsonAsync<AssignmentResponse>($"/assignments/{firstAssignment}");
            Assert.Equal("First", assignment!.Title);
            Assert.Empty((await client.GetFromJsonAsync<SubmissionResponse[]>($"/assignments/{emptyAssignment}/submissions"))!);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/assignments/{Guid.NewGuid()}/submissions")).StatusCode);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title = "Forbidden" })).StatusCode);
            var first = await CreateSubmission(client, firstAssignment, "https://example.com/first");
            var otherAssignment = await CreateSubmission(client, secondAssignment, "https://example.com/other");
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/assignments/{firstAssignment}/submissions")).StatusCode);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherStudent);
            var second = await CreateSubmission(client, firstAssignment, "https://example.com/second");
            client.DefaultRequestHeaders.Authorization = null;
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/assignments/{firstAssignment}/submissions")).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherInstructor);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/assignments/{firstAssignment}/submissions")).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructor);
            Assert.Equal(HttpStatusCode.OK, (await client.PatchAsync($"/submissions/{second.Id}/review", null)).StatusCode);
            var submissions = await client.GetFromJsonAsync<SubmissionResponse[]>($"/assignments/{firstAssignment}/submissions");
            Assert.NotNull(submissions);
            Assert.Equal(2, submissions.Length);
            Assert.Contains(submissions, s => s.Id == first.Id && !s.IsReviewed && s.AssignmentId == firstAssignment);
            Assert.Contains(submissions, s => s.Id == second.Id && s.IsReviewed && s.AssignmentId == firstAssignment);
            Assert.DoesNotContain(submissions, s => s.Id == otherAssignment.Id);
            Assert.NotEqual(first.StudentId, second.StudentId);

            using var restartedFactory = CreateFactory(dbPath);
            using var restartedClient = restartedFactory.CreateClient();
            var restartedToken = await Login(restartedClient, assignment.InstructorId);
            restartedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", restartedToken);
            var persisted = await restartedClient.GetFromJsonAsync<SubmissionResponse[]>($"/assignments/{firstAssignment}/submissions");
            Assert.NotNull(persisted);
            Assert.Equal(2, persisted.Length);
            Assert.Contains(persisted, s => s.Id == second.Id && s.IsReviewed);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Migration_preserves_existing_unlinked_submissions()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        var submissionId = Guid.NewGuid();
        try
        {
            var options = new DbContextOptionsBuilder<MiniGitHubDbContext>().UseSqlite(ConnectionString(dbPath)).Options;
            Guid studentId;
            await using (var db = new MiniGitHubDbContext(options))
            {
                await db.GetService<IMigrator>().MigrateAsync("20261130021417_AddSubmissionsAndPasswords");
                var user = new User("Existing student", UserRole.Student);
                user.SetPasswordHash(new PasswordHasher<User>().HashPassword(user, "valid-password"));
                db.Users.Add(user);
                await db.SaveChangesAsync();
                studentId = user.Id;
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Submissions (Id, StudentId, RepositoryUrl, IsReviewed) VALUES ({submissionId}, {studentId}, {"https://example.com/legacy"}, {true})");
            }

            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var token = await Login(client, studentId);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var submission = await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{submissionId}");
            Assert.NotNull(submission);
            Assert.Null(submission.AssignmentId);
            Assert.True(submission.IsReviewed);
            Assert.Equal("https://example.com/legacy", submission.RepositoryUrl);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Only_instructors_can_review_and_the_review_persists()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            Guid submissionId;
            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                var student = await CreateAndLogin(client, "Student");
                var instructor = await CreateAndLogin(client, "Instructor");
                var otherStudent = await CreateAndLogin(client, "Student");

                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructor);
                var assignmentId = await CreateAssignment(client, "Assignment");
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student);
                var created = await client.PostAsJsonAsync("/submissions", new { repositoryUrl = "https://example.com/repo", assignmentId });
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
                var submission = await created.Content.ReadFromJsonAsync<SubmissionResponse>();
                Assert.NotNull(submission);
                Assert.False(submission.IsReviewed);
                submissionId = submission.Id;

                var forbidden = await client.PatchAsync($"/submissions/{submissionId}/review", null);
                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
                Assert.False((await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{submissionId}"))!.IsReviewed);

                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherStudent);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/submissions/{submissionId}")).StatusCode);
                client.DefaultRequestHeaders.Authorization = null;
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsync($"/submissions/{submissionId}/review", null)).StatusCode);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-token");
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsync($"/submissions/{submissionId}/review", null)).StatusCode);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructor);
                Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsync($"/submissions/{Guid.NewGuid()}/review", null)).StatusCode);
                var reviewed = await client.PatchAsync($"/submissions/{submissionId}/review", null);
                Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
                Assert.True((await reviewed.Content.ReadFromJsonAsync<SubmissionResponse>())!.IsReviewed);
                Assert.Equal(HttpStatusCode.OK, (await client.PatchAsync($"/submissions/{submissionId}/review", null)).StatusCode);
            }

            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                var instructor = await CreateAndLogin(client, "Instructor");
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructor);
                var persisted = await client.GetFromJsonAsync<SubmissionResponse>($"/submissions/{submissionId}");
                Assert.NotNull(persisted);
                Assert.True(persisted.IsReviewed);
            }
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Login_and_submission_creation_validate_credentials_and_role()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/openapi/v1.json")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PostAsJsonAsync("/users", new { name = "Student", role = "Student", password = "short" })).StatusCode);
            var userResponse = await client.PostAsJsonAsync("/users", new { name = "Student", role = "Student", password = "valid-password" });
            var user = await userResponse.Content.ReadFromJsonAsync<UserResponse>();
            Assert.NotNull(user);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync("/login", new { userId = user.Id, password = "wrong-password" })).StatusCode);

            var oldUserResponse = await client.PostAsJsonAsync("/users", new { name = "Legacy", role = "Instructor" });
            var oldUser = await oldUserResponse.Content.ReadFromJsonAsync<UserResponse>();
            Assert.NotNull(oldUser);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync("/login", new { userId = oldUser.Id, password = "valid-password" })).StatusCode);

            var instructor = await CreateAndLogin(client, "Instructor");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructor);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync("/submissions", new { repositoryUrl = "https://example.com/repo", assignmentId = Guid.NewGuid() })).StatusCode);
            var assignmentId = await CreateAssignment(client, "Assignment");

            var token = await Login(client, user.Id);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PostAsJsonAsync("/submissions", new { repositoryUrl = "file:///secret", assignmentId })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PostAsJsonAsync("/submissions", new { repositoryUrl = "https://example.com/repo" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.PostAsJsonAsync("/submissions", new { repositoryUrl = "https://example.com/repo", assignmentId = Guid.NewGuid() })).StatusCode);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Login_is_rate_limited()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            for (var i = 0; i < 5; i++)
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await client.PostAsJsonAsync("/login", new { userId = Guid.NewGuid(), password = "wrong-password" })).StatusCode);
            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await client.PostAsJsonAsync("/login", new { userId = Guid.NewGuid(), password = "wrong-password" })).StatusCode);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Existing_database_is_migrated_without_losing_users()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        var userId = Guid.NewGuid();
        try
        {
            using (var connection = new SqliteConnection(ConnectionString(dbPath)))
            {
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE "Users" ("Id" TEXT NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL,
                        "Role" TEXT NOT NULL CONSTRAINT "CK_Users_Role" CHECK ("Role" IN ('Instructor', 'Student')));
                    INSERT INTO "Users" ("Id", "Name", "Role") VALUES ($id, 'Existing', 'Student');
                    """;
                command.Parameters.AddWithValue("$id", userId.ToString().ToUpperInvariant());
                await command.ExecuteNonQueryAsync();
            }

            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var user = await client.GetFromJsonAsync<UserResponse>($"/users/{userId}");
            Assert.NotNull(user);
            Assert.Equal("Existing", user.Name);
            Assert.Equal("Student", user.Role);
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
        Assert.NotNull(user);
        return await Login(client, user.Id);
    }

    private static async Task<Guid> CreateAssignment(HttpClient client, string title)
    {
        var response = await client.PostAsJsonAsync("/assignments", new { description = "Complete the assignment.", title, dueAt = "2099-01-01T00:00:00Z" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var assignment = await response.Content.ReadFromJsonAsync<AssignmentResponse>();
        Assert.NotNull(assignment);
        return assignment.Id;
    }

    private static async Task<SubmissionResponse> CreateSubmission(HttpClient client, Guid assignmentId, string repositoryUrl)
    {
        var response = await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var submission = await response.Content.ReadFromJsonAsync<SubmissionResponse>();
        Assert.NotNull(submission);
        return submission;
    }

    private static async Task<string> Login(HttpClient client, Guid userId)
    {
        var response = await client.PostAsJsonAsync("/login", new { userId, password = "valid-password" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(token);
        return token.AccessToken;
    }

    private static string ConnectionString(string path) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Pooling = false
    }.ToString();

    private static WebApplicationFactory<Program> CreateFactory(string path) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:MiniGitHub", ConnectionString(path)));

    private sealed record TokenResponse(string AccessToken);
}
