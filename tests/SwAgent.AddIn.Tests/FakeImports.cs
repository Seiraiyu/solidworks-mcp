using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>file.import and sketch.import_dxf as SOLIDWORKS answers them (design 1125).</summary>
sealed partial class FakeDocument
{
    /// <summary>What BodyChecks returns; when empty, one sound solid body per <see cref="SolidBodyCount"/>.</summary>
    public List<BodyCheck> BodyCheckList { get; } = new List<BodyCheck>();

    public IReadOnlyList<BodyCheck> BodyChecks() =>
        BodyCheckList.Count > 0 ? BodyCheckList.ToList() : Enumerable.Range(1, SolidBodyCount()).Select(i => new BodyCheck($"Imported{i}", true, 0)).ToList();

    /// <summary>Each InsertDxf call: the DXF, the units asked, and the plane or face.</summary>
    public List<(string Path, DxfUnits Units, object On)> DxfInserts { get; } = new List<(string, DxfUnits, object)>();

    /// <summary>InsertDxf makes no sketch (SOLIDWORKS answering null).</summary>
    public bool DxfInsertMakesNothing { get; set; }

    /// <summary>InsertDxf reads the DXF as millimetres whatever the units asked (a unit SOLIDWORKS did not take).</summary>
    public bool DxfInsertIgnoresUnits { get; set; }

    /// <summary>InsertDxf leaves the DXF's circles out.</summary>
    public bool DxfInsertDropsCircles { get; set; }

    /// <summary>
    /// As SOLIDWORKS brings a DXF into a part: a new sketch on the plane or face holding the DXF's LINEs and CIRCLEs,
    /// scaled from <paramref name="units"/> to mm, the DXF's origin at the sketch origin (as SOLIDWORKS 2027 SP0 does whatever position is asked).
    /// </summary>
    public object? InsertDxf(object planeOrFace, string path, DxfUnits units)
    {
        DxfInserts.Add((path, units, planeOrFace));
        if (DxfInsertMakesNothing) return null;
        double mm = DxfInsertIgnoresUnits ? 1 : units switch
        {
            DxfUnits.Cm => 10,
            DxfUnits.M => 1000,
            DxfUnits.In => 25.4,
            DxfUnits.Ft => 304.8,
            _ => 1,
        };
        Point2 At(double x, double y) => new Point2(x * mm, y * mm);
        var editor = NewSketch(planeOrFace);
        foreach (var (type, codes) in DxfEntities(File.ReadAllText(path)))
        {
            double V(int code) => codes[code];
            if (type == "LINE") editor.Line(At(V(10), V(20)), At(V(11), V(21)), false);
            else if (type == "CIRCLE" && !DxfInsertDropsCircles) editor.Circle(At(V(10), V(20)), V(40) * mm);
        }
        editor.Close();
        return editor.Sketch;
    }

    public void RenameSketch(object sketch, string name)
    {
        if (RenameFails) throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS did not rename the sketch");
        RenameFeature((FakeEntity)sketch, name);
    }

    /// <summary>The ENTITIES section's entities as (type, first value of each group code), numbers only.</summary>
    static IEnumerable<(string Type, Dictionary<int, double> Codes)> DxfEntities(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        bool entities = false;
        string? type = null;
        var codes = new Dictionary<int, double>();
        for (int i = 0; i + 1 < lines.Length; i += 2)
        {
            int code = int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture);
            string value = lines[i + 1].Trim();
            if (code == 2 && value == "ENTITIES") entities = true;
            if (code != 0)
            {
                if (type != null && !codes.ContainsKey(code) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) codes[code] = v;
                continue;
            }
            if (type != null) yield return (type, codes);
            type = entities && value != "ENDSEC" && value != "EOF" && value != "SECTION" ? value : null;
            codes = new Dictionary<int, double>();
        }
    }
}

/// <summary>The import file.import asks SOLIDWORKS for.</summary>
sealed partial class FakeSolidWorks
{
    /// <summary>The paths Import was asked for, in order, with the preferences as they were during each.</summary>
    public List<(string Path, Dictionary<(SwAgent.AddIn.Core.PreferenceKind, int), double>? Prefs)> Imported { get; } = new List<(string, Dictionary<(SwAgent.AddIn.Core.PreferenceKind, int), double>?)>();

    /// <summary>The preferences an import reads; set by the test.</summary>
    public FakePreferences? ImportPrefs { get; set; }

    /// <summary>What Import makes of a path; by default a part named for the file with one solid body.</summary>
    public Func<string, OpenOutcome>? ImportWith { get; set; }

    public OpenOutcome Import(string path)
    {
        Imported.Add((path, ImportPrefs == null ? null : new Dictionary<(SwAgent.AddIn.Core.PreferenceKind, int), double>(ImportPrefs.Values)));
        var outcome = ImportWith?.Invoke(path) ?? new OpenOutcome(Imports.Part(Path.GetFileNameWithoutExtension(path), solids: 1), 0, 0);
        if (outcome.Document is FakeDocument doc)
        {
            // An imported assembly's parts are open too, loaded for it, without windows of their own.
            foreach (var part in doc.Asm?.Items.Select(c => c.Model).OfType<FakeDocument>() ?? Enumerable.Empty<FakeDocument>())
            {
                Track(part);
                part.Document.Visible = false;
            }
            Track(doc);
            doc.Document.Visible = true;
            CurrentDoc = doc;
        }
        return outcome;
    }
}

/// <summary>Imported documents as SOLIDWORKS makes them: never saved, dirty, with Imported features.</summary>
static class Imports
{
    /// <summary>A part with <paramref name="solids"/> solid bodies, one Imported feature each, and <paramref name="surfaces"/> surface bodies.</summary>
    public static FakeDocument Part(string title, int solids, int surfaces = 0, double volumeMm3 = 48000)
    {
        var doc = FakeDocument.Part(title);
        doc.Document.Dirty = true;
        doc.Bodies = solids;
        for (int i = 1; i <= solids + surfaces; i++)
        {
            doc.AddFeature($"Imported{i}", "BaseBody");
            doc.BodyCheckList.Add(new BodyCheck($"Imported{i}", i <= solids, 0));
        }
        doc.MassProperties = new ModelMassResult { VolumeMm3 = solids == 0 ? 0 : volumeMm3 };
        // 10.B live run, SOLIDWORKS 2027 SP0: right after an import the quick box is empty (0, 0, 0 to 0, 0, 0); only the
        // exact box, from extreme points, is the part's.
        doc.QuickBox = solids == 0 ? null : new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(0, 0, 0) };
        doc.ExactBox = solids == 0 ? null : new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(60, 40, 20) };
        return doc;
    }

    /// <summary>An assembly of <paramref name="components"/> imported parts, each its own never-saved document with one body.</summary>
    public static FakeDocument Assembly(string title, int components)
    {
        var doc = FakeDocument.NewAssembly(title);
        doc.Document.Dirty = true;
        for (int i = 1; i <= components; i++)
        {
            var c = doc.Asm!.AddComponent($"{title}_part{i}-1", "");
            c.Model = Part($"{title}_part{i}", solids: 1);
        }
        doc.MassProperties = new ModelMassResult { VolumeMm3 = 48000 * components };
        doc.QuickBox = new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(60 * components, 40, 20) };
        return doc;
    }

    /// <summary>
    /// An assembly of <paramref name="components"/> components that all use one imported part with one body, as
    /// SOLIDWORKS 2027 imports a STEP whose occurrences share one product (10.B live run: the pair of blocks).
    /// </summary>
    public static FakeDocument AssemblyOfOnePart(string title, int components)
    {
        var doc = FakeDocument.NewAssembly(title);
        doc.Document.Dirty = true;
        var part = Part($"{title}_part", solids: 1);
        for (int i = 1; i <= components; i++) doc.Asm!.AddComponent($"{title}_part-{i}", "").Model = part;
        doc.MassProperties = new ModelMassResult { VolumeMm3 = 48000 * components };
        doc.QuickBox = new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(60 * components, 40, 20) };
        return doc;
    }
}

/// <summary>ASCII DXF text for the tests: a header with $INSUNITS (left out when null) and the entities given.</summary>
static class DxfText
{
    public static string Of(int? insunits, params string[] entities)
    {
        string header = insunits == null ? "" : $"9\r\n$INSUNITS\r\n70\r\n{insunits}\r\n";
        return "0\r\nSECTION\r\n2\r\nHEADER\r\n" + header + "0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n" + string.Concat(entities) + "0\r\nENDSEC\r\n0\r\nEOF\r\n";
    }

    public static string Line(double x1, double y1, double x2, double y2) =>
        FormattableString.Invariant($"0\r\nLINE\r\n8\r\n0\r\n10\r\n{x1}\r\n20\r\n{y1}\r\n30\r\n0\r\n11\r\n{x2}\r\n21\r\n{y2}\r\n31\r\n0\r\n");

    public static string Circle(double cx, double cy, double r) =>
        FormattableString.Invariant($"0\r\nCIRCLE\r\n8\r\n0\r\n10\r\n{cx}\r\n20\r\n{cy}\r\n30\r\n0\r\n40\r\n{r}\r\n");

    public static string Text(string text) => $"0\r\nTEXT\r\n8\r\n0\r\n10\r\n0\r\n20\r\n0\r\n1\r\n{text}\r\n";

    /// <summary>A w × h rectangle from the origin and a circle of radius r at (cx, cy).</summary>
    public static string Plate(int? insunits, double w, double h, double cx, double cy, double r) =>
        Of(insunits, Line(0, 0, w, 0), Line(w, 0, w, h), Line(w, h, 0, h), Line(0, h, 0, 0), Circle(cx, cy, r));
}
