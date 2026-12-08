using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace MiniGitHub.Client.Services;

/// <summary>
/// The signed-in user for one browser tab (one Blazor circuit). The bearer token is kept in protected
/// session storage so a page refresh keeps the user signed in; closing the tab signs them out.
/// </summary>
public sealed class AuthSession(ProtectedSessionStorage storage, ILogger<AuthSession> logger)
{
    private const string StorageKey = "minigithub.session";
    private bool _restored;

    public sealed record SessionState(Guid UserId, string Name, string Role, string AccessToken, DateTimeOffset ExpiresAt);

    public SessionState? State { get; private set; }
    public bool IsSignedIn => State is not null && State.ExpiresAt > DateTimeOffset.UtcNow;
    public bool IsInstructor => IsSignedIn && State!.Role == "Instructor";
    public bool IsStudent => IsSignedIn && State!.Role == "Student";
    public Guid UserId => State?.UserId ?? Guid.Empty;
    public string Name => State?.Name ?? "";

    public event Action? Changed;

    /// <summary>Loads a saved session. Needs JavaScript, so call it after the first interactive render.</summary>
    public async Task RestoreAsync()
    {
        if (_restored)
            return;
        _restored = true;
        try
        {
            var saved = await storage.GetAsync<SessionState>(StorageKey);
            if (saved.Success && saved.Value is { } value && value.ExpiresAt > DateTimeOffset.UtcNow)
                State = value;
        }
        catch (Exception ex)
        {
            // Storage written with another key ring cannot be read; start signed out.
            logger.LogDebug(ex, "Could not restore the saved session.");
        }
        Changed?.Invoke();
    }

    public async Task SignInAsync(UserDto user, TokenDto token)
    {
        State = new SessionState(user.Id, user.Name, user.Role, token.AccessToken,
            DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn - 30));
        _restored = true;
        await storage.SetAsync(StorageKey, State);
        Changed?.Invoke();
    }

    public async Task SignOutAsync()
    {
        State = null;
        try { await storage.DeleteAsync(StorageKey); }
        catch (InvalidOperationException) { /* JavaScript not available yet. */ }
        Changed?.Invoke();
    }
}
