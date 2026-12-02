using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>
/// The user's selection kept across a change (issue #52; design 1142, Selections and the rebuild). Every change selects
/// what SOLIDWORKS needs and ends in a rebuild, and on SOLIDWORKS 2027 SP0 a rebuild clears the selection (measured in
/// 9.B's live run). Take records each selected item with its mark: by persistent reference where the add-in can issue one,
/// since that is how an entity is found again after a rebuild, and as the object otherwise. Restore clears the selection and
/// selects each item again, in order, with its mark. An item that no longer resolves (the change deleted or replaced it),
/// or that SOLIDWORKS will not select again, is lost and named by its type and reference.
/// </summary>
public sealed class KeptSelection
{
    /// <summary>At most this many items are kept: a box select can pick thousands, and each costs SOLIDWORKS' UI thread.</summary>
    public const int Max = 1000;

    readonly List<Item> _items;
    readonly int _total;

    KeptSelection(List<Item> items, int total)
    {
        _items = items;
        _total = total;
    }

    public static KeptSelection Take(ISwDocument doc, ReferenceService references)
    {
        int total = doc.SelectionCount();
        var items = new List<Item>();
        if (total == 0) return new KeptSelection(items, 0);
        foreach (var s in doc.Selection(Max))
        {
            string? reference = null;
            if (s.Entity != null)
            {
                try
                {
                    if (doc.KindOf(s.Entity) != null) reference = references.Describe(doc, s.Entity).Reference;
                }
                catch (Exception)
                {
                    reference = null;
                }
            }
            items.Add(new Item(s, reference));
        }
        return new KeptSelection(items, total);
    }

    /// <summary>Puts the selection back; what could not be put back, or an empty list. Never throws: it runs after the change has its outcome.</summary>
    public List<string> Restore(ISwDocument doc, ReferenceService references)
    {
        var lost = new List<string>();
        try
        {
            doc.ClearSelection();
        }
        catch (Exception e)
        {
            if (_items.Count > 0) lost.Add($"the whole selection ({_items.Count} items): clearing it failed ({e.Message})");
            return lost;
        }
        foreach (var item in _items)
        {
            try
            {
                object? entity = item.Reference != null ? references.Resolve(doc, item.Reference, "/selection").Entity : item.Selected.Entity;
                if (entity == null || !doc.SelectMarked(entity, item.Selected.Mark)) lost.Add(item.Name);
            }
            catch (Exception)
            {
                lost.Add(item.Name);
            }
        }
        if (_total > _items.Count) lost.Add($"{_total - _items.Count} more items past the first {Max}");
        return lost;
    }

    /// <summary>Restores after a failed change, adding what was lost to the error's details as selection_lost.</summary>
    public SwAgentException RestoreAfter(ISwDocument doc, ReferenceService references, SwAgentException error)
    {
        var lost = Restore(doc, references);
        if (lost.Count == 0) return error;
        error.Error.Details ??= new JsonObject();
        error.Error.Details["selection_lost"] = lost.Select(l => (object?)l).ToList();
        return error;
    }

    /// <summary>What a result reports: null when nothing was lost, so selection_lost is absent.</summary>
    public static List<string>? Reported(List<string> lost) => lost.Count == 0 ? null : lost;

    sealed class Item
    {
        public Item(SelectedObject selected, string? reference)
        {
            Selected = selected;
            Reference = reference;
        }

        public SelectedObject Selected { get; }

        public string? Reference { get; }

        public string Name => $"{SolidWorksCodes.SelectType(Selected.Type)} {Reference ?? "(no reference)"}";
    }
}
