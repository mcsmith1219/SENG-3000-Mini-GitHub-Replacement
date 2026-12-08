namespace MiniGitHub.Client.Services;

public static class SubmissionMath
{
    /// <summary>Each student's most recent submission, newest first.</summary>
    public static List<SubmissionDto> LatestPerStudent(IEnumerable<SubmissionDto> submissions) =>
        submissions.GroupBy(s => s.StudentId)
            .Select(g => g.OrderByDescending(s => s.SubmittedAt).First())
            .OrderByDescending(s => s.SubmittedAt)
            .ToList();
}
