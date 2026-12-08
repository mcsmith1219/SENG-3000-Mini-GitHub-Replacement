using System.Security.Claims;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's account ID from the bearer token.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
