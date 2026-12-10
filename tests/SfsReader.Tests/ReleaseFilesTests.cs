using System.Text.RegularExpressions;

namespace SfsReader.Tests;

/// <summary>The docs and the release job agree: the zip carries every file the README and AGENTS.md link to, and no doc
/// (the CHANGELOG becomes the release notes) holds a raw bidi control character. Reads copies of the repo files that the
/// test project puts in its output folder under repo/.</summary>
public class ReleaseFilesTests
{
    static string Repo(string name) => Path.Combine(AppContext.BaseDirectory, "repo", name);

    // The docs the release job copies into the zip: the `cp README.md ... "stage/$top/"` line of ci.yml.
    static HashSet<string> ZipDocs()
    {
        var line = File.ReadAllLines(Repo("ci.yml")).Select(l => l.Trim())
            .Single(l => l.StartsWith("cp README.md ", StringComparison.Ordinal) && l.EndsWith("\"stage/$top/\"", StringComparison.Ordinal));
        return line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).SkipLast(1).ToHashSet(StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("AGENTS.md")]
    public void Every_doc_a_shipped_doc_links_to_is_in_the_zip(string doc)
    {
        var shipped = ZipDocs();
        Assert.Contains(doc, shipped);
        Assert.Contains("LICENSE", shipped);
        // Relative links to a file in the repo's top folder, such as [PRIVACY.md](PRIVACY.md).
        var linked = Regex.Matches(File.ReadAllText(Repo(doc)), @"\]\(([A-Za-z0-9_-]+\.md)(#[^)]*)?\)")
            .Select(m => m.Groups[1].Value).Distinct();
        foreach (var name in linked) Assert.True(shipped.Contains(name), $"{doc} links to {name}, which the release zip leaves out");
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("AGENTS.md")]
    [InlineData("CHANGELOG.md")]
    [InlineData("FORMAT.md")]
    [InlineData("PRIVACY.md")]
    public void No_doc_holds_a_raw_bidi_control(string doc) => NoRawBidi(Repo(doc), doc);

    // The C# files too: a raw bidi mark in source shows the line in a misleading order (and GitHub warns about it), so
    // the code writes them as escapes or numbers, like the ones below.
    [Fact]
    public void No_source_file_holds_a_raw_bidi_control()
    {
        var files = Directory.GetFiles(Repo("src"), "*.cs");
        Assert.Contains(files, f => Path.GetFileName(f) == "Program.cs");
        Assert.Contains(files, f => Path.GetFileName(f) == nameof(ReleaseFilesTests) + ".cs");
        foreach (var f in files) NoRawBidi(f, Path.GetFileName(f));
    }

    static void NoRawBidi(string path, string label)
    {
        var lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
            foreach (char c in lines[i])
                Assert.False(c is >= (char)0x202A and <= (char)0x202E or >= (char)0x2066 and <= (char)0x2069 or (char)0x200E or (char)0x200F,
                    $"{label} line {i + 1} holds a raw U+{(int)c:X4}; write it as the text \\u{(int)c:x4}");
    }
}
