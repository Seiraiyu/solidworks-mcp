using System;
using System.Text;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The persistent-id block of a body reference (design 1135, Bodies): a tag byte, then SOLIDWORKS' persistent id of the
/// body (tag 1) or, when SOLIDWORKS gives none, the body's name in UTF-8 (tag 2). Only body references hold this block,
/// so the tag never meets an id of another kind.
/// </summary>
public static class BodyIds
{
    const byte Persistent = 1;
    const byte Named = 2;

    public static byte[] FromPersistId(byte[] id)
    {
        if (id == null || id.Length == 0) throw new ArgumentException("a body's persistent id is empty", nameof(id));
        var block = new byte[id.Length + 1];
        block[0] = Persistent;
        Array.Copy(id, 0, block, 1, id.Length);
        return block;
    }

    public static byte[] FromName(string name)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("a body's name is empty", nameof(name));
        byte[] text = Encoding.UTF8.GetBytes(name);
        var block = new byte[text.Length + 1];
        block[0] = Named;
        Array.Copy(text, 0, block, 1, text.Length);
        return block;
    }

    /// <summary>The id or the name a block holds; false for a block of neither form.</summary>
    public static bool TryRead(byte[] block, out byte[]? persistId, out string? name)
    {
        persistId = null;
        name = null;
        if (block == null || block.Length < 2) return false;
        var rest = new byte[block.Length - 1];
        Array.Copy(block, 1, rest, 0, rest.Length);
        switch (block[0])
        {
            case Persistent:
                persistId = rest;
                return true;
            case Named:
                name = Encoding.UTF8.GetString(rest);
                return true;
            default:
                return false;
        }
    }
}
