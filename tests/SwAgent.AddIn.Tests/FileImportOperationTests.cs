using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FileImportOperationTests : DocumentTestBase
{
    readonly FakePreferences _prefs = new FakePreferences();

    public FileImportOperationTests()
    {
        // The user's own: 3D Interconnect on, asked for a template, import diagnostics run, assembly structure as multibody.
        _prefs.Values[(PreferenceKind.Toggle, 691)] = 1;
        _prefs.Values[(PreferenceKind.Toggle, 111)] = 0;
        _prefs.Values[(PreferenceKind.Toggle, 291)] = 1;
        _prefs.Values[(PreferenceKind.Integer, 579)] = 2;
        // ... and the document template's units, not the file's, for both import unit options.
        _prefs.Values[(PreferenceKind.Integer, 205)] = 1;
        _prefs.Values[(PreferenceKind.Integer, 580)] = 1;
        Sw.ImportPrefs = _prefs;
        Services.ExportPreferences = new ScopedPreferences(_prefs, PathOf("scoped-preferences-journal.json"), NullLog.Instance);
    }

    /// <summary>A STEP file as SOLIDWORKS writes one: <paramref name="solids"/> solid B-reps, and assembly occurrences of products named block-1… when given.</summary>
    string Step(string name, int solids = 1, int occurrences = 0, string extra = "")
    {
        var text = new StringBuilder("ISO-10303-21;\r\nHEADER;\r\nFILE_DESCRIPTION (( 'STEP AP214' ), '1' );\r\nFILE_SCHEMA (( 'AUTOMOTIVE_DESIGN { 1 0 10303 214 3 1 1 }' ));\r\nENDSEC;\r\nDATA;\r\n");
        text.Append("#1 = PRODUCT ( 'pair', 'pair', '', ( #2 ) ) ;\r\n");
        for (int i = 1; i <= Math.Max(occurrences, 1); i++) text.Append($"#{10 + i} = PRODUCT ( 'block{i}', 'block{i}', '', ( #2 ) ) ;\r\n");
        for (int i = 0; i < solids; i++) text.Append($"#{100 + i} = MANIFOLD_SOLID_BREP ( 'Body{i}', #5 ) ;\r\n");
        for (int i = 0; i < occurrences; i++) text.Append($"#{200 + i} = NEXT_ASSEMBLY_USAGE_OCCURRENCE ( 'block-{i}', ' ', 'block', #1, #{11 + i}, $ ) ;\r\n");
        text.Append(extra);
        text.Append("#300 = ( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .MILLI., .METRE. ) );\r\nENDSEC;\r\nEND-ISO-10303-21;\r\n");
        string path = PathOf(name);
        File.WriteAllText(path, text.ToString());
        return path;
    }

    /// <summary>An IGES file of surfaces only (types 144), in millimetres.</summary>
    string IgesSurfaces(string name, int faces)
    {
        var text = new StringBuilder();
        void Record(string body, char section, int n) => text.Append(body.PadRight(72)).Append(section).Append(n.ToString(CultureInfo.InvariantCulture).PadLeft(7)).Append("\r\n");
        Record("", 'S', 1);
        string global = "1H,,1H;,4Hpart,8Hpart.igs,4Htest,4Htest,32,308,15,308,15,4Hpart,1.,2,2HMM,;";
        Record(global.Substring(0, 72), 'G', 1);
        Record(global.Substring(72), 'G', 2);
        for (int i = 0; i < faces; i++)
        {
            Record($"{144,8}{i + 1,8}{0,8}{0,8}{0,8}{0,8}{0,8}{0,8}{"00000000",8}", 'D', 2 * i + 1);
            Record($"{144,8}{0,8}{0,8}{1,8}{0,8}", 'D', 2 * i + 2);
        }
        Record("144;", 'P', 1);
        Record("S      1G      2", 'T', 1);
        string path = PathOf(name);
        File.WriteAllText(path, text.ToString());
        return path;
    }

    FileImportResult Import(FileImportRequest request) => Run(new FileImportOperation(Services), request);

    void UsersPreferencesBack()
    {
        Assert.Equal(1, _prefs.Values[(PreferenceKind.Toggle, 691)]);
        Assert.Equal(0, _prefs.Values[(PreferenceKind.Toggle, 111)]);
        Assert.Equal(1, _prefs.Values[(PreferenceKind.Toggle, 291)]);
        Assert.Equal(2, _prefs.Values[(PreferenceKind.Integer, 579)]);
        Assert.Equal(1, _prefs.Values[(PreferenceKind.Integer, 205)]);
        Assert.Equal(1, _prefs.Values[(PreferenceKind.Integer, 580)]);
        Assert.False(File.Exists(PathOf("scoped-preferences-journal.json")));
    }

    [Fact]
    public void A_STEP_part_is_imported_natively_with_the_preferences_put_back()
    {
        string path = Step("block.step");
        var result = Import(new FileImportRequest { Path = path });
        Assert.Equal("block", result.Document.Title);
        Assert.Equal(DocumentType.Part, result.Document.Type);
        Assert.Null(result.Document.Path);
        Assert.Equal(ImportFormat.Step, result.Format);
        Assert.Equal(1, result.File.Solids);
        Assert.Equal("mm", result.File.Unit);
        Assert.Equal(1, result.SolidBodies);
        Assert.Equal(1, result.ImportedFeatures);
        Assert.Equal(48000, result.VolumeMm3);
        Assert.Equal(60, result.Box!.Max.X);
        Assert.Empty(result.Saved);
        Assert.Contains("document.save_as", result.Advice);
        Assert.Contains("swMultiCAD_Enable3DInterconnect = false", result.Preferences);
        Assert.Contains(result.Checks, c => c == "1 solid bodies, as the file's 1 solid B-reps; 0 surface bodies");
        var during = Sw.Imported.Single().Prefs!;
        Assert.Equal(0, during[(PreferenceKind.Toggle, 691)]);
        Assert.Equal(1, during[(PreferenceKind.Toggle, 111)]);
        Assert.Equal(0, during[(PreferenceKind.Toggle, 291)]);
        Assert.Equal(0, during[(PreferenceKind.Integer, 579)]);
        // The file's own unit, whatever the user chose (10.B live run: the scale must not depend on it).
        Assert.Equal(0, during[(PreferenceKind.Integer, 205)]);
        Assert.Equal(0, during[(PreferenceKind.Integer, 580)]);
        UsersPreferencesBack();
        Assert.True(Services.Runtime.Owned.Contains(DocumentKeys.Of(result.Document)));
    }

    [Fact]
    public void A_format_the_extension_does_not_say_is_refused_before_importing()
    {
        var e = Fails(() => Import(new FileImportRequest { Path = Step("block.step"), Format = ImportFormat.Iges }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("format", e.Error.Details!["field"]);
        Assert.Empty(Sw.Imported);
    }

    [Fact]
    public void A_file_that_is_not_what_its_extension_says_is_refused_before_importing()
    {
        string path = PathOf("block.stp");
        File.WriteAllText(path, "solid block\r\nendsolid block\r\n");
        var e = Fails(() => Import(new FileImportRequest { Path = path }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("path", e.Error.Details!["field"]);
        Assert.Contains("is not a STEP file", e.Message);
        Assert.Empty(Sw.Imported);
    }

    [Fact]
    public void Fewer_solids_than_the_file_holds_fail_and_the_import_is_closed()
    {
        Sw.ImportWith = _ => new OpenOutcome(Imports.Part("two", solids: 1, surfaces: 1), 0, 0);
        var e = Fails(() => Import(new FileImportRequest { Path = Step("two.step", solids: 2) }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("solid_bodies", e.Error.Details!["check"]);
        Assert.Contains("left two/Imported2 as surfaces", e.Message);
        Assert.Contains("was closed without saving", e.Message);
        Assert.Equal(new[] { "two" }, Sw.ClosedTitles);
        Assert.Empty(Sw.Docs);
        UsersPreferencesBack();
    }

    [Fact]
    public void Faults_and_surface_bodies_are_warnings()
    {
        var doc = Imports.Part("skin", solids: 1, surfaces: 1);
        doc.BodyCheckList[0] = new BodyCheck("Imported1", true, 2);
        Sw.ImportWith = _ => new OpenOutcome(doc, 0, 0);
        var result = Import(new FileImportRequest { Path = Step("skin.step") });
        Assert.Equal(1, result.SurfaceBodies);
        Assert.Contains("skin/Imported2 is a surface body; the file's solids may have come in as surfaces", result.Warnings);
        Assert.Contains("skin/Imported1 has 2 faults (IBody2.Check3); the geometry is the file's", result.Warnings);
    }

    [Fact]
    public void An_IGES_of_surfaces_needs_only_a_body()
    {
        var result = Import(new FileImportRequest { Path = IgesSurfaces("skin.igs", 6) });
        Assert.Equal(ImportFormat.Iges, result.Format);
        Assert.Equal(0, result.File.Solids);
        Assert.Equal(6, result.File.Surfaces);
        Assert.Equal("MM", result.File.Unit);
        Assert.Contains(result.Checks, c => c.StartsWith("the file has no solid, only 6 surfaces"));
    }

    [Fact]
    public void A_STEP_assembly_becomes_an_assembly_of_its_occurrences()
    {
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        var result = Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) });
        Assert.Equal(DocumentType.Assembly, result.Document.Type);
        Assert.Equal(2, result.Components);
        Assert.Equal(2, result.SolidBodies);
        Assert.Contains("pair_part1", result.Advice);
        Assert.Contains(result.Checks, c => c.StartsWith("2 components, nested ones included"));
    }

    [Fact]
    public void Components_sharing_one_part_count_its_bodies_once_as_the_file_does()
    {
        // 10.B live run: the pair's STEP holds one MANIFOLD_SOLID_BREP placed by two NEXT_ASSEMBLY_USAGE_OCCURRENCEs.
        Sw.ImportWith = _ => new OpenOutcome(Imports.AssemblyOfOnePart("pair", components: 2), 0, 0);
        var result = Import(new FileImportRequest { Path = Step("pair.step", solids: 1, occurrences: 2) });
        Assert.Equal(2, result.Components);
        Assert.Equal(1, result.SolidBodies);
        Assert.Contains(result.Checks, c => c.Contains("1 solid bodies") && c.Contains("each part once"));
    }

    [Theory]
    [InlineData("block1.SLDPRT")]
    [InlineData("BLOCK2")]
    public void An_open_document_named_like_a_product_is_refused_before_importing(string title)
    {
        // 10.B live run, SOLIDWORKS 2027 SP0: the pair's STEP names its part "block", and with block.SLDPRT open SOLIDWORKS
        // bound both components to that document instead of making the file's part.
        Sw.Track(FakeDocument.Part(title, PathOf(title.EndsWith(".SLDPRT") ? title : title + ".SLDPRT")));
        var e = Fails(() => Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("path", e.Error.Details!["field"]);
        Assert.Contains(title, e.Message);
        Assert.Contains("close it", e.Message);
        Assert.Empty(Sw.Imported);
    }

    [Fact]
    public void An_open_document_with_another_name_does_not_stop_the_import()
    {
        Sw.Track(FakeDocument.Part("blocky.SLDPRT", PathOf("blocky.SLDPRT")));
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        Assert.Equal(2, Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) }).Components);
    }

    /// <summary>
    /// An imported pair whose new parts SOLIDWORKS gave the path of an unrelated file of the same name, never saved there
    /// (10.B live run, 2027 SP0: "block" pointed at another run's block.SLDPRT while dirty and unsaved).
    /// </summary>
    FileImportResult ImportPairWithForeignPaths()
    {
        Sw.ImportWith = _ =>
        {
            var asm = Imports.Assembly("pair", components: 2);
            foreach (var part in asm.Asm!.Items.Select(c => c.Model).OfType<FakeDocument>())
                part.Document.Path = Path.Combine(Path.GetTempPath(), "someone-elses", part.Document.Title + ".SLDPRT");
            return new OpenOutcome(asm, 0, 0);
        };
        return Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) });
    }

    DocumentSaveResult SaveAs(string document, string path) =>
        Run(new DocumentSaveAsOperation(Services), new DocumentSaveAsRequest { Document = document, Path = path });

    [Fact]
    public void An_imported_assemblys_parts_count_as_never_saved_whatever_path_SOLIDWORKS_gives_them()
    {
        ImportPairWithForeignPaths();
        var e = Fails(() => SaveAs("pair", PathOf("pair.SLDASM")));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("pair_part1, pair_part2", e.Message);
        Assert.False(File.Exists(PathOf("pair.SLDASM")));
    }

    [Fact]
    public void Once_the_agent_saves_the_imported_parts_the_assembly_saves()
    {
        ImportPairWithForeignPaths();
        SaveAs("pair_part1", PathOf("pair_part1.SLDPRT"));
        SaveAs("pair_part2", PathOf("pair_part2.SLDPRT"));
        Assert.Equal(PathOf("pair.SLDASM"), SaveAs("pair", PathOf("pair.SLDASM")).Path);
    }

    [Fact]
    public void Closing_an_unsaved_import_forgets_its_parts_so_a_saved_reimport_can_be_saved_as()
    {
        // PR #71 review: import without save_as, close and discard, import again with save_as and folder, then save_as the
        // saved assembly elsewhere. The first import's titles must not make the second's saved parts count as never saved.
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) });
        Assert.True(Services.Runtime.ImportedParts.Contains("pair_part1"));
        Run(new DocumentCloseOperation(Services), new DocumentCloseRequest { Document = "pair", Discard = true });
        Assert.False(Services.Runtime.ImportedParts.Contains("pair_part1"));
        Assert.False(Services.Runtime.ImportedParts.Contains("pair_part2"));

        string parts = PathOf("parts");
        Directory.CreateDirectory(parts);
        var saved = Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2), SaveAs = PathOf("pair.SLDASM"), Folder = parts });
        Assert.Equal(PathOf("pair2.SLDASM"), SaveAs(saved.Document.Title, PathOf("pair2.SLDASM")).Path);
    }

    [Fact]
    public void Save_as_forgets_the_titles_of_the_parts_it_saves()
    {
        // A title left from an earlier import must not outlive the part file.import itself saves under that title.
        Services.Runtime.ImportedParts.Add("pair_part1");
        Services.Runtime.ImportedParts.Add("pair_part2");
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2), SaveAs = PathOf("pair.SLDASM") });
        Assert.False(Services.Runtime.ImportedParts.Contains("pair_part1"));
        Assert.False(Services.Runtime.ImportedParts.Contains("pair_part2"));
    }

    [Fact]
    public void A_failed_save_deletes_the_part_files_it_wrote_so_a_retry_into_the_folder_is_not_taken()
    {
        string parts = PathOf("parts");
        Directory.CreateDirectory(parts);
        FakeDocument? second = null;
        Sw.ImportWith = _ =>
        {
            var asm = Imports.Assembly("pair", components: 2);
            second = (FakeDocument)asm.Asm!.Items[1].Model!;
            second.FailNextSave = new SaveOutcome(false, 1, 0);
            return new OpenOutcome(asm, 0, 0);
        };
        var request = new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2), SaveAs = PathOf("pair.SLDASM"), Folder = parts };
        var e = Fails(() => Import(request));
        Assert.Contains("closed without saving", e.Message);
        Assert.False(File.Exists(Path.Combine(parts, "pair_part1.SLDPRT")));
        Assert.False(File.Exists(Path.Combine(parts, "pair_part2.SLDPRT")));
        Assert.False(File.Exists(PathOf("pair.SLDASM")));
        Assert.Equal(new object?[] { Path.Combine(parts, "pair_part1.SLDPRT") }, ((System.Collections.Generic.IEnumerable<object?>)e.Error.Details!["deleted"]!).ToArray());

        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        Assert.Equal(3, Import(request).Saved.Count);
    }

    [Fact]
    public void Parts_given_one_untrusted_path_still_count_their_bodies_each()
    {
        // Live fix 8: SOLIDWORKS can give a never-saved imported part the path of an unrelated file. Two parts given the
        // same such path are still two parts, each with its body.
        Sw.ImportWith = _ =>
        {
            var asm = Imports.Assembly("pair", components: 2);
            foreach (var part in asm.Asm!.Items.Select(c => c.Model).OfType<FakeDocument>())
                part.Document.Path = Path.Combine(Path.GetTempPath(), "someone-elses", "block.SLDPRT");
            return new OpenOutcome(asm, 0, 0);
        };
        var result = Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) });
        Assert.Equal(2, result.SolidBodies);
    }

    /// <summary>Two VERTEX_POINTs, at the origin and at (x, y, z) in the file's unit.</summary>
    static string Vertices(double x, double y, double z) => FormattableString.Invariant(
        $"#400 = CARTESIAN_POINT ( 'NONE', ( 0.0, 0.0, 0.0 ) ) ;\r\n#401 = CARTESIAN_POINT ( 'NONE', ( {x}, {y}, {z} ) ) ;\r\n#402 = VERTEX_POINT ( 'NONE', #400 ) ;\r\n#403 = VERTEX_POINT ( 'NONE', #401 ) ;\r\n");

    [Fact]
    public void A_part_whose_box_holds_the_files_vertices_passes_and_says_so()
    {
        var result = Import(new FileImportRequest { Path = Step("block.step", extra: Vertices(60, 40, 20)) });
        Assert.Contains(result.Checks, c => c.Contains("the file's vertices") && c.Contains("(60, 40, 20) mm"));
    }

    [Fact]
    public void A_part_smaller_than_the_files_vertices_fails_as_a_unit_not_taken()
    {
        // A file in inches read as millimetres comes in 25.4 times too small: its vertices lie outside the part's box.
        var e = Fails(() => Import(new FileImportRequest { Path = Step("block.step", extra: Vertices(60 * 25.4, 40 * 25.4, 20 * 25.4)) }));
        Assert.Equal("box", e.Error.Details!["check"]);
        Assert.Contains("closed without saving", e.Message);
    }

    [Fact]
    public void A_shared_part_with_fewer_bodies_than_the_file_still_fails()
    {
        Sw.ImportWith = _ => new OpenOutcome(Imports.AssemblyOfOnePart("pair", components: 2), 0, 0);
        var e = Fails(() => Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) }));
        Assert.Equal("solid_bodies", e.Error.Details!["check"]);
    }

    [Fact]
    public void An_assembly_missing_a_component_fails()
    {
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 1), 0, 0);
        var e = Fails(() => Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2) }));
        Assert.Equal("components", e.Error.Details!["check"]);
        Assert.Equal("2", e.Error.Details["expected"]);
    }

    [Fact]
    public void Save_as_saves_a_part_and_the_document_follows_it()
    {
        string saveAs = PathOf("block.SLDPRT");
        var result = Import(new FileImportRequest { Path = Step("block.step"), SaveAs = saveAs });
        Assert.Equal(saveAs, result.Document.Path);
        Assert.False(result.Document.Dirty);
        Assert.Equal(saveAs, result.Saved.Single().Path);
        Assert.Null(result.Advice);
        Assert.True(File.Exists(saveAs));
        Assert.True(Services.Runtime.Owned.Contains(saveAs));
    }

    [Fact]
    public void Save_as_saves_an_assemblys_parts_first_into_the_folder()
    {
        string parts = PathOf("parts");
        Directory.CreateDirectory(parts);
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        var result = Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2), SaveAs = PathOf("pair.SLDASM"), Folder = parts });
        Assert.Equal(new[] { Path.Combine(parts, "pair_part1.SLDPRT"), Path.Combine(parts, "pair_part2.SLDPRT"), PathOf("pair.SLDASM") }, result.Saved.Select(s => s.Path).ToArray());
    }

    [Fact]
    public void A_component_file_that_exists_is_refused_before_importing()
    {
        File.WriteAllText(PathOf("block2.SLDPRT"), "the user's");
        var e = Fails(() => Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2), SaveAs = PathOf("pair.SLDASM") }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("folder", e.Error.Details!["field"]);
        Assert.Contains("block2.SLDPRT", e.Message);
        Assert.Empty(Sw.Imported);
        Assert.Equal("the user's", File.ReadAllText(PathOf("block2.SLDPRT")));
    }

    [Theory]
    [InlineData("pair.SLDPRT", null, "save_as")]
    [InlineData(null, "parts", "folder")]
    public void Save_as_of_the_wrong_kind_and_folder_without_it_are_refused(string? saveAs, string? folder, string field)
    {
        var e = Fails(() => Import(new FileImportRequest { Path = Step("pair.step", solids: 2, occurrences: 2), SaveAs = saveAs == null ? null : PathOf(saveAs), Folder = folder == null ? null : PathOf(folder) }));
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.Empty(Sw.Imported);
    }

    [Fact]
    public void SOLIDWORKS_importing_nothing_is_operation_failed_with_the_files_counts()
    {
        Sw.ImportWith = _ => new OpenOutcome(null, 0, 0);
        var e = Fails(() => Import(new FileImportRequest { Path = Step("block.step") }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("imported nothing", e.Message);
        Assert.Contains("1 solid B-reps", e.Message);
        Sw.ImportWith = _ => new OpenOutcome(null, 1024, 0);
        Assert.Contains("swInvalidFileTypeError", Fails(() => Import(new FileImportRequest { Path = Step("block.step") })).Message);
        UsersPreferencesBack();
    }

    [Fact]
    public void A_command_the_user_has_open_stops_it_before_anything_is_imported()
    {
        Sw.OpenCommandTitle = "Extrude";
        var e = Fails(() => Import(new FileImportRequest { Path = Step("block.step") }));
        Assert.Equal(ErrorCode.Busy, e.Code);
        Assert.Equal("user_editing", e.Error.Details!["reason"]);
        Assert.Empty(Sw.Imported);
    }
}
