using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;
using static MiniGitHub.Tests.AssignmentAcceptanceTests;

namespace MiniGitHub.Tests;

public class AssignmentBrowsingTests
{
    [Fact]
    public async Task Student_browses_two_saved_assignments_after_restart_and_accepts_one()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            Guid studentId;
            var assignments = new List<AssignmentResponse>();
            using (var factory = CreateFactory(path))
            using (var client = factory.CreateClient())
            {
                var (instructorId, instructor) = await CreateUserAndLogin(client, "Instructor");
                (studentId, var student) = await CreateUserAndLogin(client, "Student");
                UseToken(client, instructor);
                for (var i = 1; i <= 2; i++)
                {
                    var response = await client.PostAsJsonAsync("/assignments", new
                    {
                        title = $" Assignment {i} ", description = $" Saved description {i} ",
                        dueAt = $"2027-01-0{i}T23:59:00Z"
                    });
                    Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                    var assignment = (await response.Content.ReadFromJsonAsync<AssignmentResponse>())!;
                    Assert.NotEqual(Guid.Empty, assignment.Id);
                    Assert.Equal(instructorId, assignment.InstructorId);
                    Assert.Equal($"Assignment {i}", assignment.Title);
                    Assert.Equal($"Saved description {i}", assignment.Description);
                    Assert.Equal(new DateTimeOffset(2027, 1, i, 23, 59, 0, TimeSpan.Zero), assignment.DueAt);
                    Assert.Equal($"/assignments/{assignment.Id}", response.Headers.Location?.OriginalString);
                    assignments.Add(assignment);
                }
                UseToken(client, student);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/assignments", new
                {
                    title = "Forbidden", description = "Valid description", dueAt = "2027-01-01T00:00:00Z"
                })).StatusCode);
            }

            using (var factory = CreateFactory(path))
            using (var client = factory.CreateClient())
            {
                UseToken(client, await Login(client, studentId));
                var response = await client.GetAsync("/assignments");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var browsed = (await response.Content.ReadFromJsonAsync<AssignmentResponse[]>())!;
                Assert.Equal(assignments.ToArray(), browsed);
                foreach (var assignment in browsed)
                    Assert.Equal(assignment, await client.GetFromJsonAsync<AssignmentResponse>($"/assignments/{assignment.Id}"));
                var accepted = await client.PostAsync($"/assignments/{browsed[0].Id}/accept", null);
                Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
                var repository = (await accepted.Content.ReadFromJsonAsync<RepositoryResponse>())!;
                Assert.Equal(studentId, repository.StudentId);
                Assert.Equal(browsed[0].Id, repository.AssignmentId);
                Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/assignments/{browsed[0].Id}/accept", null)).StatusCode);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Browsing_requires_sign_in_and_returns_an_empty_array_when_no_assignments_exist()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(path);
            using var client = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/assignments")).StatusCode);
            var (_, student) = await CreateUserAndLogin(client, "Student");
            UseToken(client, student);
            var response = await client.GetAsync("/assignments");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty((await response.Content.ReadFromJsonAsync<AssignmentResponse[]>())!);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("title", null)]
    [InlineData("title", "   ")]
    [InlineData("description", null)]
    [InlineData("description", "")]
    [InlineData("description", " \t ")]
    [InlineData("dueAt", null)]
    [InlineData("dueAt", "not-a-date")]
    public async Task Creation_rejects_missing_or_blank_required_fields_without_saving(string field, string? value)
    {
        var path = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(path);
            using var client = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
            UseToken(client, instructor);
            var request = new Dictionary<string, string>
            {
                ["title"] = "Assignment", ["description"] = "Complete the assignment.",
                ["dueAt"] = "2027-01-01T00:00:00Z"
            };
            if (value is null) request.Remove(field);
            else request[field] = value;
            var response = await client.PostAsJsonAsync("/assignments", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
            Assert.Empty((await client.GetFromJsonAsync<AssignmentResponse[]>("/assignments"))!);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Description_migration_preserves_existing_assignments_and_acceptances()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            var options = new DbContextOptionsBuilder<MiniGitHubDbContext>().UseSqlite(
                new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()).Options;
            var assignmentId = Guid.NewGuid();
            var instructor = new User("Instructor", UserRole.Instructor);
            var student = new User("Student", UserRole.Student);
            var dueAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
            await using (var db = new MiniGitHubDbContext(options))
            {
                await db.GetService<IMigrator>().MigrateAsync("20261130063828_PreventDuplicateAcceptance");
                db.Users.AddRange(instructor, student);
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Assignments (Id, InstructorId, Title, DueAt) VALUES ({assignmentId}, {instructor.Id}, {"Legacy assignment"}, {dueAt})");
                db.Repositories.Add(new Repository(student.Id, assignmentId, dueAt));
                await db.SaveChangesAsync();
            }
            await using (var db = new MiniGitHubDbContext(options))
            {
                await db.Database.MigrateAsync();
                Assert.False(db.Database.HasPendingModelChanges());
                var assignment = await db.Assignments.SingleAsync();
                Assert.Equal(assignmentId, assignment.Id);
                Assert.Equal(instructor.Id, assignment.InstructorId);
                Assert.Equal("Legacy assignment", assignment.Title);
                Assert.Equal(dueAt, assignment.DueAt);
                Assert.Equal("", assignment.Description);
                var repository = await db.Repositories.SingleAsync();
                Assert.Equal(student.Id, repository.StudentId);
                Assert.Equal(assignmentId, repository.AssignmentId);
                var created = new Assignment(instructor.Id, "New assignment", "New description", dueAt);
                db.Assignments.Add(created);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                Assert.Equal("New description", (await db.Assignments.SingleAsync(a => a.Id == created.Id)).Description);
            }
        }
        finally { File.Delete(path); }
    }
}
