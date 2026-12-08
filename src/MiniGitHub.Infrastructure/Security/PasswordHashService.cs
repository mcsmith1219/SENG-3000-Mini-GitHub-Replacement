using Microsoft.AspNetCore.Identity;
using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Infrastructure.Security;

/// <summary>Adapts ASP.NET Core Identity's password hasher (PBKDF2) to the Application layer's port.</summary>
internal sealed class PasswordHashService : IPasswordHashService
{
    private readonly PasswordHasher<User> hasher = new();

    public string Hash(User user, string password) => hasher.HashPassword(user, password);

    public bool Verify(User user, string passwordHash, string password) =>
        hasher.VerifyHashedPassword(user, passwordHash, password) != PasswordVerificationResult.Failed;
}
