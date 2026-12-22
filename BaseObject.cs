namespace SfsReader;

/// <summary>Reads which object a reference created during play was made from (FORMAT.md, "The base object of a
/// created reference").</summary>
public static class BaseObject
{
    /// <summary>The change flag of a created reference that holds no base object: its slot 1 is a cell or its own form.</summary>
    public const uint NoBaseFlag = 0x8000;

    /// <summary>Whether the record is one of something placed in the world: an object, an actor or a hazard (save types 0, 1 and 38).</summary>
    public static bool IsReference(ChangeRecord r) => r.FormType is 0 or 1 or 38;

    /// <summary>The base object the record names, or null when the record names none: a reference a plugin placed (its
    /// base is in the plugin), a created one with <see cref="NoBaseFlag"/> set, or a record that isn't a
    /// reference (<see cref="IsReference"/>).</summary>
    public static FormRef? Of(ChangeRecord r)
    {
        if (!IsReference(r) || !r.Form.IsCreated || (r.ChangeFlags & NoBaseFlag) != 0) return null;
        // Every record checked has its own form in slot 2; without it, slot 1 can't be trusted to be the base.
        if (r.References.Count < 3 || r.References[2].FormId != r.Form.FormId) return null;
        return r.References[1].IsNull ? null : r.References[1];
    }
}
