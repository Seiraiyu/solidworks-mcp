using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("document.pack_and_go", typeof(DocumentPackAndGoResult))]
[Description("Copies a saved part, assembly or drawing, with every document it uses, into a folder with SOLIDWORKS' Pack and Go; the copies refer to each other. Refused before SOLIDWORKS is asked: a document never saved, or one it uses; any of them with unsaved changes (Pack and Go copies what SOLIDWORKS holds in memory, not the file; save with document.save first); a 3DEXPERIENCE document (use platform.export); a target file that exists; and the document's own folder with no prefix or suffix. include_drawings adds the drawings SOLIDWORKS finds beside the models. Every copy goes directly in folder: flatten must be true or absent, because SOLIDWORKS 2027 SP0 keeps each copy's full source path when it does not flatten, so false is refused. prefix and suffix rename every copy. Toolbox parts and files Pack and Go does not copy keep pointing at their originals (kept_outside). The copies are not opened, and the open documents keep their own files. Checked on disk: every copy was written by this call and is not empty; every reference a copy stores names a copy that SOLIDWORKS finds in the folder before the original (found_at), or is kept_outside; and the originals' sizes and times are unchanged. A failed check deletes every file the call wrote, and says so; so does a Pack and Go that does not list the document itself, before anything is written. SOLIDWORKS marks an open assembly it packs, and its drawing with include_drawings, as having unsaved changes, and the API cannot clear that: the result lists them in marked_dirty, nothing is saved behind you, and since nothing had changed, discarding loses nothing.")]
public sealed class DocumentPackAndGoRequest
{
    [Description("The document: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("Full path of the folder to copy into; created when missing.")]
    public string Folder { get; set; } = "";

    [Description("Add the drawings SOLIDWORKS finds beside the models that show them. Default false.")]
    public bool? IncludeDrawings { get; set; }

    [Description("Put every copy directly in folder. Default true, and only true is offered: SOLIDWORKS 2027 SP0 keeps each copy's full source path when it does not flatten, so false is refused.")]
    public bool? Flatten { get; set; }

    [Description("Put before every copy's file name.")]
    public string? Prefix { get; set; }

    [Description("Put after every copy's file name, before its extension.")]
    public string? Suffix { get; set; }
}

[Description("What Pack and Go copied, and how the copies were checked.")]
public sealed class DocumentPackAndGoResult
{
    [Required]
    [Description("The document packed, which keeps its own file.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("The folder the copies are in.")]
    public string Folder { get; set; } = "";

    [Required]
    [Description("Each document copied, with its copy.")]
    public List<PackedCopy> Copies { get; set; } = new List<PackedCopy>();

    [Required]
    [Description("Documents Pack and Go did not copy (Toolbox parts): the copies still use these originals.")]
    public List<string> KeptOutside { get; set; } = new List<string>();

    [Required]
    [Description("Every reference the copies store, and the file it is found at.")]
    public List<PackedReference> References { get; set; } = new List<PackedReference>();

    [Required]
    [Description("Open documents SOLIDWORKS marked as having unsaved changes while packing, though nothing changed.")]
    public List<string> MarkedDirty { get; set; } = new List<string>();

    [Description("Seconds Pack and Go took.")]
    public double Seconds { get; set; }
}

[Description("A document and its copy.")]
public sealed class PackedCopy
{
    [Required]
    [Description("The original file.")]
    public string Source { get; set; } = "";

    [Required]
    [Description("The copy.")]
    public string Copy { get; set; } = "";

    [Description("The copy's size in bytes.")]
    public long Bytes { get; set; }
}

[Description("A reference a copy stores, and where it is found.")]
public sealed class PackedReference
{
    [Required]
    [Description("The copy that stores it.")]
    public string Copy { get; set; } = "";

    [Required]
    [Description("The path the copy stores.")]
    public string Reference { get; set; } = "";

    [Required]
    [Description("The file SOLIDWORKS opens for it: a copy in the folder, or the original when it is kept outside.")]
    public string FoundAt { get; set; } = "";

    [Description("True when it is a document Pack and Go did not copy.")]
    public bool KeptOutside { get; set; }
}
