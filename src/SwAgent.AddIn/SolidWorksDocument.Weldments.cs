using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>Weldments (design 1135; plan 11.F). Stubs until Task 12 writes them from the interop and Task 14 as measured.</summary>
internal sealed partial class SolidWorksDocument
{
    static SwAgentException NotYet(string what) => new SwAgentException(ErrorCode.ApiError, $"{what} is not written for SOLIDWORKS yet (plan 11.F)");

    public bool IsWeldment() => Doc is IPartDoc part && part.IsWeldment();

    public object? StructuralMember(StructuralMemberSpec spec) => throw NotYet("a structural member");

    public object? WeldmentTrim(IReadOnlyList<object> members, IReadOnlyList<object> boundary, WeldmentTrimSpec spec) => throw NotYet("a trim/extend");

    public object? EndCap(IReadOnlyList<object> faces, EndCapSpec spec) => throw NotYet("an end cap");

    public object? Gusset(object face1, object face2, GussetSpec spec) => throw NotYet("a gusset");

    public WeldmentDefinition? ReadWeldment(object feature) => throw NotYet("reading a weldment feature");

    public IReadOnlyList<CutListFacts> CutList(bool update) => throw NotYet("the cut list");

    public IReadOnlyList<CustomPropertyFacts> CutListItemProperties(string item) => throw NotYet("cut-list item properties");

    public string? WriteCutListItemProperty(string item, string name, CustomPropertyType type, string value) => throw NotYet("cut-list item properties");

    public string? DeleteCutListItemProperty(string item, string name) => throw NotYet("cut-list item properties");
}
