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
    [InlineData("modded")]     // dump --json
    [InlineData("body")]       // dump --json
    [InlineData("records")]    // records --json
    [InlineData("quests")]     // quests --json
    [InlineData("positions")]  // positions --json
    [InlineData("size")]       // size --json
    [InlineData("ships")]      // ships --json
    [InlineData("ship")]       // ship --json
    [InlineData("outposts")]   // outposts --json
    [InlineData("items")]      // items --json
    public void The_readme_names_each_json_data_key(string key)
    {
        string text = File.ReadAllText(Repo("README.md"));
        int start = text.IndexOf("## JSON output", StringComparison.Ordinal);
        Assert.True(start >= 0, "README has no JSON output section");
        int end = text.IndexOf("\n## ", start + 3, StringComparison.Ordinal);
        string section = end < 0 ? text[start..] : text[start..end];
        Assert.Contains($"`{key}`", section);
    }

    // Each command of the usage text has its row in the README's command table and its use in AGENTS.md.
    [Theory]
    [InlineData("ships")]
    [InlineData("ship")]
    [InlineData("ship-files")]
    public void The_docs_show_each_ship_command(string command)
    {
        Assert.Contains(File.ReadAllLines(Repo("README.md")), l => l.StartsWith($"| `{command} <save>", StringComparison.Ordinal));
        Assert.Contains($"sf-save-reader {command} \"<save.sfs>\"", File.ReadAllText(Repo("AGENTS.md")));
    }

    // The README's table of a ship file's fields names every field the writer writes at the top, and each field of a
    // part and of a decoration.
    [Fact]
    public void The_readme_names_each_ship_file_field()
    {
        var part = new ShipPart(0, new FormRef { FormId = 0x710, Plugin = "Starfield.esm", LocalId = 0x710 }, [0, 0, 0], [0, 0, 0], 0, new float[9]);
        var thing = new ShipObject(part.Form, part.Form, new RefPosition(part.Form, 0, 0, 0, 0, null, null, null), 1, true, false);
        var ship = new CustomShip(part.Form, part.Form, [null, null, null], [part], "Made Up");
        using var file = System.Text.Json.JsonDocument.Parse(ShipFile.Text(ship, [thing], "1.0", "test", null));
        var root = file.RootElement;
        var names = root.EnumerateObject().Concat(root.GetProperty("parts")[0].EnumerateObject())
            .Concat(root.GetProperty("decorations")[0].EnumerateObject()).Select(p => p.Name).Distinct();
        string text = File.ReadAllText(Repo("README.md"));
        int start = text.IndexOf("#### What a ship file holds", StringComparison.Ordinal);
        Assert.True(start >= 0, "README has no ship file section");
        string section = text[start..text.IndexOf("\n### ", start, StringComparison.Ordinal)];
        foreach (var name in names) Assert.Contains($"`{name}`", section);
    }

    // AGENTS.md tells an assistant which version the install check prints, so it moves with the project's version.
    [Fact]
    public void The_agents_doc_expects_this_version()
    {
        string version = typeof(SaveFile).Assembly.GetName().Version!.ToString(3);
        Assert.Contains($"Expected output: `sf-save-reader {version}`", File.ReadAllText(Repo("AGENTS.md")));
    }

    // bash -e ignores a failing command that isn't the last of an && list, so two tests may not share a line.
    [Fact]
    public void No_ci_line_joins_two_tests_with_and()
    {
        Assert.DoesNotContain(File.ReadAllLines(Repo("ci.yml")), l => l.Contains("] && [") && !l.TrimStart().StartsWith("if "));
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

    // --placed shows where the winning override of the load order puts the reference, so a line that says it
    // shows what happens after a mod moved something also mentions overrides.
    [Theory]
    [InlineData("README.md")]
    [InlineData("CHANGELOG.md")]
    public void The_placed_docs_mention_overrides(string doc)
    {
        var lines = File.ReadAllLines(Repo(doc))
            .Where(l => l.Contains("--placed", StringComparison.Ordinal) && l.Contains("mod moved", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lines);
        foreach (var l in lines) Assert.Contains("override", l);
    }

    // A Steam library is searched in two cases, and it can be on a network drive nobody named: the privacy lines give both.
    [Theory]
    [InlineData("README.md")]
    [InlineData("AGENTS.md")]
    public void The_privacy_lines_name_both_searches_of_the_steam_libraries(string doc)
    {
        var line = File.ReadAllLines(Repo(doc)).Single(l => l.Contains("or a Steam library (with", StringComparison.Ordinal));
        Assert.Contains("(with `--data auto`, or with the Documents folder as `--data` when a master is missing", line);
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

    // Exit code 3 doesn't cover every full disk, and its message doesn't always name a file (code review of 0.7.2, round 1).
    // LeftoverTests runs these cases.
    [Theory]
    [InlineData("README.md", "Exit codes: 0 = done")]
    [InlineData("AGENTS.md", "| 3 | Error:")]
    public void Exit_code_3_names_the_full_disk_cases_it_does_not_cover(string doc, string start)
    {
        var line = File.ReadAllLines(Repo(doc)).Single(l => l.StartsWith(start, StringComparison.Ordinal));
        Assert.Contains("a command whose error messages or `--log` file are on the full disk too, end with an unhandled error", line);
        if (doc == "AGENTS.md") Assert.Contains("The `error:` line names the file (for the screen output it names none)", line);
    }

    // One rule for a case twin (file or Strings folder) that the run looks up: the exact spelling, else the first in
    // sorted order, with a warning that names the one read. The docs say so.
    [Theory]
    [InlineData("repo", "README.md")]
    [InlineData("shared", "ADOPTION.json")]
    public void The_case_twin_limit_promises_a_warning_that_names_the_file_read(string folder, string doc)
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, folder, doc))
            .Where(l => l.Contains("differ only in letter case", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lines);
        foreach (var l in lines)
        {
            Assert.Contains("the exact spelling", l);
            Assert.Contains("warns", l);
            Assert.Contains("names the one", l);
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
