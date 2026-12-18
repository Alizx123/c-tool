using System.Text.RegularExpressions;

namespace CTool.Core;

/// <summary>Reads CHANGELOG.md (embedded in the app) to show what's new after an update.</summary>
public static class Changelog
{
    public record Entry(Version Version, List<string> Lines);

    public static string Embedded()
    {
        using var s = typeof(Changelog).Assembly.GetManifestResourceStream("CHANGELOG.md");
        return s == null ? "" : new StreamReader(s).ReadToEnd();
    }

    /// <summary>The entries newer than `after` and up to `upTo`, newest first, in one language.</summary>
    public static List<Entry> Between(string text, Version after, Version upTo, bool english)
    {
        var list = new List<Entry>();
        foreach (Match m in Regex.Matches(text, @"^## (\d+\.\d+\.\d+)\s*$(.*?)(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline))
        {
            var v = Version.Parse(m.Groups[1].Value);
            if (v <= after || v > upTo) continue;
            var body = m.Groups[2].Value;
            var lang = Regex.Match(body, english ? @"\*\*English\*\*(.*?)(?=\*\*|\z)" : @"\*\*العربي\*\*(.*?)(?=\*\*|\z)", RegexOptions.Singleline);
            var lines = (lang.Success ? lang.Groups[1].Value : body).Split('\n')
                .Select(l => l.Trim()).Where(l => l.StartsWith("- ")).Select(l => l[2..]).ToList();
            if (lines.Count > 0) list.Add(new Entry(v, lines));
        }
        return list.OrderByDescending(e => e.Version).ToList();
    }
}
