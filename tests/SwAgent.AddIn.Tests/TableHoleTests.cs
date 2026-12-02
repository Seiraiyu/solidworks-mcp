using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.F, Task 13.</summary>
public class TableHoleTests : TablesTestBase
{
    TableHoleResult Make(ViewEntity? face = null, List<ViewEntity>? holes = null, ViewEntity? origin = null, string? view = null) =>
        Run(new TableHoleOperation(Services), new TableHoleRequest { View = view ?? PlateFront.Facts.Name, Origin = origin ?? OnPlate(Corner), Face = face, Holes = holes });

    [Fact]
    public void A_face_gets_one_row_per_hole_checked_against_the_model()
    {
        var r = Make(face: OnPlate(FrontFace));
        Assert.Equal(TableKind.Hole, r.Table.Kind);
        Assert.Equal(4, r.Holes.Count);
        Assert.Equal("mm", r.Units);
        var a = r.Holes.Single(h => System.Math.Abs(h.ExpectedXMm - 60) < 1e-9 && System.Math.Abs(h.ExpectedYMm - 45) < 1e-9);
        Assert.Equal(60, a.XMm, 6);
        Assert.Equal(6, a.DiameterMm, 6);
        Assert.Equal(4, r.Holes.Select(h => h.Tag).Distinct().Count());
    }

    [Fact]
    public void Named_holes_get_their_rows_only()
    {
        var r = Make(holes: new List<ViewEntity> { OnPlate(Holes[0]), OnPlate(Holes[3]) });
        Assert.Equal(2, r.Holes.Count);
    }

    [Fact]
    public void Cells_in_inches_are_read_in_inches()
    {
        Drw.Units = (3, 3);
        var r = Make(face: OnPlate(FrontFace));
        Assert.Equal("in", r.Units);
        Assert.Equal(4, r.Holes.Count);
    }

    [Fact]
    public void Each_refusal_comes_before_SOLIDWORKS_is_asked()
    {
        Assert.Equal("/holes", Fails(() => Make()).Error.Details!["field"]);
        Assert.Equal("/holes", Fails(() => Make(face: OnPlate(FrontFace), holes: new List<ViewEntity> { OnPlate(Holes[0]) })).Error.Details!["field"]);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Make(holes: new List<ViewEntity> { OnPlate(Holes[0]), OnPlate(Holes[0]) })).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Make(holes: new List<ViewEntity> { OnPlate(Corner) })).Code);
        Assert.Empty(Drw.Recipes);
    }

    [Fact]
    public void A_view_of_an_assembly_is_refused()
    {
        var asm = FakeDocument.NewAssembly("asm.SLDASM", PathOf("asm.SLDASM"));
        System.IO.File.WriteAllText(asm.Document.Path!, "assembly");
        var v = Drw.AddView("Sheet1", asm, "front", new SheetPoint(220, 60));
        var e = Fails(() => Run(new TableHoleOperation(Services), new TableHoleRequest { View = v.Facts.Name, Origin = new ViewEntity { View = v.Facts.Name, Entity = "Origin" }, Face = new ViewEntity { View = v.Facts.Name, Entity = "Front Plane" } }));
        Assert.Equal("/view", e.Error.Details!["field"]);
        Assert.Contains("#98", e.Message);
    }

    [Fact]
    public void Rows_off_the_model_roll_the_table_back()
    {
        Drw.HoleRowsOffByMm = 0.02;
        var e = Fails(() => Make(face: OnPlate(FrontFace)));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("no hole asked", e.Message);
        Assert.Empty(Drw.Tabled);
    }

    [Fact]
    public void Combined_rows_roll_the_table_back()
    {
        Drw.HoleRowsCombined = true;
        Assert.Contains("1 rows for 4 holes", Fails(() => Make(face: OnPlate(FrontFace))).Message);
        Assert.Empty(Drw.Tabled);
    }

    [Fact]
    public void SOLIDWORKS_making_nothing_is_operation_failed()
    {
        Drw.HoleTableFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Make(face: OnPlate(FrontFace))).Code);
    }

    [Fact]
    public void A_command_left_open_when_SOLIDWORKS_makes_nothing_is_ended()
    {
        Drw.HoleTableLeavesCommand = "Hole Table";
        Drw.HoleTableFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Make(face: OnPlate(FrontFace))).Code);
        Assert.Null(Sw.OpenCommandTitle);
        Assert.Equal(new[] { 0 }, Drw.EndCommands);
    }
}
