using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;
using static MiniGitHub.Tests.AssignmentAcceptanceTests;

namespace MiniGitHub.Tests;

public class AsyncAcceptanceWorkflowTests
{
    [Fact]
    public async Task Pending_acceptances_are_processed_when_the_worker_starts()
    {
        // Simulates the process stopping after an acceptance was saved but before the worker handled it.
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            var options = new DbContextOptionsBuilder<MiniGitHubDbContext>().UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Pooling = false
            }.ToString()).Options;
            var instructor = new User("Instructor", UserRole.Instructor);
            var student = new User("Student", UserRole.Student);
            var assignment = new Assignment(instructor.Id, "Recovered", "Complete the assignment.", DateTimeOffset.UtcNow.AddDays(7));
            var acceptance = new AssignmentAcceptance(student.Id, assignment.Id, DateTimeOffset.UtcNow);
            await using (var db = new MiniGitHubDbContext(options))
            {
                await db.Database.MigrateAsync();
                db.Users.AddRange(instructor, student);
                db.Assignments.Add(assignment);
                db.AssignmentAcceptances.Add(acceptance);
                await db.SaveChangesAsync();
            }

            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MiniGitHubDbContext>();
                var saved = await db.AssignmentAcceptances.AsNoTracking().SingleAsync(a => a.Id == acceptance.Id);
                if (saved.Status == AcceptanceStatus.Completed)
                {
                    var repository = await db.Repositories.SingleAsync(r => r.Id == saved.RepositoryId);
                    Assert.Equal(student.Id, repository.StudentId);
                    Assert.Equal(assignment.Id, repository.AssignmentId);
                    var notification = await db.Notifications.SingleAsync(n => n.RecipientId == student.Id);
                    Assert.Equal(repository.Id, notification.RepositoryId);
                    break;
                }
                Assert.True(DateTime.UtcNow < deadline, "The pending acceptance was not processed.");
                await Task.Delay(25);
            }
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Instructor_can_view_all_submissions_to_their_assignments()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
            var (_, otherInstructor) = await CreateUserAndLogin(client, "Instructor");
            var (_, student) = await CreateUserAndLogin(client, "Student");

            UseToken(client, instructor);
            var first = await CreateAssignment(client);
            var second = await CreateAssignment(client);
            UseToken(client, otherInstructor);
            var other = await CreateAssignment(client);

            UseToken(client, student);
            foreach (var assignmentId in new[] { first, second, other })
            {
                var response = await client.PostAsJsonAsync("/submissions", new { assignmentId, repositoryUrl = "https://example.com/repo" });
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/submissions")).StatusCode);

            UseToken(client, instructor);
            var all = (await client.GetFromJsonAsync<SubmissionResponse[]>("/submissions"))!;
            Assert.Equal(new[] { first, second }.Order(), all.Select(s => s.AssignmentId!.Value).Order());
            Assert.All(all, s => Assert.False(s.IsLate));
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Student_can_list_their_own_acceptances()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
            var (studentId, student) = await CreateUserAndLogin(client, "Student");
            var (_, otherStudent) = await CreateUserAndLogin(client, "Student");

            UseToken(client, instructor);
            var first = await CreateAssignment(client);
            var second = await CreateAssignment(client);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/acceptances")).StatusCode);

            UseToken(client, otherStudent);
            await AcceptAndWait(client, second);

            UseToken(client, student);
            Assert.Empty((await client.GetFromJsonAsync<AcceptanceResponse[]>("/acceptances"))!);
            var repository = await AcceptAndWait(client, first);

            var mine = (await client.GetFromJsonAsync<AcceptanceResponse[]>("/acceptances"))!;
            var only = Assert.Single(mine);
            Assert.Equal(studentId, only.StudentId);
            Assert.Equal(first, only.AssignmentId);
            Assert.Equal("Completed", only.Status);
            Assert.Equal(repository.Id, only.RepositoryId);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Anyone_signed_in_can_see_who_accepted_an_assignment()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
            var (firstId, first) = await CreateUserAndLogin(client, "Student");
            var (secondId, second) = await CreateUserAndLogin(client, "Student");

            UseToken(client, instructor);
            var assignment = await CreateAssignment(client);
            Assert.Empty((await client.GetFromJsonAsync<AcceptanceResponse[]>($"/assignments/{assignment}/acceptances"))!);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/assignments/{Guid.NewGuid()}/acceptances")).StatusCode);

            UseToken(client, first);
            await AcceptAndWait(client, assignment);
            UseToken(client, second);
            await AcceptAndWait(client, assignment);

            var list = (await client.GetFromJsonAsync<AcceptanceResponse[]>($"/assignments/{assignment}/acceptances"))!;
            Assert.Equal(new[] { firstId, secondId }.Order(), list.Select(a => a.StudentId).Order());

            client.DefaultRequestHeaders.Authorization = null;
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/assignments/{assignment}/acceptances")).StatusCode);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }
}
