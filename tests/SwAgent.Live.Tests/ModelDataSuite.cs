using System;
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
/// 100; plans 9.B to 9.D add material, equations and appearances between them). Every case drives seiraiyu2's SOLIDWORKS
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
