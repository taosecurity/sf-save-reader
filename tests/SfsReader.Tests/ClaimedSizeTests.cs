using System.IO.Compression;

namespace SfsReader.Tests;

/// <summary>A container that claims far more save data than its file could hold is refused before the reader makes
/// any array for it (the claimed-size cap, 8 times the file size). Every input is made-up bytes.</summary>
public class ClaimedSizeTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A 100-byte file whose header claims 2 GB of save data in one chunk. Without the cap the reader would
    /// pass every other check (the one-entry chunk table and the first chunk are inside the file) and reserve 2 GB.</summary>
    static byte[] Claims2GB()
    {
        var file = new Writer();
        file.Ascii("BCPS").U32(1).U64(0x48).U64(0).U64(0x50).U64(2_000_000_000).U64(0).U32(0xFFFFFFFF).U32(0).U32(16).U32(0)
            .U32(0).Ascii("ZIP ");
        file.U32(20);
        file.Bytes(new byte[100 - file.Length]);
        return file.ToArray();
    }

    /// <summary>A valid one-chunk container whose save data is <paramref name="ratio"/> times the file size.</summary>
    static (byte[] File, byte[] Inner) Fragment(int ratio)
    {
        const int fileSize = 1000;
        var inner = new byte[fileSize * ratio];
        for (int i = 0; i < inner.Length; i++) inner[i] = (byte)(i % 7);
        var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(inner);
        var file = new Writer();
        file.Ascii("BCPS").U32(1).U64(0x48).U64(0).U64(0x50).U64((ulong)inner.Length).U64(0).U32(0x40000).U32(0).U32(16).U32(0)
            .U32(0).Ascii("ZIP ");
        file.U32((uint)packed.Length);
        file.Bytes(new byte[0x50 - file.Length]);
        file.Bytes(packed.ToArray());
        Assert.True(file.Length <= fileSize, $"the packed fragment is {file.Length} bytes");
        file.Bytes(new byte[fileSize - file.Length]);
        return (file.ToArray(), inner);
    }

    [Fact]
    public void A_100_byte_file_claiming_2_GB_is_refused_without_reserving_the_memory()
    {
        WithFile(Claims2GB(), path =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var e = Assert.Throws<InvalidDataException>(() => SfsContainer.Load(path));
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(used < 1_000_000, $"the refusal allocated {used:N0} bytes");
            Assert.StartsWith("the container claims", e.Message);
            Assert.Contains("2,000,000,000 bytes", e.Message);
            Assert.Contains("100-byte file", e.Message);
            // The ratio is not rounded into the text: a claim of 8.3 times read "8 times ... the limit is 8".
            Assert.Contains("more than 8 times its size", e.Message);
        });
    }

    [Fact]
    public void The_program_refuses_it_with_exit_3_and_an_error_and_a_fix_line()
    {
        WithFile(Claims2GB(), path =>
        {
            var (code, _, err) = ToolRunner.Run(output, "dump", path);
            Assert.Equal(3, code);
            Assert.Contains("error: ", err);
            Assert.Contains("2,000,000,000 bytes", err);
            Assert.Contains("fix: this file is not a Starfield save, or a damaged one", err);
        });
    }

    [Fact]
    public void A_claim_over_8_times_the_file_size_is_refused()
    {
        WithFile(Fragment(9).File, path =>
            Assert.StartsWith("the container claims", Assert.Throws<InvalidDataException>(() => SfsContainer.Load(path)).Message));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(8)]
    public void A_valid_fragment_up_to_8_times_its_size_still_reads(int ratio)
    {
        var (bytes, inner) = Fragment(ratio);
        WithFile(bytes, path => Assert.Equal(inner, SfsContainer.Load(path).Inner));
    }

    static void WithFile(byte[] bytes, Action<string> test)
    {
        string path = Path.Combine(Path.GetTempPath(), $"sfsreader-test-{Guid.NewGuid():N}.sfs");
        try
        {
            File.WriteAllBytes(path, bytes);
            test(path);
        }
        finally { File.Delete(path); }
    }
}
