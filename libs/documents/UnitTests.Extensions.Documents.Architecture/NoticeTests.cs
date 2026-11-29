using System.IO;
using System.Text.RegularExpressions;

namespace UnitTests.Extensions.Documents.Architecture;

/// <summary>
/// NOTICE.md says that the third-party source files the code follows are listed in it. A source file of another project
/// is cited in the code by its file name (<c>fragmentation_utils.cc</c>, <c>SkGlyph.cpp</c>, <c>hb-buffer.h</c>,
/// <c>metrics.rs</c>), so every such name in a shipped source must be in NOTICE.md as a name of its own.
/// </summary>
public partial class NoticeTests
{
    /// <summary>A file name with the extension of a C, C++ or Rust source or header.</summary>
    [GeneratedRegex(@"\b[A-Za-z][\w-]*\.(cc|cpp|hh|h|rs|c)\b")]
    private static partial Regex CitedSourceFile();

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

    private static IReadOnlyList<string> CitedFiles() =>
        [.. ShippedSources()
            .SelectMany(path => CitedSourceFile().Matches(File.ReadAllText(path)).Select(match => match.Value))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    [Fact]
    public void The_search_finds_the_cited_files()
    {
        // Pins the search itself: names from a Chromium, a Skia, a HarfBuzz and a Fontations citation.
        CitedFiles().Should().Contain(["fragmentation_utils.cc", "SkGlyph.cpp", "hb-buffer.h", "metrics.rs"]);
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
