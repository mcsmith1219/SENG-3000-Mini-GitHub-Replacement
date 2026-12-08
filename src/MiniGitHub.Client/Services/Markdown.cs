using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace MiniGitHub.Client.Services;

/// <summary>
/// A small, safe Markdown renderer for assignment descriptions: headings, bullet and numbered lists,
/// fenced code, paragraphs, and inline bold, italics, code and http(s) links. All text is HTML-encoded
/// before any markup is added, so a description cannot inject HTML.
/// </summary>
public static partial class Markdown
{
    public static MarkupString Render(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new MarkupString("");
        var html = new StringBuilder();
        var paragraph = new List<string>();
        string? listTag = null;
        StringBuilder? code = null;

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            html.Append("<p>").Append(string.Join("<br />", paragraph.Select(Inline))).Append("</p>");
            paragraph.Clear();
        }
        void CloseList()
        {
            if (listTag is null) return;
            html.Append($"</{listTag}>");
            listTag = null;
        }

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (code is not null)
            {
                if (line.TrimStart().StartsWith("```"))
                {
                    html.Append("<pre class=\"code-block\">").Append(WebUtility.HtmlEncode(code.ToString().TrimEnd('\n'))).Append("</pre>");
                    code = null;
                }
                else
                    code.Append(raw).Append('\n');
                continue;
            }
            if (line.TrimStart().StartsWith("```"))
            {
                FlushParagraph(); CloseList();
                code = new StringBuilder();
                continue;
            }
            if (line.Length == 0)
            {
                FlushParagraph(); CloseList();
                continue;
            }
            var heading = HeadingRegex().Match(line);
            if (heading.Success)
            {
                FlushParagraph(); CloseList();
                var level = Math.Min(heading.Groups[1].Length + 1, 4);
                html.Append($"<h{level}>").Append(Inline(heading.Groups[2].Value)).Append($"</h{level}>");
                continue;
            }
            var bullet = BulletRegex().Match(line);
            var numbered = NumberedRegex().Match(line);
            if (bullet.Success || numbered.Success)
            {
                FlushParagraph();
                var tag = bullet.Success ? "ul" : "ol";
                if (listTag != tag) { CloseList(); html.Append($"<{tag}>"); listTag = tag; }
                html.Append("<li>").Append(Inline((bullet.Success ? bullet : numbered).Groups[1].Value)).Append("</li>");
                continue;
            }
            CloseList();
            paragraph.Add(line.Trim());
        }
        if (code is not null)
            html.Append("<pre class=\"code-block\">").Append(WebUtility.HtmlEncode(code.ToString().TrimEnd('\n'))).Append("</pre>");
        FlushParagraph();
        CloseList();
        return new MarkupString(html.ToString());
    }

    /// <summary>The description as plain text for one-line summaries: Markdown symbols removed.</summary>
    public static string PlainText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var lines = text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !l.TrimStart().StartsWith("```"))
            .Select(l => PlainLineRegex().Replace(l.Trim(), ""))
            .Where(l => l.Length > 0);
        var joined = string.Join(" ", lines);
        joined = LinkRegex().Replace(joined, "$1");
        return joined.Replace("**", "").Replace("`", "").Replace("*", "");
    }

    private static string Inline(string text)
    {
        var encoded = WebUtility.HtmlEncode(text);
        encoded = CodeRegex().Replace(encoded, "<code>$1</code>");
        encoded = BoldRegex().Replace(encoded, "<strong>$1</strong>");
        encoded = ItalicRegex().Replace(encoded, "<em>$1</em>");
        encoded = LinkRegex().Replace(encoded, "<a href=\"$2\" target=\"_blank\" rel=\"noopener noreferrer\">$1</a>");
        return encoded;
    }

    [GeneratedRegex(@"^(#{1,3}\s+|[-*]\s+|\d+[.)]\s+)")] private static partial Regex PlainLineRegex();
    [GeneratedRegex(@"^(#{1,3})\s+(.+)$")] private static partial Regex HeadingRegex();
    [GeneratedRegex(@"^\s*[-*]\s+(.+)$")] private static partial Regex BulletRegex();
    [GeneratedRegex(@"^\s*\d+[.)]\s+(.+)$")] private static partial Regex NumberedRegex();
    [GeneratedRegex(@"`([^`]+)`")] private static partial Regex CodeRegex();
    [GeneratedRegex(@"\*\*(.+?)\*\*")] private static partial Regex BoldRegex();
    [GeneratedRegex(@"(?<![*\w])\*(?!\s)(.+?)(?<!\s)\*(?![*\w])")] private static partial Regex ItalicRegex();
    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^\s)""]+)\)")] private static partial Regex LinkRegex();
}
