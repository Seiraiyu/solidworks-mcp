using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>
/// The model I/O suite's reference cases (design 1125, Testing; plan 10.C, cases 20 to 27). Case 20 makes its own files
/// in refs\ under the run's scratch folder (a plate, an assembly of it, an assembly of that, a drawing of the plate, a
/// part derived from it, and an assembly whose part sits in a subfolder) and closes them, so later cases read them from
/// disk; the cases that open one close it again, pass or fail. Files are moved and copied here, never through SOLIDWORKS.
/// </summary>
public sealed partial class ModelIoSuite
{
    string Refs(string name) => Path.Combine(_run.Guard.ScratchDirectory, "refs", name);

    async Task<T> Timed<T>(string key, Func<Task<T>> call)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await call();
        Made[key + "_ms"] = clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);
        return result;
    }

    Task<FileReferencesResult> References(string key, FileReferencesRequest request) =>
        Timed(key, () => Call<FileReferencesRequest, FileReferencesResult>(request));

    Task<FileWhereUsedResult> WhereUsed(string key, FileWhereUsedRequest request) =>
        Timed(key, () => Call<FileWhereUsedRequest, FileWhereUsedResult>(request));

    async Task<List<string>> OpenPaths() => (await _run.AddinStateAsync()).Documents.Select(d => d.Path ?? d.Title).ToList();

    static string Listed(FileReferencesResult r) =>
        string.Join("; ", r.References.Select(x => $"L{x.Level} {WireNames.ForEnum(x.Kind)} {Path.GetFileName(x.Stored)} {WireNames.ForEnum(x.State)}{(x.Resolved != null && x.State == FileReferenceState.Substituted ? " -> " + x.Resolved : "")}{(x.Feature != null ? $" ({x.Feature}, {x.Status})" : "")}"));

    static string Users(FileWhereUsedResult r) =>
        string.Join("; ", r.Users.Select(u => $"{Path.GetFileName(u.File)} {WireNames.ForEnum(u.Via)} {WireNames.ForEnum(u.Match)}{(u.Via == WhereUsedVia.Through ? " via " + string.Join(" > ", u.Chain.Select(Path.GetFileName)) : "")}"));

    [SkippableFact, Step(20)]
    public Task The_reference_files_are_made_and_closed() => _run.CaseAsync(20, "refs\\: a 60 x 40 x 20 mm plate, sub.SLDASM of it, top.SLDASM of sub, plate.SLDDRW of it, derived.SLDPRT inserting it (InsertPart3 through api.call), and moved\\asm.SLDASM of moved\\parts\\p.SLDPRT; all saved and closed", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        Directory.CreateDirectory(Refs(@"moved\parts"));
        string Mine(string name)
        {
            string path = Refs(name);
            _run.Guard.Created(path);
            return path;
        }
        string plate = Mine("plate.SLDPRT"), sub = Mine("sub.SLDASM"), top = Mine("top.SLDASM"), drawing = Mine("plate.SLDDRW"), derived = Mine("derived.SLDPRT");
        string asm = Mine(@"moved\asm.SLDASM"), p = Mine(@"moved\parts\p.SLDPRT");
        await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = plate, XMm = 60, YMm = 40, ZMm = 20 });
        foreach (var (assembly, part) in new[] { (sub, plate), (top, sub) })
        {
            await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = assembly });
            await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = assembly, Path = part });
            await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = assembly });
        }
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest
        {
            Type = DocumentType.Drawing, Path = drawing,
            Sheet = new SheetSetup { Size = SheetSize.A3, Orientation = SheetOrientation.Landscape, Scale = new ScaleRatio(1, 1), Projection = Projection.ThirdAngle },
        });
        await Call<ViewCreateRequest, ViewResult>(new ViewCreateRequest { Document = drawing, Model = plate, Orientation = "front", At = new SheetPoint(150, 150) });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = drawing });
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Part, Path = derived });
        // swInsertPartImportSolids (1): the plate's solid, as a base part feature.
        await Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "document", Document = derived, Member = "InsertPart3", Args = new List<object?> { plate, 1, "" } });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = derived });
        await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = p, XMm = 10, YMm = 10, ZMm = 10 });
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = asm });
        await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = asm, Path = p });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = asm });
        foreach (string doc in new[] { top, sub, drawing, derived, asm, plate, p })
        {
            if ((await OpenPaths()).Any(o => string.Equals(o, doc, StringComparison.OrdinalIgnoreCase)))
                await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = doc });
        }
        var open = await OpenPaths();
        Assert.DoesNotContain(open, o => o.StartsWith(Refs(""), StringComparison.OrdinalIgnoreCase));
        File.WriteAllText(Refs("broken.SLDASM"), "not a SOLIDWORKS file");
        return $"made and closed {string.Join(", ", new[] { plate, sub, top, drawing, derived, asm, p }.Select(Path.GetFileName))}; broken.SLDASM written as text";
    });

    [SkippableFact, Step(21)]
    public Task A_closed_assembly_is_read_without_opening_it() => _run.CaseAsync(21, "file.references of the closed top.SLDASM: sub.SLDASM (level 1) and plate.SLDPRT (level 2), components, found, not loaded; nothing opened; nested false gives level 1 only", async () =>
    {
        var before = await OpenPaths();
        var result = await References("references_closed", new FileReferencesRequest { Path = Refs("top.SLDASM") });
        Assert.False(result.Open);
        Assert.Equal(new[] { (Refs("sub.SLDASM"), 1), (Refs("plate.SLDPRT"), 2) }, result.References.Select(r => (r.Stored, r.Level)).ToArray());
        Assert.All(result.References, r => Assert.Equal((FileReferenceKind.Component, FileReferenceState.Found, false), (r.Kind, r.State, r.Loaded)));
        Assert.Equal(before, await OpenPaths());
        var flat = await Call<FileReferencesRequest, FileReferencesResult>(new FileReferencesRequest { Path = Refs("top.SLDASM"), Nested = false });
        Assert.Single(flat.References);
        return Listed(result) + $"; {Made["references_closed_ms"]} ms";
    });

    [SkippableFact, Step(22)]
    public Task An_open_assembly_and_drawing_list_their_files() => _run.CaseAsync(22, "file.references of case 2's open pair.SLDASM: block.SLDPRT, a component, found and loaded, equal to assembly.components' files; of its open block.SLDDRW: block.SLDPRT as drawing_model, equal to drawing.read's models", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        // Case 13 closes the pair, the block and the drawing before importing the pair's STEP (10.C live run): open them again.
        await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = Assembly });
        await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = Drawing });
        var pair = await References("references_open", new FileReferencesRequest { Document = Assembly });
        Assert.True(pair.Open);
        var block = Assert.Single(pair.References, r => r.Level == 1);
        Assert.Equal((FileReferenceKind.Component, FileReferenceState.Found, true), (block.Kind, block.State, block.Loaded));
        Assert.Equal(Block, block.Resolved, StringComparer.OrdinalIgnoreCase);
        var drawing = await Call<FileReferencesRequest, FileReferencesResult>(new FileReferencesRequest { Document = Drawing });
        var model = Assert.Single(drawing.References);
        Assert.Equal((FileReferenceKind.DrawingModel, FileReferenceState.Found), (model.Kind, model.State));
        Assert.Contains(drawing.Checks, c => c.Contains("drawing.read"));
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = Drawing, Discard = true });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = Assembly, Discard = true });
        return $"pair: {Listed(pair)}; drawing: {Listed(drawing)}; {string.Join("; ", pair.Checks.Concat(drawing.Checks))}";
    });

    [SkippableFact, Step(23)]
    public Task A_derived_parts_base_part_is_external() => _run.CaseAsync(23, "file.references of derived.SLDPRT: closed, plate.SLDPRT external with external_note; opened, plate.SLDPRT external with its feature and status; closed again", () => ClosingImports(async () =>
    {
        var closed = await References("references_derived_closed", new FileReferencesRequest { Path = Refs("derived.SLDPRT") });
        var onDisk = Assert.Single(closed.References);
        Assert.Equal((FileReferenceKind.External, FileReferenceState.Found), (onDisk.Kind, onDisk.State));
        Assert.Null(onDisk.Feature);
        Assert.NotNull(closed.ExternalNote);
        await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = Refs("derived.SLDPRT") });
        var open = await References("references_derived_open", new FileReferencesRequest { Document = Refs("derived.SLDPRT") });
        var external = Assert.Single(open.References, r => r.Level == 1);
        Assert.Equal(FileReferenceKind.External, external.Kind);
        Assert.Equal(Refs("plate.SLDPRT"), external.Stored, StringComparer.OrdinalIgnoreCase);
        Assert.NotNull(external.Feature);
        Assert.NotNull(external.Status);
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = Refs("derived.SLDPRT"), Discard = true });
        return $"closed: {Listed(closed)}; open: {Listed(open)}";
    }));

    [SkippableFact, Step(24)]
    public Task A_part_moved_away_is_missing_then_substituted_beside_the_assembly() => _run.CaseAsync(24, "moved\\parts\\p.SLDPRT renamed away: file.references of moved\\asm.SLDASM lists it missing; moved beside the assembly: substituted by moved\\p.SLDPRT on disk; once the assembly is open, found at moved\\p.SLDPRT (SOLIDWORKS answers the loaded path); closed", () => ClosingImports(async () =>
    {
        string asm = Refs(@"moved\asm.SLDASM"), stored = Refs(@"moved\parts\p.SLDPRT"), beside = Refs(@"moved\p.SLDPRT");
        File.Move(stored, stored + ".away");
        var missing = await References("references_missing", new FileReferencesRequest { Path = asm });
        var gone = Assert.Single(missing.References);
        Assert.Equal((FileReferenceState.Missing, (string?)null), (gone.State, gone.Resolved));
        Assert.Equal(stored, gone.Stored, StringComparer.OrdinalIgnoreCase);
        File.Move(stored + ".away", beside);
        var moved = await Call<FileReferencesRequest, FileReferencesResult>(new FileReferencesRequest { Path = asm });
        var sub = Assert.Single(moved.References);
        Assert.Equal(FileReferenceState.Substituted, sub.State);
        Assert.Equal(beside, sub.Resolved, StringComparer.OrdinalIgnoreCase);
        await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = asm });
        var open = await Call<FileReferencesRequest, FileReferencesResult>(new FileReferencesRequest { Document = asm });
        var inMemory = Assert.Single(open.References, r => r.Level == 1);
        // Once open, SOLIDWORKS 2027 SP0 answers the loaded path for the file's stored one too (10.C diagnostic pass):
        // the substitution is document.open's to report, and the open assembly's reference reads as found.
        Assert.Equal((FileReferenceState.Found, true), (inMemory.State, inMemory.Loaded));
        Assert.Equal(beside, inMemory.Stored, StringComparer.OrdinalIgnoreCase);
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = asm, Discard = true });
        return $"missing: {Listed(missing)}; on disk: {Listed(moved)}; open: {Listed(open)}";
    }));

    [SkippableFact, Step(25)]
    public Task Where_used_finds_direct_users_one_through_a_subassembly_and_one_by_name() => _run.CaseAsync(25, "file.where_used of refs\\plate.SLDPRT: derived.SLDPRT, plate.SLDDRW and sub.SLDASM direct, top.SLDASM through sub; broken.SLDASM unreadable; complete; of moved\\p.SLDPRT: asm.SLDASM by same_name", async () =>
    {
        var plate = await WhereUsed("where_used", new FileWhereUsedRequest { Path = Refs("plate.SLDPRT") });
        Assert.True(plate.Complete);
        Assert.Equal(new[] { "derived.SLDPRT", "plate.SLDDRW", "sub.SLDASM" },
            plate.Users.Where(u => u.Via == WhereUsedVia.Direct).Select(u => Path.GetFileName(u.File)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray());
        var top = Assert.Single(plate.Users, u => u.Via == WhereUsedVia.Through);
        Assert.Equal(new[] { "top.SLDASM", "sub.SLDASM", "plate.SLDPRT" }, top.Chain.Select(Path.GetFileName).ToArray());
        Assert.Equal("broken.SLDASM", Path.GetFileName(Assert.Single(plate.Unreadable).File));
        var p = await Call<FileWhereUsedRequest, FileWhereUsedResult>(new FileWhereUsedRequest { Path = Refs(@"moved\p.SLDPRT") });
        var byName = Assert.Single(p.Users);
        Assert.Equal(("asm.SLDASM", WhereUsedMatch.SameName), (Path.GetFileName(byName.File), byName.Match));
        return $"plate: {Users(plate)}; unreadable {plate.Unreadable[0].Reason}; {plate.FilesRead} read in {plate.ElapsedMs} ms; p: {Users(p)}";
    });

    [SkippableFact, Step(26)]
    public Task Where_used_over_a_thousand_files_stops_at_max_files_and_reports_its_time_per_file() => _run.CaseAsync(26, "refs\\many\\: 1000 copies of sub.SLDASM and broken.SLDASM; file.where_used of plate.SLDPRT there with max_files 300: complete false, stopped_by max_files, 300 files tried, 700 not reached; with max_files 1000: 1000 users, 1 unreadable, complete; ms per file reported", async () =>
    {
        string many = Refs("many");
        Directory.CreateDirectory(many);
        for (int i = 0; i < 1000; i++) File.Copy(Refs("sub.SLDASM"), Path.Combine(many, $"sub-{i:0000}.SLDASM"), overwrite: true);
        File.Copy(Refs("broken.SLDASM"), Path.Combine(many, "broken.SLDASM"), overwrite: true);
        var part = await WhereUsed("where_used_300", new FileWhereUsedRequest { Path = Refs("plate.SLDPRT"), Folders = new List<string> { many }, MaxFiles = 300 });
        Assert.False(part.Complete);
        Assert.Equal("max_files", part.StoppedBy);
        Assert.Equal(300, part.FilesRead + part.Unreadable.Count);
        Assert.Equal(1001 - 300, part.FilesNotReached);
        var all = await WhereUsed("where_used_1001", new FileWhereUsedRequest { Path = Refs("plate.SLDPRT"), Folders = new List<string> { many }, MaxFiles = 1001 });
        Assert.True(all.Complete, $"stopped by {all.StoppedBy} after {all.FilesRead} files");
        Assert.Equal(1000, all.Users.Count);
        Assert.Single(all.Unreadable);
        Made["ms_per_file"] = all.MsPerFile.ToString("0.00", CultureInfo.InvariantCulture);
        return $"300: {part.FilesRead} read, {part.Unreadable.Count} unreadable, {part.FilesNotReached} not reached, {part.ElapsedMs} ms; 1001: {all.Users.Count} users, {all.FilesRead} read in {all.ElapsedMs} ms, {all.MsPerFile:0.00} ms per file";
    });

    [SkippableFact, Step(27)]
    public Task The_reference_cases_left_nothing_behind() => _run.CaseAsync(27, "after the reference cases: no dialog, no document but the suite's own open; each call's time and the scan's ms per file, for the tool description and the file family's deadline", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        Assert.Null((await _run.AddinStateAsync()).Dialog);
        return string.Join(", ", Made.Where(m => m.Key.StartsWith("references_", StringComparison.Ordinal) || m.Key.StartsWith("where_used", StringComparison.Ordinal) || m.Key == "ms_per_file")
            .Select(m => $"{m.Key} {m.Value}"));
    });
}
