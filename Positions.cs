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
    /// <summary>The change flags that make the record name two forms before its own; either one means a position block.</summary>
    public const uint MovedFlags = 0x02000008;
    /// <summary>The change flags that make the record name only the cell before its own form; either one means a position block.</summary>
    public const uint PlacedFlags = 0x6;

    /// <summary>Whether the record starts as a created reference that names its base object does. Those always hold a position block.</summary>
    static bool Created(ChangeRecord r) => r.Form.IsCreated && (r.ChangeFlags & BaseObject.NoBaseFlag) == 0;

    /// <summary>Whether the record holds a position block: save type 0 or 1, and created during play with change flag
    /// 0x8000 clear, or with one of <see cref="MovedFlags"/> or <see cref="PlacedFlags"/> set.</summary>
    public static bool Applies(ChangeRecord r) =>
        r.FormType is 0 or 1 && (Created(r) || (r.ChangeFlags & (MovedFlags | PlacedFlags)) != 0);

    /// <summary>Decodes the position block at the start of the record's data.</summary>
    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">The record isn't a position record, or its block doesn't fit or has
    /// flag bits no checked save has.</exception>
    public static RefPosition Decode(byte[] d, ChangeRecord r)
    {
        if (!Applies(r))
            throw new InvalidDataException($"{r.Form}: not a position record (save type {r.FormType}, change flags 0x{r.ChangeFlags:X8})");
        // The references before the record's own form: the cell, and with these flags one more.
        int own = Created(r) || (r.ChangeFlags & MovedFlags) != 0 ? 2 : 1;
        if (r.References.Count <= own)
            throw new InvalidDataException($"{r.Form}: {r.References.Count} reference(s); a position record with change flags 0x{r.ChangeFlags:X8} has at least {own + 1}");
        if (r.References[own].FormId != r.Form.FormId)
            throw new InvalidDataException($"{r.Form}: reference {own + 1} of its record is {r.References[own]}, where a position record names itself");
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

    /// <summary>Moves past what can stand between the position's angles and the rest of the record: the block's last byte, two i16
    /// and the physics state.</summary>
    /// <param name="flags">The position block's flags; null for a record without one.</param>
    /// <returns>How many of the record's references and strings the physics state names.</returns>
    internal static (int References, int Strings) SkipBehind(ref SaveBody.Cursor cur, ChangeRecord r, byte? flags)
    {
        if (flags is { } f && (f & 0x18) == 0) cur.U8();
        if (!Created(r) && (r.ChangeFlags & MovedFlags) != 0) cur.U32();   // two i16
        if ((r.ChangeFlags & 0x4) == 0) return (0, 0);
        var named = cur.U8() > 3 ? (cur.U16(), cur.U16()) : ((ushort)0, (ushort)0);   // the first byte is a version
        cur.Skip(cur.Vsval(), "physics state");
        return named;
    }

    /// <summary>The form flags and the scale (1 = normal) that follow the position; null for one the record doesn't hold.</summary>
    /// <param name="d">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">As for <see cref="Decode"/>, or the record's data ends before them.</exception>
    public static (uint? FormFlags, float? Scale) After(byte[] d, ChangeRecord r)
    {
        var p = Decode(d, r);
        if ((r.ChangeFlags & 0x11) == 0) return (null, null);
        uint? formFlags = null;
        try
        {
            var cur = new SaveBody.Cursor(d, r.DataOffset + p.BytesUsed, r.DataOffset + r.DataSize);
            SkipBehind(ref cur, r, p.Flags);
            if ((r.ChangeFlags & 0x1) != 0)
            {
                formFlags = cur.U32();
                cur.U16();
            }
            return (formFlags, (r.ChangeFlags & 0x10) != 0 ? cur.F32() : null);
        }
        catch (InvalidDataException e) { throw new InvalidDataException($"{r.Form}: what follows its position can't be read: {e.Message}", e); }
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
