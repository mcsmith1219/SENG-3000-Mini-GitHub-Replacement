namespace MiniGitHub.Domain;

public sealed class User
{
    private User() { }

    public User(string name, UserRole role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        Id = Guid.NewGuid();
        Name = name.Trim();
        Role = role;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public string? PasswordHash { get; private set; }

    public void SetPasswordHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }
}
