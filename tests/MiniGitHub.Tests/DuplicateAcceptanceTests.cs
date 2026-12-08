using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniGitHub.Domain;
using MiniGitHub.Infrastructure;
using static MiniGitHub.Tests.AssignmentAcceptanceTests;

namespace MiniGitHub.Tests;

public class DuplicateAcceptanceTests
{
    [Fact]
    public async Task Accepting_the_same_assignment_twice_is_rejected_without_a_duplicate_record()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
            var (studentId, student) = await CreateUserAndLogin(client, "Student");
            var (otherStudentId, otherStudent) = await CreateUserAndLogin(client, "Student");

            UseToken(client, instructor);
            var assignmentId = await CreateAssignment(client);
            var secondAssignmentId = await CreateAssignment(client);

            UseToken(client, student);
            var repository = await AcceptAndWait(client, assignmentId);

            var again = await client.PostAsync($"/assignments/{assignmentId}/accept", null);
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
            var problem = await again.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.Equal("Assignment already accepted.", problem!.Title);
            Assert.Equal(repository.Id.ToString(), problem.Extensions["repositoryId"]?.ToString());
            Assert.True(problem.Extensions.ContainsKey("acceptanceId"));

            // The same student can still accept a different assignment, and another student can accept this one.
            await AcceptAndWait(client, secondAssignmentId);
            UseToken(client, otherStudent);
            await AcceptAndWait(client, assignmentId);

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MiniGitHubDbContext>();
            Assert.Equal(1, await db.Repositories.CountAsync(r => r.StudentId == studentId && r.AssignmentId == assignmentId));
            Assert.Equal(1, await db.Repositories.CountAsync(r => r.StudentId == otherStudentId && r.AssignmentId == assignmentId));
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Concurrent_acceptances_create_only_one_record()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var (_, instructor) = await CreateUserAndLogin(client, "Instructor");
            var (studentId, student) = await CreateUserAndLogin(client, "Student");
            UseToken(client, instructor);
            var assignmentId = await CreateAssignment(client);
            UseToken(client, student);

            var responses = await Task.WhenAll(Enumerable.Range(0, 5)
                .Select(_ => client.PostAsync($"/assignments/{assignmentId}/accept", null)));
            var accepted = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Accepted);
            Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Accepted, HttpStatusCode.Conflict }));
            await WaitForCompletion(client, (await accepted.Content.ReadFromJsonAsync<AcceptanceResponse>())!.Id);

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MiniGitHubDbContext>();
            Assert.Equal(1, await db.Repositories.CountAsync(r => r.StudentId == studentId && r.AssignmentId == assignmentId));
            Assert.Equal(1, await db.AssignmentAcceptances.CountAsync(a => a.StudentId == studentId && a.AssignmentId == assignmentId));
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Database_rejects_duplicate_repository_records()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            var options = new DbContextOptionsBuilder<MiniGitHubDbContext>().UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Pooling = false
            }.ToString()).Options;
            await using var db = new MiniGitHubDbContext(options);
            await db.Database.MigrateAsync();
            var instructor = new User("Instructor", UserRole.Instructor);
            var student = new User("Student", UserRole.Student);
            db.Users.AddRange(instructor, student);
            var assignment = new Assignment(instructor.Id, "Assignment", "Complete the assignment.", DateTimeOffset.UtcNow);
            db.Assignments.Add(assignment);
            db.Repositories.Add(new Repository(student.Id, assignment.Id, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();

            db.Repositories.Add(new Repository(student.Id, assignment.Id, DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            File.Delete(dbPath);
        }
    }
}
