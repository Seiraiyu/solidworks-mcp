using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public sealed class EmptyResult { }

[Operation("test.one", typeof(EmptyResult))] public sealed class OneRequest { }
[Operation("test.one", typeof(EmptyResult))] public sealed class OneAgainRequest { }
[Operation("Bad Name", typeof(EmptyResult))] public sealed class BadNameRequest { }
[Operation("test.peek", typeof(EmptyResult), Thread = OperationThread.Pipe, Internal = true)] public sealed class PeekRequest { }

public class OperationCatalogTests
{
    [Fact]
    public void Catalog_holds_the_phase_4A_4E_5A_5B_and_6A_6D_operations()
    {
        Assert.Equal(new[] { "addin.events", "addin.state", "annotation.balloons", "annotation.centre_lines", "annotation.centre_marks", "annotation.datum", "annotation.delete", "annotation.dimension", "annotation.gtol", "annotation.import", "annotation.list", "annotation.note", "annotation.set", "api.call", "appearance.clear", "appearance.list", "appearance.set", "assembly.components", "assembly.dof", "assembly.insert", "assembly.interference", "body.combine", "body.delete", "body.list", "body.move_copy", "component.circular_pattern", "component.delete", "component.feature_pattern", "component.linear_pattern", "component.place", "component.replace", "component.set", "configuration.activate", "configuration.add", "configuration.list", "curve.composite", "curve.helix", "curve.projected", "curve.through_points", "diag.arm_dialog", "diag.dialog", "diag.edit_component", "diag.edit_sketch", "diag.editing", "diag.interference", "diag.mechanical_mate", "diag.mirror_components", "diag.pack_and_go", "diag.platform_probe", "diag.platform_routes", "diag.replace_component", "diag.scratch_block", "diag.scratch_part", "diag.select", "diag.sleep", "diag.tables", "diag.view_extras", "dialog.respond", "dimension.set", "document.close", "document.new", "document.open", "document.pack_and_go", "document.rebuild", "document.save", "document.save_as", "document.screenshot", "drawing.properties", "drawing.read", "equation.delete", "equation.list", "equation.set", "explode.create", "explode.delete", "explode.list", "explode.show", "export.assembly", "export.drawing", "export.flat_pattern", "export.part", "feature.chamfer", "feature.circular_pattern", "feature.cosmetic_thread", "feature.delete", "feature.draft", "feature.extrude", "feature.fillet", "feature.hole", "feature.linear_pattern", "feature.loft", "feature.mirror", "feature.revolve", "feature.rib", "feature.shell", "feature.suppress", "feature.sweep", "file.import", "file.references", "file.where_used", "mate.add", "mate.cam", "mate.delete", "mate.edit", "mate.gear", "mate.hinge", "mate.list", "mate.profile_center", "mate.rack_pinion", "mate.screw", "mate.slot", "mate.symmetric", "material.get", "material.list", "material.set", "model.bounding_box", "model.dimensions", "model.find", "model.mass", "model.measure", "model.rebuild_status", "model.tree", "platform.bookmark_export", "platform.bookmarks", "platform.export", "platform.item", "platform.status", "property.delete", "property.list", "property.set", "refgeom.axis", "refgeom.plane", "refgeom.point", "selection.get", "session.hello", "session.status", "sheet.activate", "sheet.add", "sheet.delete", "sheet.set", "sheetmetal.base_flange", "sheetmetal.convert", "sheetmetal.edge_flange", "sheetmetal.flatten", "sheetmetal.fold", "sheetmetal.hem", "sheetmetal.miter_flange", "sheetmetal.read", "sheetmetal.set_parameters", "sheetmetal.sketched_bend", "sheetmetal.unfold", "sketch.create", "sketch.create_3d", "sketch.import_dxf", "sketch.modify", "sketch.read", "surface.extrude", "surface.fill", "surface.knit", "surface.loft", "surface.offset", "surface.planar", "surface.revolve", "surface.sweep", "surface.thicken", "table.add_revision", "table.bom", "table.delete", "table.hole", "table.read", "table.revision", "view.auxiliary", "view.break", "view.create", "view.crop", "view.delete", "view.detail", "view.entities", "view.flat_pattern", "view.project", "view.section", "view.set", "weldment.cut_list", "weldment.end_cap", "weldment.gusset", "weldment.profiles", "weldment.structural_member", "weldment.trim_extend" },
            OperationCatalog.All.Select(o => o.Name).ToArray());
        var status = OperationCatalog.Find("session.status")!;
        Assert.Equal("session", status.Family);
        Assert.Equal(typeof(SessionStatusRequest), status.RequestType);
        Assert.Equal(typeof(SessionStatusResult), status.ResultType);
        Assert.False(string.IsNullOrEmpty(status.Description));
        Assert.Null(OperationCatalog.Find("session.nope"));
    }

    [Fact]
    public void Threads_and_internal_flags_are_as_designed()
    {
        string Shape(string name)
        {
            var o = OperationCatalog.Find(name)!;
            return $"{o.Thread}/{(o.Internal ? "internal" : "tool")}";
        }
        Assert.Equal("Pipe/internal", Shape("addin.state"));
        Assert.Equal("Pipe/internal", Shape("addin.events"));
        Assert.Equal("Ui/internal", Shape("diag.sleep"));
        Assert.Equal("Pipe/tool", Shape("dialog.respond"));
        Assert.Equal("Ui/internal", Shape("diag.dialog"));
        Assert.Equal("Ui/internal", Shape("diag.scratch_part"));
        Assert.Equal("Ui/tool", Shape("sketch.create"));
        Assert.Equal("Ui/tool", Shape("sheetmetal.base_flange"));
        Assert.True(OperationCatalog.Find("sheetmetal.read")!.ReadOnly);
        Assert.False(OperationCatalog.Find("sheetmetal.set_parameters")!.ReadOnly);
        Assert.Equal("Ui/tool", Shape("sheetmetal.edge_flange"));
        Assert.False(OperationCatalog.Find("sheetmetal.edge_flange")!.ReadOnly);
        Assert.False(OperationCatalog.Find("sheetmetal.miter_flange")!.ReadOnly);
        Assert.False(OperationCatalog.Find("sheetmetal.hem")!.ReadOnly);
        Assert.Equal("Ui/internal", Shape("diag.editing"));
        Assert.True(OperationCatalog.Find("sketch.read")!.ReadOnly);
        Assert.True(OperationCatalog.Find("model.dimensions")!.ReadOnly);
        Assert.False(OperationCatalog.Find("dimension.set")!.ReadOnly);
        Assert.Equal("Ui/internal", Shape("session.hello"));
        Assert.Equal("Ui/internal", Shape("session.status"));
        Assert.Equal("Ui/tool", Shape("document.new"));
        Assert.Equal("Ui/tool", Shape("document.open"));
        Assert.True(OperationCatalog.Find("model.rebuild_status")!.ReadOnly);
        Assert.True(OperationCatalog.Find("model.tree")!.ReadOnly);
        Assert.True(OperationCatalog.Find("model.mass")!.ReadOnly);
        Assert.True(OperationCatalog.Find("model.bounding_box")!.ReadOnly);
        Assert.True(OperationCatalog.Find("model.find")!.ReadOnly);
        Assert.True(OperationCatalog.Find("selection.get")!.ReadOnly);
        Assert.Equal("Ui/internal", Shape("diag.select"));
        Assert.Equal("Ui/internal", Shape("diag.scratch_block"));
        Assert.Equal("Ui/tool", Shape("feature.extrude"));
        Assert.False(OperationCatalog.Find("feature.extrude")!.ReadOnly);
        Assert.Equal("Ui/tool", Shape("feature.revolve"));
        Assert.Equal("Ui/tool", Shape("feature.fillet"));
        Assert.Equal("Ui/tool", Shape("feature.chamfer"));
        Assert.Equal("Ui/tool", Shape("feature.suppress"));
        Assert.Equal("Ui/tool", Shape("feature.delete"));
        Assert.True(OperationCatalog.Find("model.measure")!.ReadOnly);
        Assert.Equal("Ui/internal", Shape("diag.edit_sketch"));
        Assert.Equal("Ui/tool", Shape("refgeom.plane"));
        Assert.Equal("Ui/tool", Shape("refgeom.axis"));
        Assert.Equal("Ui/tool", Shape("refgeom.point"));
        Assert.Equal("Ui/tool", Shape("feature.sweep"));
        Assert.Equal("Ui/tool", Shape("feature.loft"));
        Assert.Equal("Ui/tool", Shape("feature.rib"));
        Assert.Equal("Ui/tool", Shape("feature.shell"));
        Assert.Equal("Ui/tool", Shape("feature.draft"));
        Assert.Equal("Ui/tool", Shape("feature.hole"));
        Assert.Equal("Ui/tool", Shape("feature.linear_pattern"));
        Assert.Equal("Ui/tool", Shape("feature.circular_pattern"));
        Assert.Equal("Ui/tool", Shape("feature.mirror"));
        Assert.Equal("Ui/tool", Shape("configuration.activate"));
        Assert.Equal("Ui/tool", Shape("configuration.add"));
        Assert.True(OperationCatalog.Find("configuration.list")!.ReadOnly);
        Assert.Equal("Ui/internal", Shape("diag.arm_dialog"));
        Assert.Equal("Ui/internal", Shape("diag.mirror_components"));
        Assert.Equal("Ui/internal", Shape("diag.replace_component"));
        Assert.Equal("Ui/tool", Shape("component.replace"));
        Assert.Equal("Ui/tool", Shape("export.part"));
        Assert.False(OperationCatalog.Find("export.part")!.ReadOnly);
        Assert.Equal("Ui/tool", Shape("export.flat_pattern"));
        Assert.False(OperationCatalog.Find("export.flat_pattern")!.ReadOnly);
        Assert.Equal("Ui/tool", Shape("api.call"));
        Assert.False(OperationCatalog.Find("api.call")!.ReadOnly);
    }

    [Fact]
    public void Read_only_operations_are_marked_and_the_rest_are_not()
    {
        var readOnly = OperationCatalog.All.Where(o => o.ReadOnly).Select(o => o.Name).ToArray();
        Assert.Contains("session.status", readOnly);
        Assert.Contains("addin.state", readOnly);
        Assert.DoesNotContain("dialog.respond", readOnly);
        Assert.False(OperationCatalog.FromTypes(new[] { typeof(OneRequest) }).Single().ReadOnly);
    }

    [Theory]
    [InlineData("dialog.respond", "sw_dialog_respond")]
    [InlineData("document.save_as", "sw_document_save_as")]
    public void A_tool_name_is_sw_and_the_operation_with_underscores(string operation, string tool)
    {
        var descriptor = new OperationDescriptor(operation, operation.Split('.')[0], typeof(OneRequest), typeof(EmptyResult), "");
        Assert.Equal(tool, descriptor.ToolName);
    }

    [Fact]
    public void Thread_and_internal_default_to_ui_and_public()
    {
        var one = OperationCatalog.FromTypes(new[] { typeof(OneRequest) }).Single();
        Assert.Equal(OperationThread.Ui, one.Thread);
        Assert.False(one.Internal);
    }

    [Fact]
    public void Thread_and_internal_are_read_from_the_attribute()
    {
        var peek = OperationCatalog.FromTypes(new[] { typeof(PeekRequest) }).Single();
        Assert.Equal(OperationThread.Pipe, peek.Thread);
        Assert.True(peek.Internal);
    }

    [Fact]
    public void Two_request_types_cannot_claim_one_name()
    {
        var e = Assert.Throws<ArgumentException>(() => OperationCatalog.FromTypes(new[] { typeof(OneRequest), typeof(OneAgainRequest) }));
        Assert.Contains("test.one", e.Message);
    }

    [Fact]
    public void Names_must_be_family_dot_verb()
    {
        Assert.Throws<ArgumentException>(() => OperationCatalog.FromTypes(new[] { typeof(BadNameRequest) }));
    }

    [Fact]
    public void Pipe_name_carries_the_process_id()
    {
        Assert.Equal("solidworks-mcp-1234", Protocol.PipeName(1234));
        Assert.True(Protocol.Version >= 11);
    }

    [Fact]
    public void Status_result_round_trips()
    {
        var status = new SessionStatusResult
        {
            SwRevision = "34.4.0", ProcessId = 4321, AddinVersion = "0.1.0", ProtocolVersion = 1,
            ActiveDocument = new DocumentInfo { Title = "Part1", Type = DocumentType.Part, Dirty = true },
            OpenDocumentCount = 1, QueuedRequests = 0,
        };
        string json = JsonCodec.Serialize(status);
        Assert.Contains("\"active_document\":{\"title\":\"Part1\",\"type\":\"part\",\"dirty\":true,\"visible\":true}", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<SessionStatusResult>(json)));
    }

    public static IEnumerable<object[]> ContractTypes() =>
        OperationCatalog.All.SelectMany(o => new[] { new object[] { o.Name, "request" }, new object[] { o.Name, "result" } });

    [Theory]
    [MemberData(nameof(ContractTypes))]
    public void Every_contract_type_round_trips_with_every_property_set(string operation, string side)
    {
        var o = OperationCatalog.Find(operation)!;
        var type = side == "request" ? o.RequestType : o.ResultType;
        object filled = Samples.Fill(type);
        string once = JsonCodec.Serialize(filled);
        object back = JsonCodec.Deserialize(once, type)!;
        Assert.IsType(type, back);
        Assert.Equal(once, JsonCodec.Serialize(back));
        Assert.True(Samples.AllPropertiesSet(back), $"{type.Name} lost a property in the round trip: {once}");
    }
}

/// <summary>Builds a contract object with every property set to a non-default value, recursively.</summary>
static class Samples
{
    public static object Fill(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (t == typeof(string)) return "text é\n";
        if (t == typeof(bool)) return true;
        if (t == typeof(int)) return 7;
        if (t == typeof(long)) return 1L << 40;
        if (t == typeof(double)) return 1.5;
        if (t.IsEnum) return Enum.GetValues(t).Cast<object>().Last();
        if (t == typeof(JsonObject)) return new JsonObject { ["k"] = "v" };
        if (t == typeof(object)) return new List<object?> { 1L, "two", new JsonObject { ["ref"] = "r1.face.AA" } };
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
        {
            var list = (IList)Activator.CreateInstance(t)!;
            list.Add(Fill(t.GetGenericArguments()[0]));
            return list;
        }
        object instance = Activator.CreateInstance(t)!;
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance)) p.SetValue(instance, Fill(p.PropertyType));
        return instance;
    }

    public static bool AllPropertiesSet(object value)
    {
        foreach (var p in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            object? v = p.GetValue(value);
            if (v == null) return false;
            var t = v.GetType();
            if (t.IsClass && t != typeof(string) && t != typeof(JsonObject) && !(v is IList) && !AllPropertiesSet(v)) return false;
        }
        return true;
    }
}
