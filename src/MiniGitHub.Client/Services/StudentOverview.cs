namespace MiniGitHub.Client.Services;

/// <summary>Everything a student page needs about one assignment: the assignment, its acceptance and their submissions.</summary>
public sealed record StudentAssignment(AssignmentDto Assignment, AcceptanceDto? Acceptance, SubmissionHistoryDto? History)
{
    public bool IsAccepted => Acceptance is not null;
    public SubmissionDto? Latest => History?.Latest;
    public int SubmissionCount => History?.SubmissionCount ?? 0;

    /// <summary>The status label shown next to the assignment, as (css class, text).</summary>
    public (string Css, string Text) Status => this switch
    {
        { Latest.IsReviewed: true } => ("reviewed", "Reviewed"),
        { Latest.IsLate: true } => ("late", "Submitted late"),
        { Latest: not null } => ("ontime", "Submitted"),
        { Acceptance.IsCompleted: false } => ("pending", "Creating repository"),
        { IsAccepted: true } => ("accepted", "Accepted"),
        _ => ("", "Not accepted")
    };
}

public static class StudentOverview
{
    /// <summary>Loads every assignment with the signed-in student's acceptance and submission history.</summary>
    public static async Task<List<StudentAssignment>> LoadAsync(MiniGitHubApi api)
    {
        var assignmentsTask = api.ListAssignmentsAsync();
        var acceptancesTask = api.ListMyAcceptancesAsync();
        var assignments = await assignmentsTask;
        var acceptances = (await acceptancesTask).ToDictionary(a => a.AssignmentId);
        var histories = await Task.WhenAll(assignments.Select(a => api.GetMyHistoryAsync(a.Id)));
        return assignments.Select((a, i) => new StudentAssignment(a, acceptances.GetValueOrDefault(a.Id), histories[i]))
            .OrderBy(s => s.Assignment.DueAt ?? DateTimeOffset.MaxValue)
            .ToList();
    }

    public static async Task<StudentAssignment?> LoadOneAsync(MiniGitHubApi api, Guid assignmentId)
    {
        var assignment = await api.GetAssignmentAsync(assignmentId);
        if (assignment is null)
            return null;
        var acceptance = (await api.ListMyAcceptancesAsync()).FirstOrDefault(a => a.AssignmentId == assignmentId);
        return new StudentAssignment(assignment, acceptance, await api.GetMyHistoryAsync(assignmentId));
    }
}
