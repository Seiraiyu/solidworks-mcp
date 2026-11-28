namespace SwAgent.AddIn.Core;

/// <summary>
/// What the loader (SwAgent.AddIn.Loader, the class SOLIDWORKS activates) calls on the add-in. It is defined here so the
/// loader needs no SOLIDWORKS types: the add-in's own SOLIDWORKS references bind only after the loader's resolver is in.
/// </summary>
public interface IAddInEntry
{
    /// <summary>ISwAddin.ConnectToSW: <paramref name="solidWorks"/> is SOLIDWORKS' ISldWorks.</summary>
    bool Connect(object solidWorks, int cookie);

    /// <summary>ISwAddin.DisconnectFromSW.</summary>
    bool Disconnect();
}

/// <summary>Where the loader finds the add-in: beside itself, by file and class name.</summary>
public static class AddInEntry
{
    public const string AssemblyFileName = "SwAgent.AddIn.dll";

    public const string ClassName = "SwAgent.AddIn.SwAgentAddIn";
}
