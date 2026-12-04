using System.Text;
using MixonTweaks.Core.Engine;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class DocsTests
{
    private const string Start = "<!-- TWEAK-TABLE-START -->";
    private const string End = "<!-- TWEAK-TABLE-END -->";

    /// <summary>Keeps docs/TWEAKS.md in sync with the catalog. Rewrites the table and fails once when it changed.</summary>
    [Fact]
    public void TweaksMarkdownIsUpToDate()
    {
        var file = FindDocs();
        // Git may check the file out with CRLF line endings on Windows; compare the content only.
        var text = File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal);
        var start = text.IndexOf(Start, StringComparison.Ordinal);
        var end = text.IndexOf(End, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "Table markers are missing in docs/TWEAKS.md");

        var table = BuildTable(TweakCatalog.All);
        var updated = text[..(start + Start.Length)] + "\n" + table + text[end..];
        if (updated != text)
        {
            File.WriteAllText(file, updated, new UTF8Encoding(false));
            Assert.Fail("docs/TWEAKS.md was out of date and has been regenerated. Run the tests again. " + FirstDifference(text, updated));
        }
    }

    public static string BuildTable(IReadOnlyList<TweakDefinition> catalog)
    {
        var sb = new StringBuilder();
        sb.Append("Total: ").Append(catalog.Count).Append(" tweaks.\n\n");
        foreach (var category in Enum.GetValues<TweakCategory>())
        {
            var tweaks = catalog.Where(t => t.Category == category).ToList();
            if (tweaks.Count == 0)
            {
                continue;
            }

            sb.Append("### ").Append(CategoryInfo.Title(category)).Append(" (").Append(tweaks.Count).Append(")\n\n");
            sb.Append("| Id | Name | Risk | Changes | Revert | Windows |\n|---|---|---|---|---|---|\n");
            foreach (var t in tweaks)
            {
                var changes = string.Join("<br>", t.Actions.Select(a => Escape(a.Describe())));
                var revert = string.Join("<br>", t.Actions.Select(a => Escape(a.DescribeRevert())).Distinct());
                sb.Append("| `").Append(t.Id).Append("` | ").Append(Escape(t.Name)).Append(" | ").Append(t.Risk)
                    .Append(" | ").Append(changes).Append(" | ").Append(revert).Append(" | ").Append(Escape(t.CompatibilityText)).Append(" |\n");
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    private static string FirstDifference(string expected, string actual)
    {
        var a = expected.Split('\n');
        var b = actual.Split('\n');
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var left = i < a.Length ? a[i] : "<end of file>";
            var right = i < b.Length ? b[i] : "<end of file>";
            if (left != right)
            {
                return $"First difference at line {i + 1}. File: \"{left}\" Generated: \"{right}\"";
            }
        }

        return "The files differ only in length.";
    }

    private static string Escape(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    private static string FindDocs()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "TWEAKS.md");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("docs/TWEAKS.md not found above the test output folder.");
    }
}
