namespace SfsReader;

/// <summary>One row of an inventory. An item can have more than one row, for example a stolen and a bought one.</summary>
/// <param name="Item">The item; no form when the save names none.</param>
/// <param name="Stacks">How many are in each of the row's stacks.</param>
/// <param name="Flags">The row's flags; <see cref="Equipped"/> is the part whose meaning is known.</param>
/// <param name="FavoriteSlot">The favorite slot as stored: 0 to 11, or 0xFE for none.</param>
public sealed record InventoryRow(FormRef Item, IReadOnlyList<int> Stacks, uint Flags, byte FavoriteSlot)
{
    /// <summary>How many of the item the row holds.</summary>
    public long Count => Stacks.Sum(n => (long)n);
    /// <summary>Whether the item is equipped: one of the lowest three flag bits.</summary>
    public bool Equipped => (Flags & 7) != 0;
    /// <summary>The favorite slot, 0 to 11, or null for none.</summary>
    public int? Favorite => FavoriteSlot == Inventory.NoFavorite ? null : FavoriteSlot;
}

/// <summary>Reads what the player carries (FORMAT.md, "The player's inventory"). The inventory has no place of its own that
/// the save names: everything in front of it in the player's record has to be read exactly.</summary>
public static class Inventory
{
    /// <summary>The credits item: its plugin and form number.</summary>
    public const string CreditsPlugin = "Starfield.esm";
    public const uint CreditsLocalId = 0xF;
    /// <summary>The stored favorite slot of an item that has none.</summary>
    public const byte NoFavorite = 0xFE;

    const uint PhysicsFlag = 0x4, FormFlag = 0x1, ScaleFlag = 0x10, ActorExtraFlags = 0xA6071B40, InventoryFlags = 0x08000020;

    public static bool IsCredits(FormRef f) => f.LocalId == CreditsLocalId && CreditsPlugin.Equals(f.Plugin, StringComparison.OrdinalIgnoreCase);

    /// <summary>The rows of the player's inventory, in the save's order, credits included.</summary>
    /// <param name="inner">The decompressed save data (<see cref="SfsContainer.Inner"/>).</param>
    /// <exception cref="InvalidDataException">The save has no record of the player with an inventory, or something in it
    /// isn't known to this reader.</exception>
    public static IReadOnlyList<InventoryRow> OfPlayer(byte[] inner, SaveBody body)
    {
        var r = body.Records.FirstOrDefault(r => r.FormType == 1 && r.Form.FormId == OwnedShips.Player)
            ?? throw new InvalidDataException("the save has no record of the player");
        if (!SaveBody.SupportedSaveVersions.Contains(r.Version))
            throw new InvalidDataException($"the player's record has version {r.Version}, which this reader doesn't know");
        if ((r.ChangeFlags & InventoryFlags) == 0)
            throw new InvalidDataException("the player's record holds no inventory");
        try { return new Reader(inner, r).Read(); }
        catch (InvalidDataException e) { throw new InvalidDataException($"the player's inventory can't be read: {e.Message}", e); }
    }

    /// <summary>One pass over an actor's record, from its start to the end of the inventory.</summary>
    sealed class Reader(byte[] d, ChangeRecord r)
    {
        SaveBody.Cursor cur = new(d, r.DataOffset, r.DataOffset + r.DataSize);
        int refs, strings;

        FormRef Form() => refs < r.References.Count ? r.References[refs++]
            : throw new InvalidDataException($"it needs reference {refs + 1}, but the record has {r.References.Count}");

        void Forms(long n)
        {
            if (n > r.References.Count - refs) throw new InvalidDataException($"it needs {n} more references, but the record has {r.References.Count - refs} left");
            refs += (int)n;
        }

        void Strings(long n)
        {
            if (n > r.StringIndexes.Count - strings) throw new InvalidDataException($"it needs {n} more strings, but the record has {r.StringIndexes.Count - strings} left");
            strings += (int)n;
        }

        void Skip(long n) => cur.Skip(n, "field");

        public List<InventoryRow> Read()
        {
            Start();
            uint n = cur.Vsval();
            cur.Need(6L * n, "inventory");   // the least a row can take
            var rows = new List<InventoryRow>((int)n);
            for (uint i = 0; i < n; i++)
            {
                var item = Form();
                uint stacks = cur.Vsval();
                cur.Need(5L * stacks, "stack list");
                var counts = new List<int>((int)stacks);
                for (uint j = 0; j < stacks; j++) { ExtraData(); counts.Add((int)cur.U32()); }
                uint flags = cur.U32();
                byte favorite = cur.U8();
                if (favorite is > 11 and not NoFavorite)
                    throw new InvalidDataException($"row {i + 1} of {n} has favorite slot {favorite}, and there are only 0 to 11, so the reader is lost");
                rows.Add(new InventoryRow(item, counts, flags, favorite));
            }
            return rows;
        }

        /// <summary>What an actor's record holds in front of the inventory.</summary>
        void Start()
        {
            uint cf = r.ChangeFlags;
            if (Positions.Applies(r))
            {
                var p = Positions.Decode(d, r);
                bool moved = (cf & Positions.MovedFlags) != 0;
                Skip(p.BytesUsed + ((p.Flags & 0x18) == 0 ? 1 : 0) + (moved ? 4 : 0));
                Forms(moved ? 2 : 1);
            }
            else if ((cf & BaseObject.NoBaseFlag) != 0) Forms(1);
            if ((cf & PhysicsFlag) != 0)
            {
                byte version = cur.U8();
                if (version > 3) { Forms(cur.U16()); Strings(cur.U16()); }
                Skip(cur.Vsval());
            }
            uint actor = cur.U32();
            Skip(4 + ((actor & 1) != 0 ? 4 : 0) + ((actor & 2) != 0 ? 1 : 0) + 5);
            var self = Form();
            if (self.FormId != r.Form.FormId) throw new InvalidDataException($"reference {refs} is {self}, where the record names itself, so the reader is lost");
            if ((cf & FormFlag) != 0) Skip(6);
            if ((cf & ScaleFlag) != 0) Skip(4);
            if ((cf & ActorExtraFlags) != 0) ExtraData();
        }

        /// <summary>A list of extra data: a count, then for each a kind and what that kind holds.</summary>
        void ExtraData()
        {
            uint n = cur.Vsval();
            for (uint i = 0; i < n; i++) Extra(cur.U8());
        }

        void Extra(byte kind)
        {
            switch (kind)
            {
                // Nothing, forms only, bytes only, or a fixed number of both.
                case 0x1B or 0x3A or 0xFD: break;
                case 0x20 or 0x42 or 0x45 or 0x5F or 0x62 or 0x6A or 0x7E or 0x86 or 0x88 or 0x8F or 0x99 or 0xA0 or 0xC0 or 0xC1 or 0xD1 or 0xD2:
                    Forms(1); break;
                case 0x1A: Forms(2); break;
                case 0x1D or 0x46 or 0x4A or 0x50 or 0x98: Skip(1); break;
                case 0x15: Skip(2); break;
                case 0x21 or 0x23 or 0x25 or 0x26 or 0x2A or 0x2C or 0x2D or 0x4F or 0x54 or 0x57 or 0x64 or 0x9C or 0xB4 or 0xB9 or 0xC5 or 0xCF or 0xD9 or 0xDD:
                    Skip(4); break;
                case 0x24 or 0x72 or 0xAB: Skip(8); break;
                case 0xAF: Skip(24); break;
                case 0x22: cur.Vsval(); break;                         // the size works as in any VSVAL; one more bit is the sign
                case 0x36 or 0xB7: Forms(1); Skip(1); break;
                case 0x97 or 0x9B: Forms(1); Skip(2); break;
                case 0x3B or 0x53 or 0x92 or 0xD8: Forms(1); Skip(4); break;
                case 0x28: Forms(1); Skip(6); break;
                case 0x7B or 0xBD: Forms(1); Skip(9); break;
                case 0x29: Forms(1); Skip(25); break;
                case 0xA8: Forms(1); Skip(64); break;
                case 0x1F: Forms(2); Skip(1); break;                   // the owner
                case 0x17: Forms(2); Skip(7); break;
                case 0x16: Forms(2); Skip(16); break;
                case 0x7C: Forms(2); Skip(32); break;
                case 0xDA: Forms(5); Skip(5); break;
                // One list: its count, then for each entry so many forms and bytes.
                case 0xB3 or 0xC4 or 0xE2: Each(cur.Vsval(), 1, 0); break;
                case 0x19 or 0x84: Each(cur.Vsval(), 1, 1); break;
                case 0x80 or 0xCB: Each(cur.Vsval(), 1, 4); break;
                case 0x69: Each(cur.Vsval(), 1, 8); break;
                case 0x71: Each(cur.Vsval(), 1, 9); break;
                case 0x4C: Each(cur.Vsval(), 2, 1); break;
                case 0xE7: Each(cur.Vsval(), 2, 4); break;
                case 0xC2: Each(cur.Vsval(), 0, 4); break;
                case 0x32: Each(cur.Vsval(), 0, 8); break;
                case 0xE6: Each(cur.U32(), 0, 5); break;
                case 0xAA or 0xEE: Each(cur.U32(), 1, 4); break;
                case 0xBE or 0xCA: Strings(cur.Vsval()); break;
                // The rest.
                case 0x0C: Forms(cur.Vsval()); Skip(cur.Vsval()); break;
                case 0x2F: Caster(); break;
                case 0x33: Attached(); break;
                case 0x41: { uint n = cur.Vsval(); for (uint i = 0; i < n; i++) if ((cur.U8() & 1) != 0) Skip(4); break; }
                case 0x56: Each(cur.Vsval(), 1, 1); Forms(2); Skip(2); break;
                case 0x6B: Forms(2); Skip(9); Topics(); break;
                case 0x7F: Forms(2); Skip(16); Each(cur.Vsval(), 4, 25); break;
                case 0x95: Snapped(); break;
                case 0x96: DisplayName(); break;
                case 0xBF: Values(); break;
                case 0xDE: { uint n = cur.Vsval(); for (uint i = 0; i < n; i++) { Forms(1); Skip(8L * cur.Vsval()); } break; }
                case 0xE3 or 0xE5: { uint n = cur.U32(); for (uint i = 0; i < n; i++) { Forms(1); Skip(6); Forms(cur.Vsval()); } break; }
                case 0xEA: if (cur.U8() == 0) Forms(1); break;
                case 0xEB: Skip(1); Each(cur.Vsval(), 0, 5); break;
                default: throw new InvalidDataException($"it holds extra data of kind 0x{kind:X2}, which this version doesn't know");
            }
        }

        /// <summary>A list with <paramref name="count"/> entries, each of so many forms and bytes.</summary>
        void Each(uint count, int forms, int bytes) { Forms((long)forms * count); Skip((long)bytes * count); }

        /// <summary>Kind 0x2F, a magic caster: two flags bytes, whose bits say which fields follow.</summary>
        void Caster()
        {
            byte f = cur.U8();
            int Set(int bit) => (f & bit) != 0 ? 1 : 0;
            Forms(Set(0x02) + Set(0x10));
            Skip(4 * (Set(0x01) + Set(0x04) + Set(0x08) + Set(0x20)));
            f = cur.U8();
            Forms(Set(0x01) + Set(0x02));
        }

        /// <summary>The end of kind 0x6B: a list whose entries hold two strings each, and what follows it.</summary>
        void Topics()
        {
            uint n = cur.Vsval();
            Strings(2L * n);
            Each(n, 4, 44);
            Forms(7);
            Skip(2 + 1 + 32 + 4);
        }

        /// <summary>Kind 0x95: a list whose entries are shorter when they name no form, or no place (0xFFFF).</summary>
        void Snapped()
        {
            uint n = cur.Vsval();
            for (uint i = 0; i < n; i++)
                if (!Form().IsNull && cur.U16() != 0xFFFF) Skip(40);
            Skip(4);
        }

        /// <summary>Kind 0xBF, actor values: the base values, then the changes to them. Bits in front of each list say which
        /// numbers it holds: one for each base value, three for each change.</summary>
        void Values()
        {
            foreach (int numbers in new[] { 1, 3 })
            {
                uint n = cur.Vsval();
                long bits = (long)numbers * n, at = cur.Pos;
                Skip((bits + 7) / 8);
                Forms(n);
                long set = 0;
                for (long i = 0; i < bits; i++) if (Bit(at, i)) set++;
                Skip(4 * set);
            }
        }

        bool Bit(long at, long i) => (d[at + i / 8] >> (int)(i % 8) & 1) != 0;

        /// <summary>Kind 0x33, what is attached to an item. Three bits for each entry: two say that a byte follows.</summary>
        void Attached()
        {
            byte flags = cur.U8();
            if ((flags & 1) != 0) Skip(2);
            if ((flags & 2) == 0) return;
            uint n = cur.Vsval();
            long bits = cur.Pos;
            Skip((3L * n + 7) / 8);
            Forms(n);
            for (long i = 0; i < n; i++) Skip((Bit(bits, 3 * i) ? 1 : 0) + (Bit(bits, 3 * i + 1) ? 1 : 0));
        }

        /// <summary>Kind 0x96, the text shown for an item.</summary>
        void DisplayName()
        {
            byte flags = cur.U8();
            Forms((flags & 1) + (flags >> 1 & 1) + (flags >> 2 & 1));
            if ((flags & 8) != 0)
                if ((flags & 0x80) != 0) cur.Vsval(); else Skip(4);
            if ((flags & 0x10) != 0) Skip(2);
            if ((flags & 0x0E) == 0) Strings(1);
            if ((flags & 0x20) != 0) { uint n = cur.Vsval(); Strings(n); Skip(4L * n); }
            if ((flags & 0x40) != 0) { uint n = cur.Vsval(); Strings(n); Forms(n); }
        }
    }
}
