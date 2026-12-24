using System.Reflection;

namespace SfsReader.Tests;

/// <summary>Text shown to users names the tool's real version (from the assembly), never a hard-coded number.
/// Runs the built sf-save-reader on a made-up save.</summary>
public class VersionTextTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static string AssemblyVersion() =>
        typeof(SaveFile).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    [Fact]
    public void The_unsupported_save_fix_names_the_assembly_version()
    {
        // A made-up save version 152, stored in one uncompressed BCPS chunk.
        string path = ToolRunner.WriteSfs(new FakeSave { SaveVersion = 152 }.Build());
        try
        {
            var (code, _, err) = ToolRunner.Run(output, "walk", path);
            string version = AssemblyVersion();
            Assert.Equal(3, code);
            Assert.Contains("isn't supported", err);
            Assert.Contains($"fix: sf-save-reader {version} reads change records", err);
            Assert.Contains($"for save version {string.Join(", ", SaveBody.SupportedSaveVersions)} (seen from Starfield 1.16.236 on) only", err);
            // The same version --version prints.
            var (vcode, vout, _) = ToolRunner.Run(output, "--version");
            Assert.Equal(0, vcode);
            Assert.Contains($"sf-save-reader {version}", vout);
        }
        finally { File.Delete(path); }
    }
}
