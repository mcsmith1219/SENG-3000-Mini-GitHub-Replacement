using MiniGitHub.Application.Abstractions;
using MiniGitHub.Domain;

namespace MiniGitHub.Application;

public interface IUserService
{
    Task<UserResponse> CreateAsync(string name, UserRole role, string? password, CancellationToken ct);
    Task<UserResponse?> GetAsync(Guid id, CancellationToken ct);
    /// <summary>Returns the account when the password matches, otherwise null.</summary>
    Task<UserResponse?> AuthenticateAsync(Guid userId, string password, CancellationToken ct);
}

public sealed class UserService(IUserRepository users, IPasswordHashService hasher, IUnitOfWork unitOfWork) : IUserService
{
    public async Task<UserResponse> CreateAsync(string name, UserRole role, string? password, CancellationToken ct)
    {
        // USER-02: the role is fixed when the account is created.
        var user = new User(name, role);
        if (password is not null)
            user.SetPasswordHash(hasher.Hash(user, password));
        users.Add(user);
        await unitOfWork.SaveChangesAsync(ct);
        return UserResponse.FromUser(user);
    }

    public async Task<UserResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var user = await users.GetAsync(id, ct);
        return user is null ? null : UserResponse.FromUser(user);
    }

    public async Task<UserResponse?> AuthenticateAsync(Guid userId, string password, CancellationToken ct)
    {
        var user = await users.GetAsync(userId, ct);
        if (user?.PasswordHash is null || !hasher.Verify(user, user.PasswordHash, password))
            return null;
        return UserResponse.FromUser(user);
    }
}
