using System.IO;
using System.Text.RegularExpressions;

namespace UnitTests.Extensions.Documents.Architecture;

/// <summary>
/// NOTICE.md says that the third-party source files the code follows are listed in it. A source file of another project
/// is cited in the code by its file name (<c>fragmentation_utils.cc</c>, <c>SkGlyph.cpp</c>, <c>hb-buffer.h</c>,
/// <c>metrics.rs</c>, <c>css_value_keywords.json5</c>), so every such name in a comment of a shipped source must be in
/// NOTICE.md as a name of its own, whatever its extension, unless it names a file of the family itself or stands in an
/// example.
/// </summary>
public partial class NoticeTests
{
    /// <summary>A file name: a name, a dot and a lower-case extension, not followed by more of a name, a dot or a slash
    /// (so <c>www.w3.org</c> and <c>e.g.</c> are not one).</summary>
    [GeneratedRegex(@"\b[A-Za-z][\w-]*\.[a-z][a-z0-9]{0,5}\b(?![.\w/-])")]
    private static partial Regex CitedFile();

    /// <summary>The names in comments that are not a file the code follows, each with what it is.</summary>
    private static readonly Dictionary<string, string> NotFollowed = new(StringComparer.Ordinal)
    {
        ["a.css"] = "a style sheet in an example of @import",
        ["b.css"] = "a style sheet in an example of @import",
        ["other.html"] = "a page in an example of a relative link",
        ["x.png"] = "an image in an example of a URL",
        ["file.txt"] = "a path in an example of line breaking",
        ["timesheet.xml"] = "an attachment's name in an example",
        ["example.com"] = "a host name",
        ["EXAMPLE.com"] = "a host name",
        ["ibmxhtml1-transitional.dtd"] = "part of a document type's system identifier the HTML Standard names",
    };

    /// <summary>The names of the family's own files: its sources (any <c>.cs</c>, also a part such as <c>Fonts.cs</c> of
    /// <c>PropertyRegistry.Fonts.cs</c>) and every file under its folder, the documents, tools and data included.</summary>
    private static HashSet<string> OwnFileNames()
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.GetFiles(ProjectRulesTests.FamilyRoot(), "*", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
                && !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToHashSet(StringComparer.Ordinal)!;
    }

    /// <summary>The comments of a source: the text after <c>//</c> on each line of C#, and the whole of a style sheet
    /// (it holds names only in its comments).</summary>
    private static IEnumerable<string> Comments(string path) =>
        path.EndsWith(".css", StringComparison.Ordinal)
            ? [File.ReadAllText(path)]
            : File.ReadLines(path).Select(line => line.IndexOf("//", StringComparison.Ordinal) is var at and >= 0 ? line[at..] : "");

    /// <summary>The sources that ship: every library of the family and the files they share (<c>Shared/</c>), not the
    /// tests, the test support, the samples or the tools.</summary>
    private static IEnumerable<string> ShippedSources()
    {
        var root = ProjectRulesTests.FamilyRoot();
        var folders = Directory.GetDirectories(root, "Ave.Extensions.Documents*")
            .Where(folder => Path.GetFileName(folder) != "Ave.Extensions.Documents.TestSupport")
            .Append(Path.Combine(root, "Shared"));
        var separator = Path.DirectorySeparatorChar;
        return folders
            .SelectMany(folder => Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal) || path.EndsWith(".css", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
                && !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> CitedFiles()
    {
        var own = OwnFileNames();
        return [.. ShippedSources()
            .SelectMany(Comments)
            .SelectMany(comment => CitedFile().Matches(comment).Select(match => match.Value))
            .Where(name => !name.EndsWith(".cs", StringComparison.Ordinal) && !own.Contains(name) && !NotFollowed.ContainsKey(name))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void The_search_finds_the_cited_files()
    {
        // Pins the search itself: names from a Chromium, a Skia, a HarfBuzz and a Fontations citation, a Chromium data file
        // and a Unicode data file.
        CitedFiles().Should().Contain(["fragmentation_utils.cc", "SkGlyph.cpp", "hb-buffer.h", "metrics.rs", "css_value_keywords.json5", "SpecialCasing.txt"]);
    }

    [Fact]
    public void Every_third_party_source_file_the_code_cites_is_listed_in_the_notice()
    {
        var notice = File.ReadAllText(Path.Combine(ProjectRulesTests.FamilyRoot(), "NOTICE.md"));

        var missing = CitedFiles()
            .Where(name => !Regex.IsMatch(notice, $@"(^|[\s`/(]){Regex.Escape(name)}\b", RegexOptions.Multiline))
            .ToList();

        string.Join(", ", missing).Should().BeEmpty("NOTICE.md lists every third-party source file the code follows, with its project and licence");
    }
}
