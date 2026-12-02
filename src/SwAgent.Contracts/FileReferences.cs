using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("How a document uses a file it references.")]
public enum FileReferenceKind
{
    [Description("A component of an assembly.")]
    Component,

    [Description("A model a drawing's views show.")]
    DrawingModel,

    [Description("An external reference: an in-context reference, a derived, base, mirrored or split part, an inserted part.")]
    External,
}

[Description("Where SOLIDWORKS finds a referenced file now.")]
public enum FileReferenceState
{
    [Description("At the path the document stores.")]
    Found,

    [Description("Not at the stored path: SOLIDWORKS loads another file of the same name in its place, by its search rules.")]
    Substituted,

    [Description("Nowhere SOLIDWORKS looks.")]
    Missing,

    [Description("A document loaded in this session that has never been saved, so it has no file yet (an imported assembly's part, a new part); SOLIDWORKS' path for it is not to be trusted.")]
    Unsaved,
}

[Description("How a file found by file.where_used names the file asked about.")]
public enum WhereUsedMatch
{
    [Description("It stores exactly this path.")]
    StoredPath,

    [Description("It stores another path with this file name, which SOLIDWORKS would load this file for if that path were missing.")]
    SameName,
}

[Description("Whether a file found by file.where_used uses the file itself or through another file.")]
public enum WhereUsedVia
{
    [Description("It references the file itself.")]
    Direct,

    [Description("It references a file that uses it (chain gives the way down).")]
    Through,
}

[Operation("file.references", typeof(FileReferencesResult), ReadOnly = true)]
[Description("Lists the files a document uses: an open document (document, or the active one when neither is given) or a SOLIDWORKS file on disk (path), which is read without opening it. Each reference gives its kind (component, drawing_model or external), the path the document stores, where SOLIDWORKS finds it now and its state: found (at the stored path), substituted (another file of the same name SOLIDWORKS loads in its place by its search rules), missing (nowhere), or unsaved (a document loaded in this session that has never been saved, whose path SOLIDWORKS reports is not trusted). For a file open in this session: loaded, dirty and read_only. For an external reference of an open document: the feature that holds it, its status (in_context, out_of_context, locked, broken, dangling) and its configuration; a file on disk lists its derived and base parts but not those details, and external_note says so. With nested (default true) the references of references follow, each with its level (1 for direct) and the file that uses it. Changes nothing. Checked: every found and substituted file is on disk and every missing one is not; for an open assembly the components listed equal assembly.components' files; for an open drawing the models equal those drawing.read names. Otherwise verification_failed naming the file.")]
public sealed class FileReferencesRequest
{
    [Description("An open document: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when neither document nor path is given.")]
    public string? Document { get; set; }

    [Description("Full path of a .SLDPRT, .SLDASM or .SLDDRW on disk, read without opening it; when it is open in this session, the open document is read instead. Give document or path, not both.")]
    public string? Path { get; set; }

    [Description("List the references of references too, each with its level. Default true.")]
    public bool? Nested { get; set; }
}

[Description("A file a document uses.")]
public sealed class FileReference
{
    [Description("component, drawing_model or external.")]
    public FileReferenceKind Kind { get; set; }

    [Required]
    [Description("The full path the document stores for it; for an unsaved document, its title.")]
    public string Stored { get; set; } = "";

    [Description("Where SOLIDWORKS finds it now: the stored path (found), another file of the same name (substituted); absent when missing or unsaved.")]
    public string? Resolved { get; set; }

    [Description("found, substituted, missing or unsaved.")]
    public FileReferenceState State { get; set; }

    [Description("1 for a reference of the document itself, 2 for a reference of one of those, and so on.")]
    public int Level { get; set; }

    [Required]
    [Description("The file (or, never saved, the title) that uses it.")]
    public string UsedBy { get; set; } = "";

    [Description("True when it is open in this session.")]
    public bool Loaded { get; set; }

    [Description("When loaded: true when it has unsaved changes.")]
    public bool? Dirty { get; set; }

    [Description("When loaded: true when it is open read-only.")]
    public bool? ReadOnly { get; set; }

    [Description("An external reference of an open document: the feature that holds it.")]
    public string? Feature { get; set; }

    [Description("An external reference of an open document: in_context, out_of_context, locked, broken or dangling.")]
    public string? Status { get; set; }

    [Description("An external reference of an open document: the configuration of the referenced file it uses, when it names one.")]
    public string? Configuration { get; set; }
}

[Description("The files a document uses, checked against the disk.")]
public sealed class FileReferencesResult
{
    [Description("The open document read; absent for a file read from disk.")]
    public DocumentInfo? Document { get; set; }

    [Description("The document's file; absent for a document never saved.")]
    public string? Path { get; set; }

    [Description("True when the open document was read (in memory), false for a file read from disk without opening it.")]
    public bool Open { get; set; }

    [Description("Whether references of references were followed.")]
    public bool Nested { get; set; }

    [Required]
    [Description("Every reference, level 1 first in the order SOLIDWORKS gives them, each followed by its own when nested.")]
    public List<FileReference> References { get; set; } = new List<FileReference>();

    [Description("References found at their stored path.")]
    public int Found { get; set; }

    [Description("References SOLIDWORKS loads from another file of the same name.")]
    public int Substituted { get; set; }

    [Description("References SOLIDWORKS finds nowhere.")]
    public int Missing { get; set; }

    [Description("References to documents never saved.")]
    public int Unsaved { get; set; }

    [Description("Said when the external references' features, statuses and configurations were not read: a file on disk gives them only once it is open.")]
    public string? ExternalNote { get; set; }

    [Required]
    [Description("Each check made and what it found.")]
    public List<string> Checks { get; set; } = new List<string>();
}

[Operation("file.where_used", typeof(FileWhereUsedResult), ReadOnly = true)]
[Description("Finds the assemblies, drawings and parts (derived and base parts) under the given folders that use the file at path. Open documents in those folders are read first, in memory (their unsaved changes count); then every .SLDASM, .SLDDRW and .SLDPRT in the folders (assemblies first, then drawings, then parts), each read without opening it. Each user gives its file, the path it stores, match stored_path (it stores exactly this path) or same_name (another path with this file name, which SOLIDWORKS would load this file for if that path were missing), and direct or through another scanned file, with the chain down to the file. It never times out: the scan stops at 80% of the deadline or at max_files, whichever comes first, and returns what it found with complete false, how many files it read and how many it did not reach; reading the users again (the check) stops at 95% of the deadline, and users it had no time to read again stay listed with complete false, stopped_by deadline, and checks saying how many were read again. A file SOLIDWORKS cannot read (damaged, locked, not a SOLIDWORKS file) is listed under unreadable with the reason, and the scan goes on. Measured on SOLIDWORKS 2027 SP0: about 4 ms per file read (10.C live run: 2.69 to 3.04 ms over 1000 files, rounded up), so the default deadline of 120 s covers max_files at its largest; a slower disk or larger files take longer, and ms_per_file gives the scan's own figure. Changes nothing. Checked: the file exists, and every user listed, read again (while time allows), still names the next file of its chain.")]
public sealed class FileWhereUsedRequest
{
    [Required]
    [Description("Full path of the .SLDPRT, .SLDASM or .SLDDRW to find the users of.")]
    public string Path { get; set; } = "";

    [Description("Existing folders to look in. Default: the file's own folder.")]
    public List<string>? Folders { get; set; }

    [Description("Look in the folders' subfolders too. Default false.")]
    public bool? Recursive { get; set; }

    [Description("The most files to read, 1 to 10000. Default 1000.")]
    public int? MaxFiles { get; set; }
}

[Description("A file that uses the file asked about.")]
public sealed class WhereUsedEntry
{
    [Required]
    [Description("Full path of the file that uses it.")]
    public string File { get; set; } = "";

    [Required]
    [Description("The path it stores for the next file of its chain: the file asked about when direct.")]
    public string Stored { get; set; } = "";

    [Description("stored_path or same_name, for that stored path.")]
    public WhereUsedMatch Match { get; set; }

    [Description("direct, or through another file.")]
    public WhereUsedVia Via { get; set; }

    [Required]
    [Description("The way down from this file to the file asked about, both included.")]
    public List<string> Chain { get; set; } = new List<string>();

    [Description("True when it was read in memory, open in this session.")]
    public bool Open { get; set; }
}

[Description("A file the scan could not read.")]
public sealed class UnreadableFile
{
    [Required]
    [Description("Full path of the file.")]
    public string File { get; set; } = "";

    [Required]
    [Description("Why: locked by another program, or SOLIDWORKS reads nothing from it (damaged, or not a SOLIDWORKS file).")]
    public string Reason { get; set; } = "";
}

[Description("Where a file is used, as far as the scan reached.")]
public sealed class FileWhereUsedResult
{
    [Required]
    [Description("The file asked about.")]
    public string Path { get; set; } = "";

    [Required]
    [Description("The folders looked in.")]
    public List<string> Folders { get; set; } = new List<string>();

    [Required]
    [Description("Every user found: direct ones first, then those through another file.")]
    public List<WhereUsedEntry> Users { get; set; } = new List<WhereUsedEntry>();

    [Description("True when every file in the folders was read.")]
    public bool Complete { get; set; }

    [Description("When not complete: max_files or deadline.")]
    public string? StoppedBy { get; set; }

    [Description("Open documents read in memory.")]
    public int OpenRead { get; set; }

    [Description("Files read from disk.")]
    public int FilesRead { get; set; }

    [Description("Files in the folders the scan did not reach.")]
    public int FilesNotReached { get; set; }

    [Required]
    [Description("Files that could not be read, with the reason.")]
    public List<UnreadableFile> Unreadable { get; set; } = new List<UnreadableFile>();

    [Description("How long the scan took, ms.")]
    public long ElapsedMs { get; set; }

    [Description("The scan's time per file read from disk, ms.")]
    public double MsPerFile { get; set; }

    [Required]
    [Description("Each check made and what it found.")]
    public List<string> Checks { get; set; } = new List<string>();
}
