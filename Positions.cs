using System.Buffers.Binary;
using System.Numerics;

namespace SfsReader;

/// <summary>Where a save holds a placed reference or actor (FORMAT.md, "Reference positions").</summary>
/// <param name="Cell">The record's first reference: the cell the reference is in.</param>
/// <param name="Flags">The position block's flags byte: bits 0, 1 and 2 say which angles are stored.</param>
/// <param name="AngleX">Rotation about x in radians, or null when the save doesn't store it (likewise y and z).</param>
public sealed record RefPosition(FormRef Cell, byte Flags, float X, float Y, float Z, float? AngleX, float? AngleY, float? AngleZ)
{
    /// <summary>Bytes the position block takes: the flags byte, x, y, z, and 4 bytes for each stored angle.</summary>
    public int BytesUsed => 13 + 4 * BitOperations.PopCount((uint)Flags & 7);
}

/// <summary>Reads the position block of placed-reference (save type 0) and actor (save type 1) change records.</summary>
public static class Positions
{
    /// <summary>The change flag that says the record holds a position block.</summary>
    public const uint ChangeFlag = 0x02000000;

    /// <summary>Whether the record holds a position block: save type 0 or 1, with change flag 0x02000000 stored.</summary>
    public static bool Applies(ChangeRecord r) =>
        r.FormType is 0 or 1 && r.HasChangeFlags && (r.ChangeFlags & ChangeFlag) != 0;

    /// <summary>Decodes the position block at the start of the record's data.</summary>
    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">The record isn't a position record, or its block doesn't fit or has
    /// flag bits no checked save has.</exception>
    public static RefPosition Decode(byte[] d, ChangeRecord r)
    {
        if (!Applies(r))
            throw new InvalidDataException($"{r.Form}: not a position record (save type {r.FormType}, change flags 0x{r.ChangeFlags:X8})");
        if (r.References.Count < 3)
            throw new InvalidDataException($"{r.Form}: {r.References.Count} reference(s); a position record has at least 3");
        if (r.DataOffset < 0 || r.DataSize < 0 || r.DataOffset + r.DataSize > d.LongLength)
            throw new InvalidDataException($"{r.Form}: its data runs past the end of the save data");
        if (r.DataSize < 13)
            throw new InvalidDataException($"{r.Form}: {r.DataSize} data bytes; a position block needs at least 13");
        long at = r.DataOffset;
        byte flags = d[at];
        if ((flags & 0xE0) != 0)
            throw new InvalidDataException($"{r.Form}: position flags 0x{flags:X2} have bit 5, 6 or 7 set, which this reader doesn't know");
        int need = 13 + 4 * BitOperations.PopCount((uint)flags & 7);
        if (need > r.DataSize)
            throw new InvalidDataException($"{r.Form}: position flags 0x{flags:X2} need {need} bytes, the record has {r.DataSize}");
        long p = at + 1;
        float F() { float v = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(checked((int)p), 4)); p += 4; return v; }
        float x = F(), y = F(), z = F();
        float? ax = (flags & 1) != 0 ? F() : null;
        float? ay = (flags & 2) != 0 ? F() : null;
        float? az = (flags & 4) != 0 ? F() : null;
        return new RefPosition(r.References[0], flags, x, y, z, ax, ay, az);
    }

    /// <summary>Radians to degrees, for output (the Creation Kit shows angles in degrees).</summary>
    public static double Degrees(float radians) => radians * (180.0 / Math.PI);

    /// <summary>Straight-line distance between the saved position and a plugin's placed position.</summary>
    public static double Distance(RefPosition s, Placement p)
    {
        double dx = s.X - p.X, dy = s.Y - p.Y, dz = s.Z - p.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
