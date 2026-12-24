namespace SfsReader;

/// <summary>Checks a file name the user gives for writing (<c>--log</c>, <c>extract</c>'s output) before anything is
/// opened, so a typo can't replace a save, a plugin or another game or mod file.</summary>
public static class OutPath
{
    /// <summary>Game and mod file extensions a log or an extracted copy is never written to.</summary>
    public static readonly string[] ModFileExtensions =
        [".sfs", ".esm", ".esp", ".esl", ".ba2", ".zip", ".7z", ".rar", ".strings", ".dlstrings", ".ilstrings", ".pex", ".psc", ".dll", ".exe", ".ini"];

    /// <summary>File names (not extensions) a log or an extracted copy is never written to: the game's load order list.</summary>
    public static readonly string[] ModFileNames = ["Plugins.txt"];

    /// <summary>Why a file with this name is a game or mod file, or null.</summary>
    static string? GameFile(string name)
    {
        string ext = Path.GetExtension(name);
        if (ModFileExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) return $"it ends in {ext}, a game or mod file";
        if (ModFileNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return $"{name} is a game file";
        return null;
    }

    /// <summary>Why <paramref name="path"/> must not be written, or null when it may be. <paramref name="inputs"/>
    /// are the files the command reads.</summary>
    public static string? Problem(string path, IEnumerable<string> inputs)
    {
        if (string.IsNullOrWhiteSpace(path)) return "the name is empty";
        path = StripLongPrefix(path);
        string name = Path.GetFileName(path);
        if (name.Length == 0) return "it names a folder";
        if (name.EndsWith('.') || name.EndsWith(' ')) return "the name ends in a dot or a space (Windows drops them, so it could name another file)";
        if (HasColon(path)) return "the name holds a colon (on Windows that writes a hidden stream into another file)";
        if (GameFile(name) is string bad) return bad;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return "it isn't a valid path"; }
        if (Directory.Exists(full)) return "it is a folder";
        string target = LinkTarget(full);
        // A link named like a log that points at a game or mod file would write through to it.
        if (target != full && GameFile(Path.GetFileName(target)) != null) return "it is a link to a game or mod file";
        foreach (var input in inputs)
        {
            string inFull;
            try { inFull = Path.GetFullPath(input); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            if (Same(full, inFull) || Same(target, LinkTarget(inFull))) return "the same file is given as input";
        }
        try
        {
            if (File.Exists(full))
            {
                using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var m = new byte[4];
                if (fs.ReadAtLeast(m, 4, throwOnEndOfStream: false) == 4 && m.AsSpan().SequenceEqual("BCPS"u8)) return "the file is a Starfield save";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    // Refused on every system, so one output name means the same thing everywhere (the shared out-paths test set).
    static bool HasColon(string path) => path.IndexOf(':', Path.IsPathRooted(path) && path.Length > 1 && path[1] == ':' ? 2 : 0) >= 0;

    /// <summary>The folder's path without separators at its end, as .NET's messages name it.</summary>
    public static string Folder(string path)
    {
        while (Path.TrimEndingDirectorySeparator(path) is var shorter && shorter != path) path = shorter;
        return path;
    }

    /// <summary>Why files must not be written into the folder <paramref name="path"/> names, or null when they may be. The
    /// folder doesn't have to be there yet.</summary>
    public static string? FolderProblem(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "the name is empty";
        path = StripLongPrefix(Folder(path));
        // cmd.exe reads \" at the end of "D:\My Ships\" as a quote inside the name, which then holds the next options too.
        if (OperatingSystem.IsWindows() && path.Contains('"')) return "the name holds a quotation mark (leave out the backslash before the closing one)";
        if (HasColon(path)) return "the name holds a colon (on Windows that writes a hidden stream into another file)";
        if (File.Exists(path)) return "it is a file, not a folder";
        string name = Path.GetFileName(path);
        if (name is not ("." or "..") && (name.EndsWith('.') || name.EndsWith(' '))) return "the name ends in a dot or a space (Windows drops them)";
        return Directory.Exists(path) ? null : GameFile(name);
    }

    /// <summary>On Windows, a long-path prefix on a drive or UNC path (\\?\C:\x, \\?\UNC\server\share\x) names the same
    /// file as without it. Other \\?\ forms (a volume GUID) are left whole, as Path.GetFullPath keeps them.</summary>
    static string StripLongPrefix(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path[8..];
        if (path.Length >= 7 && path.StartsWith(@"\\?\", StringComparison.Ordinal) && char.IsAsciiLetter(path[4]) && path[5] == ':' && path[6] == '\\')
            return path[4..];
        return path;
    }

    /// <summary>Whether two full paths name the same file or folder: a trailing separator, mixed slashes, the long-path
    /// prefix and (on Windows) letter case don't matter.</summary>
    public static bool Same(string a, string b) =>
        string.Equals(Normal(a), Normal(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    static string Normal(string p)
    {
        if (OperatingSystem.IsWindows())
        {
            p = p.Replace('/', '\\');
            p = StripLongPrefix(p);
        }
        try { p = Path.GetFullPath(p); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        string root = Path.GetPathRoot(p) ?? "";
        return p.Length > root.Length ? p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : p;
    }

    /// <summary>The final target of a symbolic link, or the path itself.</summary>
    static string LinkTarget(string full)
    {
        try { return File.ResolveLinkTarget(full, returnFinalTarget: true)?.FullName ?? full; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return full; }
    }
}
