using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("diag.pack_and_go", typeof(DiagPackAndGoResult), Internal = true)]
[Description("Live testing only (plan 12.D's diagnostic pass): asks SOLIDWORKS' Pack and Go to copy a document as given, with none of document.pack_and_go's refusals except that the folder must be new or empty, and reports what it did: the names it listed before writing; the open documents whose unsaved-changes flag changed after listing and after writing; each file's status, size and its source's size, and whether the bytes are the same; the references each copy stores and the ones SOLIDWORKS resolves while the originals are open; the originals' sizes and times before and after; and how long it took. The copies are left in the folder. Refused unless diagnostics are on.")]
public sealed class DiagPackAndGoRequest
{
    [Description("The document: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("Full path of the folder to copy into: created when missing, refused unless empty.")]
    public string Folder { get; set; } = "";

    [Description("Add the drawings SOLIDWORKS finds beside the models. Default false.")]
    public bool? IncludeDrawings { get; set; }

    [Description("Every copy directly in folder. Default true.")]
    public bool? Flatten { get; set; }

    [Description("Put before every copy's name.")]
    public string? Prefix { get; set; }

    [Description("Put after every copy's name, before its extension.")]
    public string? Suffix { get; set; }
}

[Description("What one Pack and Go did.")]
public sealed class DiagPackAndGoResult
{
    [Required]
    [Description("Each source with the copy Pack and Go listed for it before writing.")]
    public List<DiagPackName> Names { get; set; } = new List<DiagPackName>();

    [Description("Whether the copies written are the ones listed before writing, in the same order.")]
    public bool NamesMatch { get; set; }

    [Required]
    [Description("Open documents whose unsaved-changes flag changed when the names were listed: key: before->after.")]
    public List<string> DirtyAfterNames { get; set; } = new List<string>();

    [Required]
    [Description("Open documents whose unsaved-changes flag changed when the copies were written: key: before->after.")]
    public List<string> DirtyAfterSave { get; set; } = new List<string>();

    [Required]
    [Description("Each file Pack and Go wrote, or tried to.")]
    public List<DiagPackFile> Files { get; set; } = new List<DiagPackFile>();

    [Required]
    [Description("Each original's size and write time before and after: path: bytes a->b, written t1->t2.")]
    public List<string> Originals { get; set; } = new List<string>();

    [Description("Seconds SavePackAndGo took.")]
    public double Seconds { get; set; }
}

[Description("A source and its copy, as Pack and Go listed them before writing.")]
public sealed class DiagPackName
{
    [Required]
    [Description("The source file.")]
    public string Source { get; set; } = "";

    [Required]
    [Description("Its copy; empty when Pack and Go does not copy it.")]
    public string Target { get; set; } = "";
}

[Description("One file Pack and Go wrote, or tried to.")]
public sealed class DiagPackFile
{
    [Required]
    [Description("The source file.")]
    public string Source { get; set; } = "";

    [Required]
    [Description("Where Pack and Go wrote it.")]
    public string SavedTo { get; set; } = "";

    [Required]
    [Description("swPackAndGoSaveStatus_e, by name.")]
    public string Status { get; set; } = "";

    [Description("The copy's size in bytes; 0 when it is not on disk.")]
    public long Bytes { get; set; }

    [Description("The source's size in bytes.")]
    public long SourceBytes { get; set; }

    [Description("Whether the copy's bytes are the source's; absent when either file could not be read.")]
    public bool? SameBytes { get; set; }

    [Required]
    [Description("The references the copy stores (GetDocumentDependencies2, no search).")]
    public List<string> Stored { get; set; } = new List<string>();

    [Required]
    [Description("The references SOLIDWORKS resolves for the copy with search on, while the originals are open.")]
    public List<string> Resolved { get; set; } = new List<string>();
}
