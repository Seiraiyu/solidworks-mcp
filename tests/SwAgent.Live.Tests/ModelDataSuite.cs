using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SwAgent.Client;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>The model-data suite's run: its own id (…-model-data-suite), directory, scratch directory and report.</summary>
public sealed class ModelDataSuiteRun : LiveRun
{
    public ModelDataSuiteRun()
        : base("model-data-suite")
    {
    }
}

/// <summary>
/// The model-data live suite (design 1123, Testing; plan 9.A covers custom properties, cases 1 to 6, and the closing case
/// 100; plan 9.B materials, cases 7 to 11; plans 9.C and 9.D add equations and appearances between them). Every case drives seiraiyu2's SOLIDWORKS
/// through SwAgent.Client exactly as swmcp serve does, in [Step] order, and checks values exactly. It builds its own
/// documents in its scratch directory, records each before creating it, never ends SOLIDWORKS, stops the run if a
/// document it did not create is open, and closes everything it made at the end. Skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class ModelDataSuite : IClassFixture<ModelDataSuiteRun>
{
    readonly LiveRun _run;

    public ModelDataSuite(ModelDataSuiteRun run)
    {
        _run = run;
    }

    Supervisor Sw => _run.Supervisor;

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        Sw.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    static async Task<SwAgentException> Refused(Func<Task> call) => await Assert.ThrowsAsync<SwAgentException>(call);

    /// <summary>A scratch path for a new document, recorded as this run's before anything creates it.</summary>
    string New(string name, string extension)
    {
        string path = _run.Guard.NewScratchPath(name, extension);
        _run.Guard.Created(path);
        return path;
    }

    /// <summary>The 40 x 20 x 10 mm block every property case uses, made by case 2 with a second configuration, Long.</summary>
    static string? _block;

    Task<PropertyChangeResult> Set(string document, string? configuration, params (string Name, string Value, CustomPropertyType Type)[] properties) =>
        Call<PropertySetRequest, PropertyChangeResult>(new PropertySetRequest
        {
            Document = document,
            Configuration = configuration,
            Properties = properties.Select(p => new CustomPropertyValue { Name = p.Name, Value = p.Value, Type = p.Type }).ToList(),
        });

    Task<PropertyListResult> List(string document, string? configuration = null, bool all = false) =>
        Call<PropertyListRequest, PropertyListResult>(new PropertyListRequest { Document = document, Configuration = configuration, AllConfigurations = all ? true : (bool?)null });

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_nothing_of_the_owners_open() => _run.CaseAsync(1, "SOLIDWORKS ready, only the suite's documents open, diagnostics on", async () =>
    {
        await _run.PrepareSolidWorksAsync();
        var clock = Stopwatch.StartNew();
        SessionStatusResult status;
        while (true)
        {
            try
            {
                status = await Sw.CallAsync<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest(), TimeSpan.FromSeconds(60));
                break;
            }
            catch (SwAgentException e) when ((e.Code == ErrorCode.SwStarting || e.Code == ErrorCode.Busy) && clock.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(2000);
            }
        }
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        try
        {
            await Call<DiagSleepRequest, DiagSleepResult>(new DiagSleepRequest { Ms = 1 });
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument)
        {
            throw _run.Stop("diagnostic operations are off in this add-in load, although addin.state said they were on; rerun, and report it: " + e.Message);
        }
        _run.SwRevision = status.SwRevision;
        _run.AddinVersion = status.AddinVersion;
        Assert.Equal(Protocol.Version, status.ProtocolVersion);
        Assert.True(state.PreferencesApplied, "the automation preferences are not applied");
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}, protocol {status.ProtocolVersion}";
    });

    [SkippableFact, Step(2)]
    public Task Typed_properties_land_in_the_file_and_in_each_configuration() => _run.CaseAsync(2, "property.set typed on the file and two configurations; property.list all; the active configuration unchanged", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("block", ".SLDPRT"), XMm = 40, YMm = 20, ZMm = 10 });
        _block = block.Path!;
        await Call<ConfigurationAddRequest, ConfigurationResult>(new ConfigurationAddRequest { Document = _block, Name = "Long" });
        var file = await Set(_block, null, ("PartNo", "BLK-001", CustomPropertyType.Text), ("Revision", "3", CustomPropertyType.Number),
            ("Length", "12.5", CustomPropertyType.Number), ("Released", "2026-12-02", CustomPropertyType.Date), ("Purchased", "no", CustomPropertyType.YesNo));
        await Set(_block, "Long", ("Description", "long block", CustomPropertyType.Text));
        await Set(_block, "Default", ("Description", "block", CustomPropertyType.Text));
        var all = await List(_block, all: true);
        Assert.Equal(new string?[] { null, "Default", "Long" }, all.Scopes.Select(s => s.Configuration));
        var own = all.Scopes[0].Properties;
        Assert.Equal(new[] { CustomPropertyType.Text, CustomPropertyType.Number, CustomPropertyType.Number, CustomPropertyType.Date, CustomPropertyType.YesNo }, own.Select(p => p.Type));
        Assert.Equal("block", Assert.Single(all.Scopes[1].Properties).Value);
        Assert.Equal("long block", Assert.Single(all.Scopes[2].Properties).Value);
        var active = await Call<ConfigurationListRequest, ConfigurationListResult>(new ConfigurationListRequest { Document = _block });
        Assert.Equal("Long", active.Active);
        string released = own.Single(p => p.Name == "Released").Value, length = own.Single(p => p.Name == "Length").Value;
        return $"5 typed file properties and one per configuration; the date reads back as '{released}', 12.5 as '{length}'; Long still active; {file.Change.Changed.Count} changes recorded";
    });

    [SkippableFact, Step(3)]
    public Task Links_resolve_to_the_property_and_the_mass() => _run.CaseAsync(3, "$PRP and SW-Mass links resolve (Get2 on 2027)", async () =>
    {
        Skip.If(_block == null, "case 2 made no block");
        string name = Path.GetFileName(_block!);
        var r = await Set(_block!, null, ("Title", "$PRP:\"PartNo\" block", CustomPropertyType.Text), ("Weight", $"\"SW-Mass@{name}\"", CustomPropertyType.Text));
        var title = r.Scope.Properties.Single(p => p.Name == "Title");
        Assert.Equal("BLK-001 block", title.Resolved);
        Assert.True(title.Linked);
        var weight = r.Scope.Properties.Single(p => p.Name == "Weight");
        var mass = await Call<ModelMassRequest, ModelMassResult>(new ModelMassRequest { Document = _block });
        var number = Regex.Match(weight.Resolved, "-?[0-9]+([.,][0-9]+)?");
        Assert.True(number.Success, $"Weight resolved to '{weight.Resolved}'");
        double grams = double.Parse(number.Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        Assert.True(Math.Abs(grams - mass.MassG) <= Math.Max(0.01, 1e-3 * mass.MassG), $"Weight resolved to {grams}, model.mass says {mass.MassG} g");
        return $"Title '{title.Resolved}', Weight '{weight.Resolved}' for {mass.MassG:0.###} g";
    });

    [SkippableFact, Step(4)]
    public Task A_deleted_property_is_gone_and_an_unknown_one_deletes_nothing() => _run.CaseAsync(4, "property.delete; an unknown name refused with nothing deleted", async () =>
    {
        Skip.If(_block == null, "case 2 made no block");
        var refused = await Refused(() => Call<PropertyDeleteRequest, PropertyChangeResult>(new PropertyDeleteRequest { Document = _block, Names = { "Purchased", "NoSuch" } }));
        Assert.Equal(ErrorCode.InvalidArgument, refused.Code);
        Assert.Contains((await List(_block!)).Scopes[0].Properties, p => p.Name == "Purchased");
        var r = await Call<PropertyDeleteRequest, PropertyChangeResult>(new PropertyDeleteRequest { Document = _block, Names = { "Purchased" } });
        Assert.DoesNotContain(r.Scope.Properties, p => p.Name == "Purchased");
        Assert.Contains(r.Scope.Properties, p => p.Name == "PartNo" && p.Value == "BLK-001");
        return $"Purchased deleted; {r.Scope.Properties.Count} file properties left; NoSuch refused: {refused.Message}";
    });

    [SkippableFact, Step(5)]
    public Task An_assembly_takes_file_and_configuration_properties() => _run.CaseAsync(5, "property.set on an assembly's file and its Default configuration", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var made = await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New("stand", ".SLDASM") });
        string asm = made.Document.Path!;
        await Set(asm, null, ("PartNo", "STD-001", CustomPropertyType.Text));
        await Set(asm, "Default", ("Description", "stand", CustomPropertyType.Text));
        var all = await List(asm, all: true);
        Assert.Equal("STD-001", all.Scopes[0].Properties.Single(p => p.Name == "PartNo").Value);
        Assert.Equal("stand", all.Scopes.Single(s => s.Configuration == "Default").Properties.Single(p => p.Name == "Description").Value);
        return $"{Path.GetFileName(asm)}: PartNo on the file, Description on Default";
    });

    [SkippableFact, Step(6)]
    public Task A_drawing_takes_its_own_properties_as_drawing_properties_reads_them() => _run.CaseAsync(6, "property.set on a drawing equals drawing.properties; configuration refused", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var made = await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Drawing, Path = New("sheet", ".SLDDRW") });
        string drawing = made.Document.Path!;
        await Set(drawing, null, ("Title", "BLOCK", CustomPropertyType.Text), ("DrawnBy", "agent", CustomPropertyType.Text));
        var old = await Call<DrawingPropertiesRequest, DrawingPropertiesResult>(new DrawingPropertiesRequest { Document = drawing });
        Assert.Equal("BLOCK", old.Properties.Single(p => p.Name == "Title").Value);
        Assert.Equal("agent", old.Properties.Single(p => p.Name == "DrawnBy").Value);
        Assert.Equal(ErrorCode.InvalidArgument, (await Refused(() => List(drawing, "Default"))).Code);
        return $"{Path.GetFileName(drawing)}: Title and DrawnBy read the same through drawing.properties";
    });

    /// <summary>The 40 x 20 x 10 mm block the material cases use, made by case 8 with a second configuration, Long (active).</summary>
    static string? _mblock;

    Task<MaterialSetResult> SetMaterial(string document, string material, string? database = null, List<string>? configurations = null, List<string>? bodies = null) =>
        Call<MaterialSetRequest, MaterialSetResult>(new MaterialSetRequest { Document = document, Material = material, Database = database, Configurations = configurations, Bodies = bodies });

    Task<MaterialGetResult> GetMaterial(string document) => Call<MaterialGetRequest, MaterialGetResult>(new MaterialGetRequest { Document = document });

    static void Near(double expected, double actual, string what) =>
        Assert.True(Math.Abs(expected - actual) <= 1e-6 * Math.Max(1, Math.Abs(expected)), $"{what}: expected {expected}, got {actual}");

    /// <summary>The number of grams in a resolved "SW-Mass@…" property (63.20).</summary>
    static double Grams(string resolved)
    {
        var number = Regex.Match(resolved, "-?[0-9]+([.,][0-9]+)?");
        Assert.True(number.Success, $"no number in '{resolved}'");
        return double.Parse(number.Value.Replace(',', '.'), CultureInfo.InvariantCulture);
    }

    [SkippableFact, Step(7)]
    public Task The_databases_list_AISI_1020_at_7900() => _run.CaseAsync(7, "material.list: AISI 1020 in solidworks materials (Steel, 7900 kg/m³); every database read", async () =>
    {
        var all = await Call<MaterialListRequest, MaterialListResult>(new MaterialListRequest());
        var r = await Call<MaterialListRequest, MaterialListResult>(new MaterialListRequest { Match = "AISI 1020" });
        var aisi = r.Materials.Single(m => m.Name == "AISI 1020");
        Assert.Equal("Steel", aisi.Classification);
        Assert.Equal(7900.0, aisi.DensityKgM3);
        Assert.True(string.Equals("solidworks materials", aisi.Database, StringComparison.OrdinalIgnoreCase), $"AISI 1020 is in {aisi.Database}");
        // 9.B live run: SOLIDWORKS 2027 lists its own Custom Materials.sldmat beside 2026's; both are read.
        Assert.True(all.Unreadable.Count == 0, "unreadable: " + string.Join("; ", all.Unreadable.Select(u => $"{u.Path}: {u.Reason}")));
        return $"{all.Materials.Count} materials in {all.Databases.Count} databases ({string.Join("; ", all.Databases)}); AISI 1020 in '{aisi.Database}'";
    });

    [SkippableFact, Step(8)]
    public Task One_configuration_weighs_63_2_g_in_AISI_1020_and_the_other_keeps_its_material() => _run.CaseAsync(8,
        "material.set AISI 1020 on Long (active): 63.2 g, Default unchanged; 6061 Alloy on Default without activating it: 21.6 g once active", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("mblock", ".SLDPRT"), XMm = 40, YMm = 20, ZMm = 10 });
        _mblock = block.Path!;
        await Call<ConfigurationAddRequest, ConfigurationResult>(new ConfigurationAddRequest { Document = _mblock, Name = "Long" });
        string? defaultBefore = (await GetMaterial(_mblock)).Configurations.Single(c => c.Configuration == "Default").Material;
        var steel = await SetMaterial(_mblock, "AISI 1020", configurations: new List<string> { "Long" });
        Assert.Equal(new[] { "Long" }, steel.MassChecked);
        Near(63.2, steel.MassAfterG, "Long's mass in AISI 1020");
        var mass = await Call<ModelMassRequest, ModelMassResult>(new ModelMassRequest { Document = _mblock });
        Near(63.2, mass.MassG, "model.mass in Long");
        Assert.Equal("AISI 1020", mass.Material);
        Assert.Equal(defaultBefore, (await GetMaterial(_mblock)).Configurations.Single(c => c.Configuration == "Default").Material);
        var alloy = await SetMaterial(_mblock, "6061 Alloy", configurations: new List<string> { "Default" });
        Assert.Empty(alloy.MassChecked);
        var get = await GetMaterial(_mblock);
        var dflt = get.Configurations.Single(c => c.Configuration == "Default");
        var lng = get.Configurations.Single(c => c.Configuration == "Long");
        Assert.Equal(("6061 Alloy", false), (dflt.Material, dflt.Active));
        Assert.Equal(("AISI 1020", true), (lng.Material, lng.Active));
        // Weigh Default the only way SOLIDWORKS allows: make it active, read model.mass, and make Long active again.
        await Call<ConfigurationActivateRequest, ConfigurationResult>(new ConfigurationActivateRequest { Document = _mblock, Name = "Default" });
        var defaultMass = await Call<ModelMassRequest, ModelMassResult>(new ModelMassRequest { Document = _mblock });
        await Call<ConfigurationActivateRequest, ConfigurationResult>(new ConfigurationActivateRequest { Document = _mblock, Name = "Long" });
        Near(21.6, defaultMass.MassG, "Default's mass in 6061 Alloy once active");
        return $"Default had {defaultBefore ?? "no material"}; Long {steel.MassAfterG:0.###} g in AISI 1020 (database read back as '{lng.Database}'); " +
               $"6061 Alloy written to Default while Long was active: {defaultMass.MassG:0.###} g once Default was active";
    });

    [SkippableFact, Step(9)]
    public Task A_body_of_a_two_body_part_takes_its_own_material() => _run.CaseAsync(9, "material.set Copper on one body of two: 72.1 g; removing it gives the body the part's again: 71.1 g", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var two = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("twobody", ".SLDPRT"), XMm = 40, YMm = 20, ZMm = 10 });
        string path = two.Path!;
        var sketch = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = path, On = "front",
            Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = new Point2(100, 0), Corner2 = new Point2(110, 10) } },
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = path, Sketch = sketch.Sketch.Name, DepthMm = 10, Merge = false });
        var steel = await SetMaterial(path, "AISI 1020");
        Near(71.1, steel.MassAfterG, "both bodies in AISI 1020");
        var bodies = (await GetMaterial(path)).Configurations.Single(c => c.Active).Bodies;
        Assert.Equal(2, bodies.Count);
        string cube = bodies.Single(b => Math.Abs(b.VolumeMm3 - 1000) < 1e-3).Body;
        // The body is selected to take its material (9.B live run); the user's selection must come back as it was.
        var selected = await Call<DiagSelectRequest, SelectionResult>(new DiagSelectRequest { Document = path, Items = new List<string> { "front", "Boss-Extrude1" } });
        var copper = await SetMaterial(path, "Copper", database: "solidworks materials", bodies: new List<string> { cube });
        Near(72.1, copper.MassAfterG, "an AISI 1020 block and a Copper cube");
        var kept = await Call<SelectionGetRequest, SelectionResult>(new SelectionGetRequest { Document = path });
        Assert.Equal(selected.Items.Select(i => (i.Type, i.Entity?.Name)), kept.Items.Select(i => (i.Type, i.Entity?.Name)));
        Assert.Equal(2, kept.Items.Count);
        var own = copper.Configurations.Single(c => c.Active).Bodies.Single(b => b.Body == cube);
        Assert.Equal(("Copper", true), (own.Material, own.Own));
        var cleared = await SetMaterial(path, "", bodies: new List<string> { cube });
        Near(71.1, cleared.MassAfterG, "both bodies in AISI 1020 again");
        Assert.False(cleared.Configurations.Single(c => c.Active).Bodies.Single(b => b.Body == cube).Own);
        return $"bodies {string.Join(", ", bodies.Select(b => $"{b.Body} {b.VolumeMm3:0} mm³"))}; {cube} in Copper: {copper.MassAfterG:0.###} g, the selection ({string.Join(", ", kept.Items.Select(i => i.Type))}) kept; cleared: {cleared.MassAfterG:0.###} g";
    });

    [SkippableFact, Step(10)]
    public Task An_unknown_material_and_an_assembly_are_refused() => _run.CaseAsync(10, "material.set 'AISI 102' refused with the nearest names, nothing written; an assembly refused naming its part file", async () =>
    {
        Skip.If(_mblock == null, "case 8 made no block");
        var unknown = await Refused(() => SetMaterial(_mblock!, "AISI 102"));
        Assert.Equal(ErrorCode.InvalidArgument, unknown.Code);
        Assert.Contains("AISI 1020", unknown.Message);
        Assert.Equal("AISI 1020", (await GetMaterial(_mblock!)).Configurations.Single(c => c.Configuration == "Long").Material);
        await _run.RequireOnlyOwnDocumentsAsync();
        var made = await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New("mstand", ".SLDASM") });
        string asm = made.Document.Path!;
        await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = asm, Path = _mblock! });
        var refused = await Refused(() => SetMaterial(asm, "AISI 1020"));
        Assert.Equal(ErrorCode.WrongDocumentType, refused.Code);
        Assert.Contains(Path.GetFileName(_mblock!), refused.Message);
        return $"unknown: {unknown.Message}; assembly: {refused.Message}";
    });

    [SkippableFact, Step(11)]
    public Task A_mass_property_follows_the_material() => _run.CaseAsync(11, "\"SW-Mass@mblock.SLDPRT\" resolves to 63.20 in AISI 1020 and to 21.60 once 1060 Alloy is set", async () =>
    {
        Skip.If(_mblock == null, "case 8 made no block");
        string name = Path.GetFileName(_mblock!);
        var r = await Set(_mblock!, null, ("Weight", $"\"SW-Mass@{name}\"", CustomPropertyType.Text));
        string steel = r.Scope.Properties.Single(p => p.Name == "Weight").Resolved;
        Assert.Equal(63.2, Grams(steel), 2);
        await SetMaterial(_mblock!, "1060 Alloy", configurations: new List<string> { "Long" });
        string alloy = (await List(_mblock!)).Scopes[0].Properties.Single(p => p.Name == "Weight").Resolved;
        Assert.Equal(21.6, Grams(alloy), 2);
        return $"Weight '{steel}' in AISI 1020, '{alloy}' in 1060 Alloy";
    });

    [SkippableFact, Step(100)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(100, "the suite's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Drawing ? 0 : d.Type == DocumentType.Assembly ? 1 : 2))
        {
            if (!(await _run.AddinStateAsync()).Documents.Any(o => o.Path == d.Path)) continue;
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path, Discard = true, UsersDocument = true });
            closed++;
        }
        var open = (await _run.AddinStateAsync()).Documents;
        Assert.True(open.Count == 0, $"still open after closing {closed}: {string.Join(", ", open.Select(d => d.Path ?? d.Title))}");
        return $"closed {closed} documents; none open";
    });
}
