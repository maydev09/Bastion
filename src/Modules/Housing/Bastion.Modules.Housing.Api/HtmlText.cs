using System.Net;
using System.Text.RegularExpressions;

namespace Bastion.Modules.Housing.Api;

// A description as the portal gives it, in HTML, made readable as plain text for an LLM: paragraphs and list items on
// their own lines, no tags, no entities.
public static partial class HtmlText
{
    public static string? ConvertToPlainText(string? html)
    {
        if (html is null)
        {
            return null;
        }

        var text = LineBreaks().Replace(html, "\n");
        text = ListItems().Replace(text, "\n- ");
        text = WebUtility.HtmlDecode(Tags().Replace(text, "")).Replace(' ', ' ');
        text = Spaces().Replace(text, " ");
        text = SpacesAroundLineBreaks().Replace(text, "\n");
        return EmptyLines().Replace(text, "\n\n").Trim();
    }

    [GeneratedRegex(@"<br\s*/?>|</p>|</div>|</h\d>|</li>|</ul>|</ol>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItems();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[ \t\r]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@" ?\n ?")]
    private static partial Regex SpacesAroundLineBreaks();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex EmptyLines();
}
