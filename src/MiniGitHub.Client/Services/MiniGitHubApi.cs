using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace MiniGitHub.Client.Services;

/// <summary>
/// Typed client for the MiniGitHub API. Calls run on the Blazor server, so the browser never talks to the
/// API directly and the API needs no CORS policy. Every call sends the signed-in user's bearer token.
/// </summary>
public sealed class MiniGitHubApi(HttpClient http, AuthSession session, NavigationManager navigation)
{
    private static readonly ConcurrentDictionary<Guid, UserDto> UserCache = new();

    // ---- Accounts ----

    public async Task<UserDto> CreateUserAsync(string name, string role, string password) =>
        (await SendAsync<UserDto>(HttpMethod.Post, "/users", new { name, role, password }, authenticate: false))!;

    public async Task<UserDto?> GetUserAsync(Guid id)
    {
        if (UserCache.TryGetValue(id, out var cached))
            return cached;
        try
        {
            var user = await SendAsync<UserDto>(HttpMethod.Get, $"/users/{id}", authenticate: false);
            if (user is not null)
                UserCache[id] = user;
            return user;
        }
        catch (ApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    /// <summary>Display names for the given account IDs; unknown accounts get a shortened ID.</summary>
    public async Task<Dictionary<Guid, string>> GetUserNamesAsync(IEnumerable<Guid> ids)
    {
        var distinct = ids.Distinct().ToList();
        var users = await Task.WhenAll(distinct.Select(GetUserAsync));
        return distinct.Zip(users).ToDictionary(p => p.First, p => p.Second?.Name ?? Format.ShortId(p.First));
    }

    public async Task SignInAsync(Guid userId, string password)
    {
        TokenDto token;
        try
        {
            token = (await SendAsync<TokenDto>(HttpMethod.Post, "/login", new { userId, password }, authenticate: false))!;
        }
        catch (ApiException ex) when (ex.StatusCode == 401)
        {
            throw new ApiException(401, "That account ID and password don't match.");
        }
        catch (ApiException ex) when (ex.StatusCode == 429)
        {
            throw new ApiException(429, "Too many sign-in attempts. Wait a minute and try again.");
        }
        var user = await GetUserAsync(userId) ?? throw new ApiException(404, "Account not found.");
        await session.SignInAsync(user, token);
    }

    // ---- Assignments ----

    public async Task<IReadOnlyList<AssignmentDto>> ListAssignmentsAsync() =>
        (await SendAsync<List<AssignmentDto>>(HttpMethod.Get, "/assignments"))!;

    public async Task<AssignmentDto?> GetAssignmentAsync(Guid id)
    {
        try { return await SendAsync<AssignmentDto>(HttpMethod.Get, $"/assignments/{id}"); }
        catch (ApiException ex) when (ex.StatusCode == 404) { return null; }
    }

    public async Task<AssignmentDto> CreateAssignmentAsync(string title, string description, DateTimeOffset dueAt) =>
        (await SendAsync<AssignmentDto>(HttpMethod.Post, "/assignments", new { title, description, dueAt = Format.Iso(dueAt) }))!;

    public async Task<AssignmentDto> SetDueDateAsync(Guid assignmentId, DateTimeOffset dueAt) =>
        (await SendAsync<AssignmentDto>(HttpMethod.Patch, $"/assignments/{assignmentId}/due-date", new { dueAt = Format.Iso(dueAt) }))!;

    // ---- Acceptance (asynchronous: 202 Accepted, then poll) ----

    /// <summary>
    /// Accepts the assignment. The API answers 202 Accepted straight away and a background worker creates the
    /// repository; the returned acceptance is Pending until then. If the student already accepted, the
    /// existing acceptance is returned instead.
    /// </summary>
    public async Task<AcceptanceDto> AcceptAsync(Guid assignmentId)
    {
        try
        {
            return (await SendAsync<AcceptanceDto>(HttpMethod.Post, $"/assignments/{assignmentId}/accept"))!;
        }
        catch (ApiException ex) when (ex.StatusCode == 409 && ex.Extensions.TryGetValue("acceptanceId", out var raw) &&
                                      Guid.TryParse(raw?.ToString(), out var existingId))
        {
            return await GetAcceptanceAsync(existingId);
        }
    }

    public async Task<AcceptanceDto> GetAcceptanceAsync(Guid id) =>
        (await SendAsync<AcceptanceDto>(HttpMethod.Get, $"/acceptances/{id}"))!;

    /// <summary>Polls the acceptance until the background worker completes it, reporting each state seen.</summary>
    public async Task<AcceptanceDto> WaitForAcceptanceAsync(AcceptanceDto acceptance, Action<AcceptanceDto, int>? onPoll = null,
        TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        var attempt = 0;
        while (!acceptance.IsCompleted)
        {
            if (DateTime.UtcNow > deadline)
                throw new ApiException(504, "The repository is taking longer than expected. Refresh in a moment to check again.");
            await Task.Delay(TimeSpan.FromMilliseconds(400), ct);
            acceptance = await GetAcceptanceAsync(acceptance.Id);
            onPoll?.Invoke(acceptance, ++attempt);
        }
        return acceptance;
    }

    public async Task<IReadOnlyList<AcceptanceDto>> ListMyAcceptancesAsync() =>
        (await SendAsync<List<AcceptanceDto>>(HttpMethod.Get, "/acceptances"))!;

    /// <summary>Who has accepted the assignment, oldest first.</summary>
    public async Task<IReadOnlyList<AcceptanceDto>> ListAssignmentAcceptancesAsync(Guid assignmentId)
    {
        try { return (await SendAsync<List<AcceptanceDto>>(HttpMethod.Get, $"/assignments/{assignmentId}/acceptances"))!; }
        catch (ApiException ex) when (ex.StatusCode == 404) { return []; }
    }

    public async Task<RepositoryDto?> GetRepositoryAsync(Guid id)
    {
        try { return await SendAsync<RepositoryDto>(HttpMethod.Get, $"/repositories/{id}"); }
        catch (ApiException ex) when (ex.StatusCode is 404 or 403) { return null; }
    }

    public async Task<IReadOnlyList<NotificationDto>> ListNotificationsAsync() =>
        (await SendAsync<List<NotificationDto>>(HttpMethod.Get, "/notifications"))!;

    // ---- Submissions ----

    public async Task<SubmissionDto> SubmitAsync(Guid assignmentId, string repositoryUrl) =>
        (await SendAsync<SubmissionDto>(HttpMethod.Post, "/submissions", new { assignmentId, repositoryUrl }))!;

    public async Task<SubmissionHistoryDto?> GetMyHistoryAsync(Guid assignmentId)
    {
        try { return await SendAsync<SubmissionHistoryDto>(HttpMethod.Get, $"/assignments/{assignmentId}/submissions/mine"); }
        catch (ApiException ex) when (ex.StatusCode == 404) { return null; }
    }

    public async Task<IReadOnlyList<SubmissionDto>> ListAssignmentSubmissionsAsync(Guid assignmentId) =>
        (await SendAsync<List<SubmissionDto>>(HttpMethod.Get, $"/assignments/{assignmentId}/submissions"))!;

    public async Task<IReadOnlyList<SubmissionDto>> ListLatestSubmissionsAsync(Guid assignmentId) =>
        (await SendAsync<List<SubmissionDto>>(HttpMethod.Get, $"/assignments/{assignmentId}/submissions/latest"))!;

    public async Task<IReadOnlyList<SubmissionDto>> ListInstructorSubmissionsAsync() =>
        (await SendAsync<List<SubmissionDto>>(HttpMethod.Get, "/submissions"))!;

    public async Task<SubmissionDto> MarkReviewedAsync(Guid submissionId) =>
        (await SendAsync<SubmissionDto>(HttpMethod.Patch, $"/submissions/{submissionId}/review"))!;

    // ---- Plumbing ----

    private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body = null, bool authenticate = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        if (authenticate && session.State is { } state)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", state.AccessToken);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request);
        }
        catch (HttpRequestException)
        {
            throw new ApiException(503, $"Can't reach the MiniGitHub API at {http.BaseAddress}. Is it running?");
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
                return response.Content.Headers.ContentLength == 0 ? default : await response.Content.ReadFromJsonAsync<T>();

            if (response.StatusCode == HttpStatusCode.Unauthorized && authenticate)
            {
                await session.SignOutAsync();
                navigation.NavigateTo("/login?expired=true");
            }
            throw await ToExceptionAsync(response);
        }
    }

    private static async Task<ApiException> ToExceptionAsync(HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        var message = response.StatusCode switch
        {
            HttpStatusCode.Forbidden => "You don't have permission to do that.",
            HttpStatusCode.NotFound => "Not found.",
            HttpStatusCode.Unauthorized => "Your session has ended. Sign in again.",
            _ => $"The API returned {status} {response.ReasonPhrase}."
        };
        var extensions = new Dictionary<string, object?>();
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                    message = string.Join(" ", errors.EnumerateObject()
                        .SelectMany(e => e.Value.EnumerateArray().Select(v => v.GetString())));
                else if (root.TryGetProperty("title", out var title) && status is >= 400 and < 500 && status != 404 && status != 403)
                    message = title.GetString() + (root.TryGetProperty("detail", out var detail) ? " " + detail.GetString() : "");
                foreach (var property in root.EnumerateObject())
                    extensions[property.Name] = property.Value.ToString();
            }
        }
        catch (JsonException) { }
        return new ApiException(status, message, extensions);
    }
}

/// <summary>Formatting shared by the pages: times in the course time zone, short IDs and repository names.</summary>
public static class Format
{
    /// <summary>The course runs on Eastern time (ECU); all due dates are shown in it.</summary>
    public static readonly TimeZoneInfo CourseZone = FindZone("America/New_York");
    public const string CourseZoneLabel = "ET";

    private static TimeZoneInfo FindZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Local; }
    }

    public static DateTimeOffset ToCourse(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, CourseZone);

    public static string Iso(DateTimeOffset value) => value.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    public static string Due(DateTimeOffset? dueAt) =>
        dueAt is { } d ? ToCourse(d).ToString("MMM d · h:mm tt", CultureInfo.InvariantCulture) : "No due date";

    public static string DueLong(DateTimeOffset? dueAt) =>
        dueAt is { } d ? ToCourse(d).ToString("ddd, MMM d, yyyy 'at' h:mm tt", CultureInfo.InvariantCulture) + " " + CourseZoneLabel : "No due date";

    public static string When(DateTimeOffset? value) =>
        value is { } v ? ToCourse(v).ToString("MMM d, yyyy · h:mm tt", CultureInfo.InvariantCulture) : "—";

    public static string Short(DateTimeOffset? value) =>
        value is { } v ? ToCourse(v).ToString("MMM d · h:mm tt", CultureInfo.InvariantCulture) : "—";

    public static string Ago(DateTimeOffset value)
    {
        var span = DateTimeOffset.UtcNow - value;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 2) return "Yesterday";
        return ToCourse(value).ToString("MMM d", CultureInfo.InvariantCulture);
    }

    /// <summary>Time left until the deadline, as "3d 14h 22m", or null once it has passed.</summary>
    public static string? Remaining(DateTimeOffset? dueAt)
    {
        if (dueAt is not { } d) return null;
        var span = d - DateTimeOffset.UtcNow;
        if (span <= TimeSpan.Zero) return null;
        return span.TotalDays >= 1 ? $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m"
             : span.TotalHours >= 1 ? $"{span.Hours}h {span.Minutes}m"
             : $"{Math.Max(1, span.Minutes)}m";
    }

    public static string ShortId(Guid id) => id.ToString()[..8];

    public static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
            _ => $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}"
        };
    }

    public static string Slug(string text)
    {
        var chars = text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length == 0 ? "repo" : slug;
    }

    public static string RepoName(string owner, string assignmentTitle) => $"{Slug(owner)} / {Slug(assignmentTitle)}";
}
