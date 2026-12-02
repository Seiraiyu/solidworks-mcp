using System.Collections.Generic;

namespace SwAgent.AddIn;

/// <summary>One file Pack and Go copied, or tried to: where it came from, where it went, and swPackAndGoSaveStatus_e.</summary>
public sealed class PackedFile
{
    public PackedFile(string source, string savedTo, int status)
    {
        Source = source;
        SavedTo = savedTo;
        Status = status;
    }

    public string Source { get; }

    public string SavedTo { get; }

    public int Status { get; }
}

/// <summary>What Pack and Go did, file by file.</summary>
public sealed class PackAndGoOutcome
{
    public PackAndGoOutcome(IReadOnlyList<PackedFile> files)
    {
        Files = files;
    }

    public IReadOnlyList<PackedFile> Files { get; }
}

/// <summary>swPackAndGoSaveStatus_e by name.</summary>
public static class PackAndGoStatus
{
    public const int Succeed = 0;

    public static string Name(int status) => status switch
    {
        0 => "succeed",
        1 => "user_input_not_correct",
        2 => "file_already_exist",
        3 => "save_to_empty",
        4 => "save_error",
        _ => "status " + status,
    };
}

/// <summary>What Pack and Go is asked to do. Only strings and flags cross into SOLIDWORKS (design 1142).</summary>
public sealed class PackAndGoSpec
{
    public string Folder { get; set; } = "";

    public bool IncludeDrawings { get; set; }

    /// <summary>
    /// Every copy directly in Folder. False, on SOLIDWORKS 2027 SP0, puts each copy under Folder at its full source path
    /// without the drive, not the folders below the top document's (12.D passes); document.pack_and_go refuses it.
    /// </summary>
    public bool Flatten { get; set; } = true;

    public string Prefix { get; set; } = "";

    public string Suffix { get; set; } = "";

    /// <summary>Copy Toolbox parts too. platform.export (8.B) does; document.pack_and_go leaves them where they are.</summary>
    public bool IncludeToolbox { get; set; }
}

/// <summary>A document Pack and Go would copy, and where, before anything is written; Target is empty when it is not copied.</summary>
public sealed class PackAndGoName
{
    public PackAndGoName(string source, string target)
    {
        Source = source;
        Target = target;
    }

    public string Source { get; }

    public string Target { get; }
}
