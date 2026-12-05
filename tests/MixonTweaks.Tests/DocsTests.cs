using System.Text;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class DocsTests
{
    private const string Start = "<!-- TWEAK-TABLE-START -->";
    private const string End = "<!-- TWEAK-TABLE-END -->";

    /// <summary>The devices and Windows versions the compatibility table is computed for.</summary>
    private static readonly (string Name, SystemProfile Profile)[] CompatibilityProfiles =
    {
        ("Win10 22H2 Home desktop", new SystemProfile(19045, 5000, "22H2", "Core", false) { PortableChassis = false }),
        ("Win10 22H2 Pro laptop (S3 sleep)", new SystemProfile(19045, 5000, "22H2", "Professional", true) { PortableChassis = true }),
        ("Win11 21H2 Pro desktop", new SystemProfile(22000, 2000, "21H2", "Professional", false) { PortableChassis = false }),
        ("Win11 23H2 Home laptop (Modern Standby)", new SystemProfile(22631, 4000, "23H2", "Core", true) { PortableChassis = true, IsModernStandby = true }),
        ("Win11 24H2 Pro desktop", new SystemProfile(26100, 2000, "24H2", "Professional", false) { PortableChassis = false }),
    };

    /// <summary>Keeps docs/TWEAKS.md in sync with the catalog. Rewrites the table and fails once when it changed.</summary>
    [Fact]
    public void TweaksMarkdownIsUpToDate() => CheckGenerated("TWEAKS.md", BuildTable(TweakCatalog.All));

    /// <summary>Keeps docs/COMPATIBILITY.md in sync with the availability rules of the engine.</summary>
    [Fact]
    public void CompatibilityMarkdownIsUpToDate() => CheckGenerated("COMPATIBILITY.md", BuildCompatibility(TweakCatalog.All));

    private static void CheckGenerated(string name, string table)
    {
        var file = FindDocs(name);
        // Git may check the file out with CRLF line endings on Windows; compare the content only.
        var text = File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal);
        var start = text.IndexOf(Start, StringComparison.Ordinal);
        var end = text.IndexOf(End, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, $"Table markers are missing in docs/{name}");

        var updated = text[..(start + Start.Length)] + "\n" + table + text[end..];
        if (updated != text)
        {
            File.WriteAllText(file, updated, new UTF8Encoding(false));
            Assert.Fail($"docs/{name} was out of date and has been regenerated. Run the tests again. " + FirstDifference(text, updated));
        }
    }

    public static string BuildCompatibility(IReadOnlyList<TweakDefinition> catalog)
    {
        var rigs = CompatibilityProfiles.Select(p => (p.Name, Rig: new TestRig(catalog, p.Profile))).ToList();
        try
        {
            var sb = new StringBuilder();
            sb.Append("| Device | Tweaks offered | Not offered |\n|---|---|---|\n");
            foreach (var (name, rig) in rigs)
            {
                var offered = catalog.Count(t => rig.Engine.AvailabilityProblem(t) is null);
                sb.Append("| ").Append(name).Append(" | ").Append(offered).Append(" | ").Append(catalog.Count - offered).Append(" |\n");
            }

            sb.Append("\nTweaks that are not offered on every device (✔ offered, otherwise the reason shown in the app):\n\n");
            sb.Append("| Id | ").Append(string.Join(" | ", rigs.Select(r => r.Name))).Append(" |\n|---|").Append(string.Concat(rigs.Select(_ => "---|"))).Append('\n');
            foreach (var tweak in catalog)
            {
                var problems = rigs.Select(r => r.Rig.Engine.AvailabilityProblem(tweak)).ToList();
                if (problems.All(p => p is null))
                {
                    continue;
                }

                sb.Append("| `").Append(tweak.Id).Append("` | ").Append(string.Join(" | ", problems.Select(p => p is null ? "✔" : Escape(Short(p))))).Append(" |\n");
            }

            return sb.ToString();
        }
        finally
        {
            foreach (var (_, rig) in rigs)
            {
                rig.Dispose();
            }
        }

        static string Short(string problem)
        {
            var colon = problem.IndexOf(':', StringComparison.Ordinal);
            return colon > 0 ? problem[..colon] : problem;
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
            sb.Append("| Id | Name | Effect | Risk | Changes | Revert | Windows |\n|---|---|---|---|---|---|---|\n");
            foreach (var t in tweaks)
            {
                var changes = string.Join("<br>", t.Actions.Select(a => Escape(a.Describe())));
                var revert = string.Join("<br>", t.Actions.Select(a => Escape(a.DescribeRevert())).Distinct());
                var effect = t.EffectNote is null ? "–" : t.Effectiveness.ToString();
                var risk = t.LaptopRisk is { } laptop && laptop > t.Risk ? $"{t.Risk} (laptops: {laptop})" : t.Risk.ToString();
                sb.Append("| `").Append(t.Id).Append("` | ").Append(Escape(t.Name)).Append(" | ").Append(effect).Append(" | ").Append(risk)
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

    private static string FindDocs(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"docs/{name} not found above the test output folder.");
    }
}
