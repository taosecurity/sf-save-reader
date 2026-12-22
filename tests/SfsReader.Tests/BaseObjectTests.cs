namespace SfsReader.Tests;

/// <summary>Made-up records for the base object rule (FORMAT.md, "The base object of a created reference"). Every form
/// number is invented.</summary>
public class BaseObjectTests
{
    const uint Cell = 0x800, Base = 0x900, OtherCell = 0xA00;

    /// <summary>A made-up save with one record whose form has this refid kind (2 = created), and these references:
    /// (refid kind, payload).</summary>
    static ChangeRecord Rec(byte type, uint kind, uint? changeFlags, params (uint Kind, uint Payload)[] refs)
    {
        var w = new Writer().U8((byte)(changeFlags is null ? 0x08 : 0x0A)).Ref(kind, 0x812);
        if (changeFlags is uint f) w.U32(f);
        w.Vsval((uint)refs.Length);
        foreach (var (k, p) in refs) w.Ref(k, p);
        var (_, body) = new FakeSave { Records = [w.ToArray()], Groups = [(type, 1)] }.Parse();
        return Assert.Single(body.Records);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)38)]
    public void A_created_reference_names_its_base_in_slot_1(byte type)
    {
        var b = BaseObject.Of(Rec(type, 2, 0x80000001, (1, Cell), (1, Base), (2, 0x812)));
        Assert.Equal(Base, b?.FormId);
        Assert.Equal("Starfield.esm", b?.Plugin);
    }

    [Fact]
    public void With_flag_0x8000_slot_1_is_another_cell_not_the_base() =>
        Assert.Null(BaseObject.Of(Rec(0, 2, 0x82008000, (1, Cell), (1, OtherCell), (2, 0x812))));

    [Fact]
    public void Absent_change_flags_hold_0x8000_so_there_is_no_base() =>
        Assert.Null(BaseObject.Of(Rec(0, 2, null, (1, Cell), (1, OtherCell), (2, 0x812))));

    [Fact]
    public void A_moved_plugin_reference_names_another_cell_in_slot_1_not_its_base() =>
        Assert.Null(BaseObject.Of(Rec(0, 1, 0x02000000, (1, Cell), (1, OtherCell), (1, 0x812))));

    [Fact]
    public void Another_record_type_has_no_base() =>
        Assert.Null(BaseObject.Of(Rec(6, 2, 0x80000001, (1, Cell), (1, Base), (2, 0x812))));

    [Fact]
    public void Without_the_own_form_in_slot_2_no_base_is_guessed()
    {
        Assert.Null(BaseObject.Of(Rec(0, 2, 0x80000001, (1, Cell), (1, Base), (2, 0x813))));
        Assert.Null(BaseObject.Of(Rec(0, 2, 0x80000001, (1, Cell), (1, Base))));
        Assert.Null(BaseObject.Of(Rec(0, 2, 0x80000001, (1, Cell), (0, 0), (2, 0x812))));
    }
}
