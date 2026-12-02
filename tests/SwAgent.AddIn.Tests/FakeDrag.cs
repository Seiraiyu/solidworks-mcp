using System;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

sealed partial class FakeAssembly
{
    /// <summary>What a drag does: by default the component goes where it was asked; tests set this to model mates (a limit stopping it, or nothing moving).</summary>
    public Func<FakeComponent, Transform, bool>? OnDrag { get; set; }

    public DragOutcome Drag(object component, Transform to)
    {
        var c = Of(component);
        Calls.Add($"drag {c.Info.Name}");
        if (OnDrag != null) return new DragOutcome(OnDrag(c, to), "fake");
        c.Info.Transform = to;
        return new DragOutcome(true, "fake");
    }
}
