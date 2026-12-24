using System.Diagnostics;

namespace SfsReader.Tests;

/// <summary>Runs the built sf-save-reader and writes made-up saves as .sfs files, for the command-line tests.</summary>
static class ToolRunner
{
    // The dotnet host that runs these tests (dotnet test sets DOTNET_HOST_PATH), else the one on PATH.
    public static string DotnetHost() =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? host : "dotnet";

    public static (int Code, string Out, string Err) Run(Xunit.Abstractions.ITestOutputHelper output, params string[] args) =>
        RunAtHome(null, output, args);

    /// <summary>The same with a made-up home folder, which holds the Documents folder on Linux. (On Windows nothing
    /// a test can set moves the Documents folder.) Null = the real one.</summary>
    public static (int Code, string Out, string Err) RunAtHome(string? home, Xunit.Abstractions.ITestOutputHelper output, params string[] args) =>
        RunAtHome(home, null, output, args);

    /// <summary>The same with STARFIELD_DATA set to <paramref name="starfieldData"/> for that run only, when it
    /// isn't null.</summary>
    public static (int Code, string Out, string Err) RunAtHome(string? home, string? starfieldData,
        Xunit.Abstractions.ITestOutputHelper output, params string[] args)
    {
        string dll = Path.Combine(AppContext.BaseDirectory, "sf-save-reader.dll");
        Assert.True(File.Exists(dll), $"{dll} wasn't built next to the tests");
        var psi = new ProcessStartInfo(DotnetHost()) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(dll);
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (home != null)
        {
            psi.Environment["HOME"] = home;
            psi.Environment.Remove("XDG_CONFIG_HOME");      // these two can point Documents elsewhere
            psi.Environment.Remove("XDG_DOCUMENTS_DIR");
            psi.Environment.Remove("STARFIELD_DATA");       // so only a Steam folder in the made-up home is found on Linux
        }
        if (starfieldData != null) psi.Environment["STARFIELD_DATA"] = starfieldData;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000))
        {
            if (!p.HasExited)
            {
                try { p.Kill(entireProcessTree: true); }   // don't leave it running with the test save open
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                Assert.Fail("sf-save-reader didn't finish in 60 seconds");
            }
            p.WaitForExit();   // it exited just after the wait: carry on
        }
        output.WriteLine($"sf-save-reader {string.Join(" ", args)} -> exit {p.ExitCode}\n{stdout.Result}{stderr.Result}");
        return (p.ExitCode, stdout.Result, stderr.Result);
    }

    /// <summary>Runs the tool with its screen output sent to /dev/full (Linux only), which refuses every write.</summary>
    public static (int Code, string Err) RunToFullDisk(Xunit.Abstractions.ITestOutputHelper output, params string[] args) =>
        RunToFullDisk(output, "> /dev/full", args);

    /// <summary>The same with the error messages sent there too.</summary>
    public static int RunAllToFullDisk(Xunit.Abstractions.ITestOutputHelper output, params string[] args) =>
        RunToFullDisk(output, "> /dev/full 2>&1", args).Code;

    static (int Code, string Err) RunToFullDisk(Xunit.Abstractions.ITestOutputHelper output, string redirect, string[] args)
    {
        var psi = new ProcessStartInfo("/bin/sh") { RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-c", $"exec \"$0\" \"$@\" {redirect}", DotnetHost(), Path.Combine(AppContext.BaseDirectory, "sf-save-reader.dll") }.Concat(args))
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000))
        {
            p.Kill(entireProcessTree: true);
            Assert.Fail("sf-save-reader didn't finish in 60 seconds");
        }
        output.WriteLine($"sf-save-reader {string.Join(" ", args)} {redirect} -> exit {p.ExitCode}\n{stderr.Result}");
        return (p.ExitCode, stderr.Result);
    }

    /// <summary>Wraps made-up save data in one uncompressed BCPS chunk and writes it to a new temporary .sfs file.</summary>
    public static string WriteSfs(byte[] inner)
    {
        var file = new Writer();
        file.Ascii("BCPS").U32(1).U64(0x48).U64(0).U64(0x100).U64((ulong)inner.Length).U64(0).U32(0x40000).U32(0).U32(16).U32(0)
            .U32(0).Ascii("ZIP ");
        file.U32((uint)inner.Length);
        file.Bytes(new byte[0x100 - file.Length]);
        file.Bytes(inner);
        file.Bytes(new byte[(16 - file.Length % 16) % 16]); // the game pads the last chunk to the 16-byte alignment
        string path = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.sfs");
        File.WriteAllBytes(path, file.ToArray());
        return path;
    }
}
