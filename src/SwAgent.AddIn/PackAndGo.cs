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
