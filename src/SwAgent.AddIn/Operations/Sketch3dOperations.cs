using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>sketch.create_3d (design 1135, 3D sketches): a whole 3D sketch in one call, checked as sketch.create is, and every point where it was asked.</summary>
public sealed class SketchCreate3dOperation : ModelChangeOperation<SketchCreate3dRequest, SketchCreateResult>
{
    BuiltSketch? _built;
    Dictionary<string, object>? _external;

    public SketchCreate3dOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(SketchCreate3dRequest request) => request.Document;

    static SketchDraft Draft(SketchCreate3dRequest request) => SketchDraft.Check(request.Geometry(), "", threeD: true, plainNames: true);

    protected override SketchCreateResult Change(ISwDocument doc, SketchCreate3dRequest request, ModelTransaction tx, IOperationContext context)
    {
        var draft = Draft(request);
        if (request.Name != null) Sketches.CheckNewName(doc, request.Name, "name");
        var external = _external = Sketches.ResolveExternal(Services.References, doc, draft);

        var editor = doc.NewSketch3d();
        var made = new CreatedItem { Name = editor.Name, Kind = ReferenceKind.Sketch };
        tx.Made(made, () =>
        {
            doc.DeleteFeature(editor.Sketch);
            doc.Rebuild(false);
        });
        var built = _built = new BuiltSketch();
        try
        {
            if (request.Name != null) editor.Rename(request.Name);
            made.Name = editor.Name;
            SketchBuilder.Draw(editor, draft, t => external[t.Field], built);
        }
        finally
        {
            editor.Close();
        }
        var result = new SketchCreateResult();
        Sketches.Fill(Services.References, doc, editor.Sketch, built, result);
        made.Reference = result.Sketch.Reference;
        return result;
    }

    /// <summary>It is a 3D sketch, holds what was asked, every point is where it was asked, each dimension reads back at its value, and it is not over defined.</summary>
    protected override void Check(ISwDocument doc, SketchCreate3dRequest request, SketchCreateResult result)
    {
        var draft = Draft(request);
        var sketch = doc.FeatureByName(result.Sketch.Name)
            ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"the sketch {result.Sketch.Name} is not in the part after it was closed");
        var contents = doc.ReadSketch(sketch);
        if (!contents.ThreeD)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{contents.Name} is not a 3D sketch", new JsonObject { ["check"] = "three_d" });
        Sketches.CheckCounts(contents, null, draft.Expected.Plus(_built!.DerivedCounts()));
        Sketches.CheckPlaced(Services.References, doc, contents, draft, _built!);
        Sketches.CheckDimensions(contents, draft.Dimensions, result.Dimensions);
        Sketches.CheckSolved(contents);
        var checks = new List<string>();
        Sketches.CheckDerived(doc, contents, draft, _built!, t => _external![t.Field], checks);
        if (checks.Count > 0) result.Checks = checks;
    }
}
