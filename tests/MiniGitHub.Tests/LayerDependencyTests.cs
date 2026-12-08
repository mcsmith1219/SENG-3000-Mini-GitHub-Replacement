using System.Reflection;
using MiniGitHub.Domain;

namespace MiniGitHub.Tests;

/// <summary>Guards the layered architecture: dependencies point inward toward the Domain layer.</summary>
public class LayerDependencyTests
{
    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    public void Domain_depends_on_no_other_layer_or_framework()
    {
        var references = References(typeof(Assignment).Assembly);
        Assert.DoesNotContain(references, r => r.StartsWith("MiniGitHub.") || r.StartsWith("Microsoft.EntityFrameworkCore") || r.StartsWith("Microsoft.AspNetCore"));
    }

    [Fact]
    public void Application_depends_only_on_Domain()
    {
        var references = References(typeof(IAssignmentService).Assembly);
        Assert.Contains("MiniGitHub.Domain", references);
        Assert.DoesNotContain(references, r => r is "MiniGitHub.Infrastructure" or "MiniGitHub.Api" || r.StartsWith("Microsoft.EntityFrameworkCore") || r.StartsWith("Microsoft.AspNetCore"));
    }
}
