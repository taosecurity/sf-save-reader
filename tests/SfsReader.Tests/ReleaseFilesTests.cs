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

    // README's "JSON output" section names the top-level data key of every command's --json output.
    [Theory]
    [InlineData("save")]       // dump --json
    [InlineData("body")]       // dump --json
    [InlineData("records")]    // records --json
    [InlineData("quests")]     // quests --json
    [InlineData("positions")]  // positions --json
    public void The_readme_names_each_json_data_key(string key)
    {
        string text = File.ReadAllText(Repo("README.md"));
        int start = text.IndexOf("## JSON output", StringComparison.Ordinal);
        Assert.True(start >= 0, "README has no JSON output section");
        int end = text.IndexOf("\n## ", start + 3, StringComparison.Ordinal);
        string section = end < 0 ? text[start..] : text[start..end];
        Assert.Contains($"`{key}`", section);
    }

    // --redact writes (redacted) in the output but (save) in error lines and the log; the docs name both.
    [Theory]
    [InlineData("README.md")]
    [InlineData("PRIVACY.md")]
    public void The_redact_docs_name_both_placeholders(string doc)
    {
        // Paragraphs (split at blank lines), since PRIVACY.md wraps its lines.
        var paragraphs = File.ReadAllText(Repo(doc)).Replace("\r\n", "\n").Split("\n\n")
            .Where(p => p.Contains("`--redact` replaces", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(paragraphs);
        foreach (var p in paragraphs)
        {
            Assert.Contains("`(redacted)`", p);
            Assert.Contains("`(save)`", p);
        }
    }

    // --placed reads the plugin that made the reference, never a later override, so a line that says it
    // shows what happens after a mod moved something also says that it doesn't read overrides.
    [Theory]
    [InlineData("README.md")]
    [InlineData("CHANGELOG.md")]
    public void The_placed_docs_say_overrides_are_not_read(string doc)
    {
        var lines = File.ReadAllLines(Repo(doc))
            .Where(l => l.Contains("--placed", StringComparison.Ordinal) && l.Contains("mod moved", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lines);
        foreach (var l in lines) Assert.Contains("override", l);
    }

    // `positions` also ends with exit code 1 when a position record doesn't decode (code review round 8).
    [Theory]
    [InlineData("README.md", "1 = done with warnings")]
    [InlineData("AGENTS.md", "| 1 | Done, with warnings")]
    public void Exit_code_1_names_position_records(string doc, string start)
    {
        var line = File.ReadAllLines(Repo(doc)).Single(l => l.Contains(start, StringComparison.Ordinal));
        Assert.Contains("quest or position records didn't decode", line);
    }

    // GameData.FindFile takes the exact spelling without listing the folder, and only GameData.Listing warns, so a
    // case twin (file or Strings folder) may get no warning: the docs mustn't promise one.
    [Theory]
    [InlineData("repo", "README.md")]
    [InlineData("shared", "ADOPTION.json")]
    public void The_case_twin_limit_promises_no_warning(string folder, string doc)
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, folder, doc))
            .Where(l => l.Contains("differ only in letter case", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lines);
        foreach (var l in lines)
        {
            Assert.Contains("the exact spelling", l);
            Assert.Contains("may not warn", l);
            Assert.DoesNotContain("get a warning", l);
            Assert.DoesNotContain("without a warning", l);
        }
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
