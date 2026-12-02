using System;
using System.IO;
using System.Threading.Tasks;
using SwAgent.Contracts;

namespace SwAgent.Live.Tests;

/// <summary>Plan 12.D's helpers: a drawing beside a model, and Pack and Go folders under the run's scratch directory.</summary>
public static class PackFixtures
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(120);

    /// <summary>
    /// A drawing of <paramref name="model"/> with one view at <paramref name="orientation"/> (front by default), saved beside it under its name, so Pack and Go's
    /// include_drawings finds it (8.B: the drawing named like the assembly came with it).
    /// </summary>
    public static async Task<string> DrawingOfAsync(LiveRun run, string model, string orientation = "front")
    {
        string path = Path.ChangeExtension(model, ".SLDDRW");
        run.Guard.Created(path);
        await run.Supervisor.CallAsync<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Drawing, Path = path }, Wait);
        await run.Supervisor.CallAsync<ViewCreateRequest, ViewResult>(new ViewCreateRequest { Document = path, Model = model, Orientation = orientation, At = new SheetPoint(150, 150) }, Wait);
        await run.Supervisor.CallAsync<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = path }, Wait);
        return path;
    }

    /// <summary>A folder under the run's scratch directory; Pack and Go creates it.</summary>
    public static string Folder(LiveRun run, string name) => Path.Combine(run.Guard.ScratchDirectory, name);

    /// <summary>Records every file under <paramref name="folder"/> as the run's, so a copy opened from there counts as its own.</summary>
    public static void Own(LiveRun run, string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) run.Guard.Created(f);
    }
}
