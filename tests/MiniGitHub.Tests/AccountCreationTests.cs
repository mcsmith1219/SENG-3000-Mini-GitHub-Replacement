using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using MiniGitHub.Domain;

namespace MiniGitHub.Tests;

public class AccountCreationTests
{
    [Theory]
    [InlineData("Instructor")]
    [InlineData("Student")]
    public async Task Created_account_retains_its_role_after_restart(string role)
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            Guid id;
            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                var response = await client.PostAsJsonAsync("/users", new { name = "Alex", role });
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                var user = await response.Content.ReadFromJsonAsync<UserResponse>();
                Assert.NotNull(user);
                Assert.Equal(role, user.Role);
                id = user.Id;
                Assert.Equal($"/users/{id}", response.Headers.Location?.OriginalString);
            }

            using (var factory = CreateFactory(dbPath))
            using (var client = factory.CreateClient())
            {
                var user = await client.GetFromJsonAsync<UserResponse>($"/users/{id}");
                Assert.NotNull(user);
                Assert.Equal("Alex", user.Name);
                Assert.Equal(role, user.Role);
            }
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Admin")]
    [InlineData("1")]
    public async Task Account_creation_rejects_missing_or_invalid_role(string? role)
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var response = await client.PostAsJsonAsync("/users", new { name = "Alex", role });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public async Task Account_creation_rejects_omitted_role_and_blank_name()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            var missingRole = await client.PostAsJsonAsync("/users", new { name = "Alex" });
            var blankName = await client.PostAsJsonAsync("/users", new { name = " ", role = "Student" });
            Assert.Equal(HttpStatusCode.BadRequest, missingRole.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, blankName.StatusCode);
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    [Fact]
    public void User_rejects_invalid_enum_values()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new User("Alex", (UserRole)0));
    }

    [Fact]
    public async Task Database_rejects_invalid_roles()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"minigithub-{Guid.NewGuid()}.db");
        try
        {
            using var factory = CreateFactory(dbPath);
            using var client = factory.CreateClient();
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Pooling = false
            }.ToString());
            await connection.OpenAsync();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO Users (Id, Name, Role) VALUES ($id, 'Alex', 'Admin')";
            command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
            await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync());
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(string dbPath)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Pooling = false
        }.ToString();
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:MiniGitHub", connectionString));
    }
}
