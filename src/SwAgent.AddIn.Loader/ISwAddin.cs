using System.Runtime.InteropServices;

namespace SwAgent.AddIn.Loader;

/// <summary>
/// SOLIDWORKS' ISwAddin (SolidWorks.Interop.swpublished), declared here with its IID and layout so the loader references
/// no SOLIDWORKS assembly: COM matches interfaces by IID, so SOLIDWORKS sees the same interface.
/// </summary>
[ComImport]
[Guid("DA306A0D-EAC5-4406-8610-B1DA805D9270")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISwAddin
{
    bool ConnectToSW([In, MarshalAs(UnmanagedType.IDispatch)] object ThisSW, [In] int Cookie);

    bool DisconnectFromSW();
}
