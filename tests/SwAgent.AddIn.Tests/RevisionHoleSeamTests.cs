using System.Linq;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.F, Task 5: the fake behaves as SOLIDWORKS is expected to, and TableRecipes' numbers are SOLIDWORKS' own.</summary>
public class RevisionHoleSeamTests : TablesTestBase
{
    [Fact]
    public void A_sheet_takes_one_revision_table_whose_rows_drive_the_revision_property()
    {
        Assert.Null(Drw.RevisionTableOf("Sheet1"));
        string name = Drw.InsertRevisionTable("Sheet1", null, TableAnchor.TopRight, 0)!;
        Assert.Equal(name, Drw.RevisionTableOf("Sheet1"));
        int id = Drw.AddRevision("Sheet1", name, "A", 0)!.Value;
        Assert.True(Drw.WriteRevision("Sheet1", name, id, "First issue", "2026-12-02", "SL"));
        var t = Drw.Tables("Sheet1").Single(x => x.Name == name);
        Assert.True(t.Revision);
        Assert.Equal("A", DrawingTables.Cell(t, t.Rows[0], TableRecipes.RevisionColumn));
        Assert.Equal("First issue", DrawingTables.Cell(t, t.Rows[0], TableRecipes.RevisionDescription));
        Assert.Equal("A", t.CurrentRevision);
        Assert.Equal(new[] { id }, t.RevisionIds);
        Assert.Equal("A", Drw.Properties().Single(p => p.Name == Drw.RevisionProperty()).Value);
        Assert.True(Drw.DeleteRevision("Sheet1", name, id));
        Assert.Empty(Drw.Tables("Sheet1").Single(x => x.Name == name).Rows);
        Assert.Equal(new[] { "revision_table 0", "revision 0" }, Drw.Recipes);
    }

    [Fact]
    public void A_hole_table_lists_each_hole_from_the_origin_along_the_views_axes()
    {
        string name = Drw.InsertHoleTable(PlateFront.Facts.Name, Corner, new object[] { FrontFace }, null, TableAnchor.TopLeft, 0)!;
        var t = Drw.Tables("Sheet1").Single(x => x.Name == name);
        Assert.True(t.Hole);
        Assert.Equal(4, t.Rows.Count);
        var (unit, decimals) = Drw.LengthUnits();
        var a2 = t.Rows.Single(r => DrawingTables.Cell(t, r, TableRecipes.HoleTag) == "A2");
        Assert.Equal(60, TableCells.Read(DrawingTables.Cell(t, a2, TableRecipes.HoleX), unit, decimals)!.Mm, 6);
        Assert.Equal(15, TableCells.Read(DrawingTables.Cell(t, a2, TableRecipes.HoleY), unit, decimals)!.Mm, 6);
        Assert.Equal(6, TableCells.Diameter(DrawingTables.Cell(t, a2, TableRecipes.HoleSize), unit)!.Mm, 6);
        string two = Drw.InsertHoleTable(PlateFront.Facts.Name, Corner, new object[] { Holes[0], Holes[3] }, null, TableAnchor.TopLeft, 0)!;
        Assert.Equal(2, Drw.Tables("Sheet1").Single(x => x.Name == two).Rows.Count);
        Assert.Contains("combine same size False", Drw.TableNotes("Sheet1", name));
    }

    [Fact]
    public void TableRecipes_numbers_are_SOLIDWORKS_own()
    {
        Assert.Equal((int)swTableAnnotationType_e.swTableAnnotation_HoleChart, TableRecipes.TypeHole);
        Assert.Equal((int)swTableAnnotationType_e.swTableAnnotation_BillOfMaterials, TableRecipes.TypeBom);
        Assert.Equal((int)swTableAnnotationType_e.swTableAnnotation_RevisionBlock, TableRecipes.TypeRevision);
        Assert.Equal((int)swTableColumnTypes_e.swHoleTableColumnType_XLocation, TableRecipes.HoleX);
        Assert.Equal((int)swTableColumnTypes_e.swHoleTableColumnType_YLocation, TableRecipes.HoleY);
        Assert.Equal((int)swTableColumnTypes_e.swHoleTableColumnType_Tag, TableRecipes.HoleTag);
        Assert.Equal((int)swTableColumnTypes_e.swHoleTableColumnType_Quantity, TableRecipes.HoleQuantity);
        Assert.Equal((int)swTableColumnTypes_e.swHoleTableColumnType_Size, TableRecipes.HoleSize);
        Assert.Equal((int)swTableColumnTypes_e.swRevisionTableColumnType_Zone, TableRecipes.RevisionZone);
        Assert.Equal((int)swTableColumnTypes_e.swRevisionTableColumnType_Revision, TableRecipes.RevisionColumn);
        Assert.Equal((int)swTableColumnTypes_e.swRevisionTableColumnType_Description, TableRecipes.RevisionDescription);
        Assert.Equal((int)swTableColumnTypes_e.swRevisionTableColumnType_Date, TableRecipes.RevisionDate);
        Assert.Equal((int)swTableColumnTypes_e.swRevisionTableColumnType_Approved, TableRecipes.RevisionApproved);
        Assert.Equal((int)swUserPreferenceToggle_e.swDrawingEnableSymbolAddingNewRevision, TableRecipes.SymbolOnNewRevision);
        Assert.Equal((int)swUserPreferenceStringValue_e.swFileLocationsHoleTableTemplates, TableRecipes.HoleTemplateFolders);
        Assert.Equal((int)swUserPreferenceStringValue_e.swFileLocationsRevisionTableTemplates, TableRecipes.RevisionTemplateFolders);
        Assert.Equal((int)swUserPreferenceStringValue_e.swDrawingCustomPropertyUsedAsRevision, TableRecipes.RevisionPropertyName);
        Assert.Equal((int)swUserPreferenceIntegerValue_e.swUnitsLinear, TableRecipes.UnitsLinear);
        Assert.Equal((int)swUserPreferenceIntegerValue_e.swUnitsLinearDecimalPlaces, TableRecipes.UnitsLinearDecimals);
        Assert.Equal((int)swRevisionTableSymbolShape_e.swRevisionTable_CircleSymbol, TableRecipes.CircleSymbol);
        Assert.Equal((int)swLengthUnit_e.swINCHES, 3);
        Assert.Equal(25.4, TableCells.MmPer((int)swLengthUnit_e.swINCHES));
        Assert.Equal(1e-3, TableCells.MmPer((int)swLengthUnit_e.swMICRON));
    }
}
