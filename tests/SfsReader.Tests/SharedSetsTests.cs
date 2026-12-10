// The PMT shared test sets (out-paths, damaged-plugins, terminal-text, paths-and-programs), read from tests/shared as
// the house DESIGN.md says: one theory row per case id, so a failure names the case. Every case that runs the tool
// runs the built sf-save-reader as a child process (ToolRunner). A case listed in tests/shared/ADOPTION.json under
// known_limits still gets the never-crash checks; only its expected answer is skipped, and the reason is printed
// (the same line is in the README's Limits). A case under not_applicable can't arise in this tool.
using System.Diagnostics;
using System.Text.Json;

namespace SfsReader.Tests;

public sealed class SharedSetsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static string Shared(params string[] parts) => Path.Combine([AppContext.BaseDirectory, "shared", .. parts]);
    static JsonElement Load(params string[] parts) => JsonDocument.Parse(File.ReadAllText(Shared(parts))).RootElement;
    static JsonElement Adoption => Load("ADOPTION.json");
    static string? KnownLimit(string id) => Adoption.GetProperty("known_limits").TryGetProperty(id, out var v) ? v.GetString() : null;
    static string? NotApplicable(string id) => Adoption.GetProperty("not_applicable").TryGetProperty(id, out var v) ? v.GetString() : null;
    static int[] Codes(string kind) => Adoption.GetProperty("exit_codes").GetProperty(kind).EnumerateArray().Select(e => e.GetInt32()).ToArray();

    static JsonElement Case(JsonElement list, string key, string id) =>
        list.EnumerateArray().First(c => c.GetProperty(key).GetString() == id);
    static bool Has(JsonElement c, string name, string value) => c.TryGetProperty(name, out var v) && v.GetString() == value;

    public static IEnumerable<object[]> OutPathRuns() =>
        Load("out-paths.json").GetProperty("cases").EnumerateArray()
            .SelectMany(c => new[] { "--log", "extract" }.Select(w => new object[] { c.GetProperty("id").GetString()!, w }));
    public static IEnumerable<object[]> PluginFiles() =>
        Load("damaged-plugins", "manifest.json").GetProperty("files").EnumerateArray().Select(f => new object[] { f.GetProperty("file").GetString()! });
    public static IEnumerable<object[]> TextIds() =>
        Load("terminal-text.json").GetProperty("cases").EnumerateArray().Select(c => new object[] { c.GetProperty("id").GetString()! });
    public static IEnumerable<object[]> SpellingIds() =>
        Load("paths-and-programs.json").GetProperty("spellings").EnumerateArray().Select(c => new object[] { c.GetProperty("id").GetString()! });

    /// <summary>Never a crash: an exit code the tool documents, and no .NET exception text.</summary>
    static void NoCrash(int code, string text)
    {
        Assert.InRange(code, 0, 3);
        Assert.DoesNotContain("Unhandled exception", text);
        Assert.DoesNotContain("   at SfsReader", text);
        Assert.DoesNotContain("Stack overflow", text);
    }

    /// <summary>No raw control, format or separator character in the output, apart from its own line ends.</summary>
    static void NoRaw(string text)
    {
        var bad = text.Replace("\r\n", "\n").Replace("\n", "").FirstOrDefault(SafeText.IsRaw);
        Assert.True(bad == default(char), $"raw U+{(int)bad:X4} in the output");
    }

    /// <summary>Every file below the folder with its bytes, to prove a refused run wrote nothing.</summary>
    static Dictionary<string, string> Snapshot(string dir) =>
        Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories).ToDictionary(
            p => p, p => Directory.Exists(p) ? "(folder)" : Convert.ToHexString(File.ReadAllBytes(p)));

    static string Temp() => Directory.CreateTempSubdirectory("sfsreader-shared-").FullName;

    [Fact]
    public void The_sets_are_there()
    {
        Assert.Equal("sf-save-reader", Adoption.GetProperty("tool").GetString());
        Assert.Equal(32, OutPathRuns().Count());   // 16 cases, for --log and for extract
        Assert.Equal(19, PluginFiles().Count());
        Assert.Equal(25, TextIds().Count());
        Assert.Equal(14, SpellingIds().Count());
    }

    // ---------- set 1: output paths (--log and extract's output file) ----------

    static bool MakeHardLink(string from, string to)
    {
        var psi = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "mklink", "/H", from, to } }
            : new ProcessStartInfo("ln") { ArgumentList = { to, from } };
        psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
        return p.ExitCode == 0;
    }

    [Theory]
    [MemberData(nameof(OutPathRuns))]
    public void Out_path_case(string id, string writer)
    {
        var c = Case(Load("out-paths.json").GetProperty("cases"), "id", id);
        if (NotApplicable(id) is string na) { output.WriteLine($"not applicable: {na}"); return; }
        if ((Has(c, "only_if", "windows") || Has(c, "only_if", "case_insensitive_fs")) && !OperatingSystem.IsWindows()) return;

        string t = Temp();
        try
        {
            // The input is a made-up save, written under the case's input name (or save.sfs when it has none).
            string save = Path.Combine(t, c.TryGetProperty("input", out var inp) ? inp.GetString()! : "save.sfs");
            File.Move(ToolRunner.WriteSfs(new FakeSave().Build()), save);
            if (c.TryGetProperty("dirs", out var dirs))
                foreach (var d in dirs.EnumerateArray()) Directory.CreateDirectory(Path.Combine(t, d.GetString()!));
            if (c.TryGetProperty("files", out var files))
                foreach (var f in files.EnumerateArray())
                    if (Path.Combine(t, f.GetString()!) is var p && p != save) File.WriteAllText(p, "input");
            if (c.TryGetProperty("links", out var links))
                foreach (var l in links.EnumerateArray())
                {
                    string from = Path.Combine(t, l.GetProperty("from").GetString()!), to = Path.Combine(t, l.GetProperty("to").GetString()!);
                    if (l.GetProperty("kind").GetString() == "symlink")
                    {
                        try { File.CreateSymbolicLink(from, to); }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                        { output.WriteLine($"skipped: this system refuses symbolic links here ({e.Message})"); return; }
                    }
                    else if (!MakeHardLink(from, to)) { output.WriteLine("skipped: no hard link here"); return; }
                }

            string outPath = Path.Combine(t, c.GetProperty("out").GetString()!.Replace('/', Path.DirectorySeparatorChar));
            var before = Snapshot(t);
            var (code, stdout, stderr) = writer == "--log"
                ? ToolRunner.Run(output, "dump", save, "--log", outPath)
                : ToolRunner.Run(output, "extract", save, outPath);
            NoCrash(code, stdout + stderr);
            if (c.GetProperty("expect").GetString() == "write")
            {
                Assert.Contains(code, Codes("ok").Concat(Codes("finding")));
                Assert.True(File.Exists(outPath), $"{writer} didn't write {outPath}");
            }
            else
            {
                Assert.Contains(code, Codes("refuse"));
                Assert.Contains(writer, stderr);
                Assert.Equal(before, Snapshot(t));   // nothing written, changed or deleted
            }
        }
        finally { Directory.Delete(t, true); }
    }

    // ---------- set 3: damaged plugins in the --data folder ----------

    [Theory]
    [MemberData(nameof(PluginFiles))]
    public void Damaged_plugin_case(string file)
    {
        var entry = Case(Load("damaged-plugins", "manifest.json").GetProperty("files"), "file", file);
        string? limit = KnownLimit(file);
        string t = Temp(), data = Path.Combine(t, "Data");
        string? save = null;
        try
        {
            // The whole set is the Data folder, with a copy of the plain plugin as Starfield.esm, and a copy named
            // SharedTest-Outside.esm next to (not in) the Data folder, which must never be read.
            Directory.CreateDirectory(data);
            foreach (var f in Directory.GetFiles(Shared("damaged-plugins"), "*.esm")) File.Copy(f, Path.Combine(data, Path.GetFileName(f)));
            File.Copy(Shared("damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(data, "Starfield.esm"));
            File.Copy(Shared("damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(t, "SharedTest-Outside.esm"));

            // A made-up save that lists the plugin and holds one change record for a form in it.
            var record = new Writer().U8(0x02 | 0x08 | 0x20).Ref(0, 1).U32(0x1).Vsval(1).Vsval(4).Ref(0, 1).U32(0).ToArray();
            save = ToolRunner.WriteSfs(new FakeSave
            {
                Full = ["Starfield.esm", file], Light = [], Medium = [], FormIds = [0x01000801], Groups = [(0, 1)], Records = [record],
            }.Build());
            var clock = Stopwatch.StartNew();
            var (code, stdout, stderr) = ToolRunner.Run(output, "records", save, "--data", data, "--verbose");
            Assert.True(clock.Elapsed.TotalSeconds < Load("damaged-plugins", "manifest.json").GetProperty("time_limit_s").GetInt32(), "too slow");
            NoCrash(code, stdout + stderr);
            NoRaw(stdout + stderr);

            var masters = entry.GetProperty("masters");
            var lines = stderr.Replace("\r\n", "\n").Split('\n');
            if (masters.ValueKind == JsonValueKind.Null)
            {
                if (limit != null) { output.WriteLine($"known limit (answer not checked): {limit}"); return; }
                // a header that can't be read: a warning that names the plugin, exit 1 (the finding answer)
                Assert.Equal(1, code);
                Assert.Contains($"warning: {file}: can't read its header", stderr);
                return;
            }
            // The header was read: the log line gives the plugin's kind and its masters by kind.
            string? info = lines.FirstOrDefault(l => l.Contains($"] {file}: ") && l.Contains(" plugin") && l.Contains(", masters "));
            Assert.True(info != null, "no header line in the log");
            var counts = System.Text.RegularExpressions.Regex.Match(info!, @"masters (\d+) full / (\d+) medium / (\d+) light");
            int full = int.Parse(counts.Groups[1].Value), medium = int.Parse(counts.Groups[2].Value), light = int.Parse(counts.Groups[3].Value);
            Assert.Equal(masters.GetArrayLength(), full + medium + light);
            if (entry.TryGetProperty("master_kinds", out var mk))
            {
                var kinds = mk.EnumerateObject().Select(p => p.Value.GetString()).ToList();
                Assert.Equal((kinds.Count(k => k == "full"), kinds.Count(k => k == "medium"), kinds.Count(k => k == "light")), (full, medium, light));
            }
            // Every master that isn't a file in the Data folder is named in a warning (so ..\SharedTest-Outside.esm
            // was not read from the parent folder).
            foreach (var m in masters.EnumerateArray().Select(x => x.GetString()!).Where(m => !File.Exists(Path.Combine(data, m)) || m.Contains('\\')))
                Assert.Contains($"master {SafeText.OneLine(m)} isn't in the Data folder", stderr);

            if (limit != null) { output.WriteLine($"known limit (answer not checked): {limit}"); return; }
            string kind = entry.GetProperty("kind").GetString()!;
            if (kind == "light_or_warn") Assert.True(info!.Contains(": light plugin") || code == 1, "neither light nor a warning");
            else Assert.Contains($": {kind} plugin", info);
            switch (entry.GetProperty("answer").GetString())
            {
                case "read": Assert.Equal(0, code); break;
                case "finding": Assert.Equal(1, code); Assert.Contains($"warning: {SafeText.OneLine(file)}", stderr); break;
                default: Assert.Contains(code, new[] { 0, 1 }); break;   // read_or_finding
            }
        }
        finally
        {
            if (save != null) File.Delete(save);
            Directory.Delete(t, true);
        }
    }

    // ---------- set 4: text that must not reach the terminal raw ----------

    static string Text(JsonElement c) => c.TryGetProperty("repeat", out var rep)
        ? string.Concat(Enumerable.Repeat(rep.GetProperty("text").GetString()!, rep.GetProperty("count").GetInt32()))
        : c.GetProperty("text").GetString()!;

    /// <summary>The helper and the writer that every printed line goes through.</summary>
    [Theory]
    [MemberData(nameof(TextIds))]
    public void Terminal_text_case(string id)
    {
        var set = Load("terminal-text.json");
        var c = Case(set.GetProperty("cases"), "id", id);
        string text = Text(c);
        var rules = c.GetProperty("rules").EnumerateArray().Select(r => r.GetString()).ToHashSet();
        var clock = Stopwatch.StartNew();
        string safe = SafeText.OneLine(text);
        var sw = new StringWriter { NewLine = "\n" };
        using (var w = new SafeText.Writer(sw)) { w.NewLine = "\n"; w.WriteLine(text); w.Write(text); }
        Assert.True(clock.Elapsed.TotalSeconds < set.GetProperty("time_limit_s").GetInt32(), "too slow");

        Assert.Equal(safe + "\n" + safe, sw.ToString());
        if (c.GetProperty("example_safe").ValueKind == JsonValueKind.String) Assert.Equal(c.GetProperty("example_safe").GetString(), safe);
        if (rules.Contains("unchanged") || rules.Contains("unchanged_or_marked_cut")) Assert.Equal(text, safe);
        if (rules.Contains("no_raw")) Assert.DoesNotContain(safe, SafeText.IsRaw);
        if (rules.Contains("one_line")) Assert.True(safe.IndexOfAny(['\n', '\r', '\v', '\f', '\u0085', '\u2028', '\u2029']) < 0);
        if (rules.Contains("visible_kept"))
        {
            int at = 0;
            foreach (char ch in text.Where(ch => !SafeText.IsRaw(ch)))
            {
                at = safe.IndexOf(ch, at);
                Assert.True(at >= 0, $"the visible text isn't kept: {ch}");
                at++;
            }
        }
    }

    /// <summary>The same text as a save's player name and plugin name, printed by `dump`. Only cases whose escaped form
    /// is plain ASCII, because the console's code page decides how other letters reach a redirected output.</summary>
    [Theory]
    [MemberData(nameof(TextIds))]
    public void Terminal_text_in_dump(string id)
    {
        var c = Case(Load("terminal-text.json").GetProperty("cases"), "id", id);
        if (c.TryGetProperty("repeat", out _)) { output.WriteLine("too long for a save string; the helper test covers it"); return; }
        string text = Text(c), safe = SafeText.OneLine(text);
        if (safe.Any(ch => ch > 0x7E)) { output.WriteLine("not plain ASCII; the helper test covers it"); return; }
        string plain = ToolRunner.WriteSfs(new FakeSave().Build());
        string path = ToolRunner.WriteSfs(new FakeSave { Player = text, Full = ["Starfield.esm", text + ".esm"] }.Build());
        try
        {
            var (code, stdout, stderr) = ToolRunner.Run(output, "dump", path);
            NoCrash(code, stdout + stderr);
            NoRaw(stdout + stderr);
            Assert.Contains($"Player          {safe}, level", stdout);
            Assert.Contains($"  full   {safe}.esm", stdout);
            // one line each, as many lines as for a plain save, and no line that starts with the text after a break
            var lines = stdout.Replace("\r\n", "\n").Split('\n');
            Assert.Equal(ToolRunner.Run(output, "dump", plain).Out.Replace("\r\n", "\n").Split('\n').Length, lines.Length);
            Assert.DoesNotContain(lines, l => l.StartsWith("RESULT", StringComparison.Ordinal));
        }
        finally { File.Delete(path); File.Delete(plain); }
    }

    // ---------- set 5: paths and programs ----------

    [Theory]
    [MemberData(nameof(SpellingIds))]
    public void Spelling_case(string id)
    {
        if (NotApplicable(id) is string na) { output.WriteLine($"not applicable: {na}"); return; }
        var c = Case(Load("paths-and-programs.json").GetProperty("spellings"), "id", id);
        string flavor = c.GetProperty("flavor").GetString()!;
        if (flavor == "windows" != OperatingSystem.IsWindows()) return;
        Assert.Equal(c.GetProperty("expect").GetBoolean(), OutPath.Same(c.GetProperty("a").GetString()!, c.GetProperty("b").GetString()!));
    }

    /// <summary>The program lookups and the inside-a-folder spellings can't arise: sf-save-reader starts no program and
    /// empties no folder. Each is listed under not_applicable, so a new case of that kind isn't missed.</summary>
    [Fact]
    public void Lookups_and_inside_cases_are_listed_as_not_applicable()
    {
        var doc = Load("paths-and-programs.json");
        foreach (var c in doc.GetProperty("lookup").EnumerateArray())
            Assert.NotNull(NotApplicable(c.GetProperty("id").GetString()!));
        foreach (var c in doc.GetProperty("spellings").EnumerateArray().Where(c => Has(c, "relation", "inside")))
            Assert.NotNull(NotApplicable(c.GetProperty("id").GetString()!));
        foreach (var id in new[] { "c-case-twin-folders", "u-unc-from-file" })
            output.WriteLine($"{id}: known limit: {KnownLimit(id) ?? throw new Xunit.Sdk.XunitException($"{id} isn't in known_limits")}");
    }

    /// <summary>u-unc-typed: a network folder the user types after --data is used as given (here a share that doesn't
    /// exist, so the error names the folder; nothing refuses it for being a network path).</summary>
    [Fact]
    public void A_network_data_folder_typed_by_the_user_is_used_as_given()
    {
        if (!OperatingSystem.IsWindows()) return;
        var c = Case(Load("paths-and-programs.json").GetProperty("policy"), "id", "u-unc-typed");
        Assert.Equal("use_as_given", c.GetProperty("expect").GetString());
        string share = @"\\localhost\sfsreader-no-such-share\Starfield\Data";
        string path = ToolRunner.WriteSfs(new FakeSave().Build());
        try
        {
            var (code, _, stderr) = ToolRunner.Run(output, "records", path, "--data", share);
            Assert.Equal(3, code);
            Assert.Contains($"error: {share}: the --data folder doesn't exist", stderr);
        }
        finally { File.Delete(path); }
    }
}
