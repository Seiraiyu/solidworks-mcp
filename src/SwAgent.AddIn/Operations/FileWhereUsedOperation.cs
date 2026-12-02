using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// file.where_used (design 1125, Where a file is used): open documents in the folders read in memory, then every
/// SOLIDWORKS file in them read without opening it, one GetDocumentDependencies2 each (no traverse, no search), into a
/// <see cref="ReferenceGraph"/>. It stops at max_files or at 80% of the deadline, and reading the users again at 95%
/// (<see cref="ScanBudget"/>), and answers with what it found, never a timeout. A file it cannot read is listed and the scan goes on. Changes nothing.
/// </summary>
public sealed class FileWhereUsedOperation : Operation<FileWhereUsedRequest, FileWhereUsedResult>
{
    public const int DefaultMaxFiles = 1000;

    public const int MostFiles = 10000;

    readonly AddInServices _services;

    public FileWhereUsedOperation(AddInServices services)
    {
        _services = services;
    }

    protected override FileWhereUsedResult Run(FileWhereUsedRequest request, IOperationContext context)
    {
        string path = PathRules.Existing(request.Path, "path", ".SLDPRT", ".SLDASM", ".SLDDRW");
        int max = request.MaxFiles ?? DefaultMaxFiles;
        if (max < 1 || max > MostFiles)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"max_files is {max}; give 1 to {MostFiles}", new JsonObject { ["field"] = "/max_files" });
        var folders = Folders(request, path);
        bool recursive = request.Recursive == true;
        var now = _services.Runtime.UtcNow;
        var start = now();
        var budget = new ScanBudget(start, context.DeadlineUtc, max, now);
        var result = new FileWhereUsedResult { Path = path, Folders = folders };
        var graph = new ReferenceGraph();
        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Open documents first, in memory: their unsaved changes count, and their files are not read again.
        foreach (var doc in _services.SolidWorks.Documents())
        {
            if (!(LoadedFiles.TrustedPath(_services, doc) is string file) || !Under(file, folders, recursive)) continue;
            graph.Add(file, doc.DirectReferences(search: false));
            open.Add(FilePaths.Normalise(file));
            result.OpenRead++;
        }
        var files = FolderScan.Files(folders, recursive).Where(f => !open.Contains(FilePaths.Normalise(f)) && !FilePaths.Same(f, path)).ToList();
        int next = 0;
        for (; next < files.Count; next++)
        {
            if (budget.StopReason(result.FilesRead + result.Unreadable.Count) is string why)
            {
                result.StoppedBy = why;
                break;
            }
            string file = files[next];
            if (Read(file, out var stored) is string reason) result.Unreadable.Add(new UnreadableFile { File = file, Reason = reason });
            else
            {
                graph.Add(file, stored);
                result.FilesRead++;
            }
        }
        result.FilesNotReached = files.Count - next;
        result.Complete = result.StoppedBy == null;
        foreach (var hit in graph.UsersOf(path))
        {
            result.Users.Add(new WhereUsedEntry
            {
                File = hit.File, Stored = hit.Stored, Match = hit.Match, Via = hit.Via, Chain = hit.Chain.ToList(),
                Open = open.Contains(FilePaths.Normalise(hit.File)),
            });
        }
        result.ElapsedMs = (long)(now() - start).TotalMilliseconds;
        result.MsPerFile = result.FilesRead == 0 ? 0 : Math.Round((double)result.ElapsedMs / result.FilesRead, 2);
        Check(result, budget);
        context.Log.Info($"file.where_used: {path}: {result.Users.Count} user(s) in {result.OpenRead} open and {result.FilesRead} read file(s), " +
                         $"{result.Unreadable.Count} unreadable, {result.FilesNotReached} not reached{(result.Complete ? "" : $" (stopped by {result.StoppedBy})")}, {result.ElapsedMs} ms");
        return result;
    }

    static List<string> Folders(FileWhereUsedRequest request, string path)
    {
        if (request.Folders == null || request.Folders.Count == 0) return new List<string> { Path.GetDirectoryName(path)! };
        var folders = new List<string>();
        for (int i = 0; i < request.Folders.Count; i++)
        {
            string? folder = request.Folders[i];
            string? full = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(folder) && Path.IsPathRooted(folder)) full = FilePaths.Normalise(folder);
            }
            catch (ArgumentException)
            {
            }
            if (full == null || !Directory.Exists(full))
                throw new SwAgentException(ErrorCode.InvalidArgument, $"folders[{i}] '{folder}' is not an existing folder (give full paths)", new JsonObject { ["field"] = $"/folders/{i}" });
            folders.Add(full);
        }
        return folders;
    }

    static bool Under(string file, IReadOnlyList<string> folders, bool recursive)
    {
        string dir = FilePaths.Normalise(Path.GetDirectoryName(file)!);
        return folders.Any(f => FilePaths.Same(dir, f) || (recursive && dir.StartsWith(FilePaths.Normalise(f) + "\\", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// What <paramref name="file"/> stores, read without opening it; or why it cannot be read: locked by another program,
    /// or SOLIDWORKS reads nothing from it. An empty answer is told apart from an unreadable file by its version history,
    /// read only then, so a readable file costs one SOLIDWORKS call. Measured on SOLIDWORKS 2027 SP0 (35.0.0): about
    /// 3.6 ms per GetDocumentDependencies2 and 0.7 ms per VersionHistory (diagnostic pass, 200 files), 2.69 to 3.04 ms per
    /// file over the live suite's 1000-file scan; a text file named .SLDASM answers nothing to both, a part that uses
    /// nothing answers nothing but has a history.
    /// </summary>
    string? Read(string file, out IReadOnlyList<string> stored)
    {
        stored = Array.Empty<string>();
        try
        {
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            return "it cannot be read (locked by another program, or no access): " + e.Message;
        }
        try
        {
            var answer = _services.SolidWorks.DirectReferences(file, search: false);
            if (answer == null && _services.SolidWorks.VersionHistory(file).Count == 0)
                return "SOLIDWORKS reads nothing from it (damaged, or not a SOLIDWORKS file)";
            stored = answer ?? Array.Empty<string>();
            return null;
        }
        catch (COMException e)
        {
            return "SOLIDWORKS could not read it: " + e.Message;
        }
    }

    /// <summary>
    /// Every user, read again, still names the next file of its chain the way it was found; else verification_failed.
    /// It shares the scan's deadline (<see cref="ScanBudget.CheckStopAtUtc"/>): users it has no time to read again stay
    /// listed, the answer is not complete, stopped by deadline, and the check says how many were read again.
    /// </summary>
    void Check(FileWhereUsedResult result, ScanBudget budget)
    {
        int reread = 0;
        foreach (var user in result.Users)
        {
            if (budget.CheckMustStop()) break;
            var doc = user.Open ? LoadedFiles.Find(_services, user.File) : null;
            IReadOnlyList<string> now = doc != null ? doc.DirectReferences(search: false) : _services.SolidWorks.DirectReferences(user.File, search: false) ?? Array.Empty<string>();
            string next = user.Chain[1];
            bool names = now.Any(s => user.Match == WhereUsedMatch.StoredPath ? FilePaths.Same(s, next) : FilePaths.SameName(s, next));
            if (!File.Exists(user.File) || !names)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed, $"{user.File}, read again, no longer names {next}",
                    new JsonObject { ["check"] = "user_names_file", ["file"] = user.File, ["expected"] = next, ["measured"] = now.Select(s => (object?)s).ToList() });
            }
            reread++;
        }
        if (reread == result.Users.Count)
        {
            result.Checks.Add($"each of the {result.Users.Count} user(s), read again, still names the next file of its chain");
            return;
        }
        result.Complete = false;
        result.StoppedBy ??= "deadline";
        result.Checks.Add($"{reread} of the {result.Users.Count} user(s), read again, still name the next file of their chain; " +
                          $"{result.Users.Count - reread} not read again (the check stops at {(int)(ScanBudget.CheckShare * 100)}% of the deadline)");
    }

    /// <summary>The file asked about is still there.</summary>
    protected override void Verify(FileWhereUsedRequest request, FileWhereUsedResult result, IOperationContext context)
    {
        if (!File.Exists(result.Path))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{result.Path} is no longer there", new JsonObject { ["check"] = "file_exists", ["file"] = result.Path });
    }
}
