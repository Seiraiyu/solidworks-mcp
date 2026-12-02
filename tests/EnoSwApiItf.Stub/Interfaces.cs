// Declarations of the members of SOLIDWORKS R2027x's EnoSwApiItf.dll (assembly 1.0.0.0, token 0c7b5d111bdc8ace) that
// solidworks-mcp's platform bridge calls, with the names, GUIDs and signatures its metadata gives (read 2026-12-02,
// design 1124). A test-only stand-in: it holds none of Dassault Systemes' code, the add-in never references it, and it
// is never shipped.
using System.Runtime.InteropServices;

namespace EnoSwApiItf;

[ComVisible(true), Guid("3c6fb1bd-0d89-4dbf-84be-b55d54022bd6"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwInterface
{
    object? GetManager(string capability);
}

public enum EnoSwConnectionStatus { notConnected = 0, connecting = 1, connected = 2, disconnecting = 3 }

[ComVisible(true), Guid("afac6edc-cf6a-4728-a4fc-bfeaa92b7cb4"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwConnection2
{
    EnoSwConnectionStatus GetConnectionStatus();
}

public enum FileStatus
{
    UnknownByServer = 0, ModifiedInCADSession = 1, ModifiedSinceDownload = 2, UnmodifiedSinceDownload = 3,
    LocalFileOlderThanServerFile = 4, ModifiedBySynchronization = 5,
}

[ComVisible(true), Guid("8c0cf929-c4f1-4a15-83ff-2bec70eb4641"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwApi
{
    bool GetTenant(out string tenantName);
    string GetPlatformUrl();
    string GetWorkFolder();
    string GetPhidForFile(string path);
    FileStatus GetFileStatus(string path);
    string IsFileInWorkFolder(string phid);
}

[ComVisible(true), Guid("7c378f5f-c314-4c31-a781-b843e0ee97cf"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwApi3 : IEnoSwApi
{
    string GetRevision(string phid);
    string GetMaturityState(string phid);
}

[ComVisible(true), Guid("83f10dc9-9fa8-4d48-a61e-69b098219785"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwRevisions
{
    string GetRevisions(string phid);
}

[ComVisible(true), Guid("9d1fe224-c6fe-41e4-949f-d883a0acef59"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwRelations4
{
    string GetBookmarks(string physicadId, bool withParent);
}

[ComVisible(true), Guid("4bf27d8d-387b-4269-8511-d257734df13c"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwRelations5
{
    string[] GetDrawings(string[] physicalids);
}

[ComVisible(true), Guid("74d84991-56f3-46a7-8977-25aa27117d0a"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwRecentBookmarks
{
    string Get();
}

public enum EnoSwMySessionStatus
{
    undefined = 0, newInCAD = 1, unknownByServer = 2, knownByServer_localFileOlderThanServerFile = 3,
    knownByServer_metadataHaveChangedOnServer = 4, knownByServer_modifiedInCADSession = 5,
    knownByServer_modifiedSinceDownload = 6, knownByServer_unmodifiedSinceDownload = 7, knownByServer_modifiedBySynchronization = 8,
}

[ComVisible(true), Guid("9a269a12-8b5a-45ed-9b8d-4c494eaf97be"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwMySession
{
    EnoSwMySessionStatus GetSessionStatus(string fileFullPath, string configurationName);
}

[ComVisible(true), Guid("1edf28c8-8059-4467-900b-02faa432459b"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwOpen3
{
    string Export(string phid, string targetDirectory);
    string GetWorkFolder();
}

[ComVisible(true), Guid("c0b70e13-1959-4dd1-80bf-1027a2e16878"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwProgress
{
    bool Step(int actual, int total);
}

public enum eBookmarkContentType { EnoSwBCType_AllFiles = 0 }

public enum eBookmarkContentMaturity { EnoSwBCMaturity_ReleasedOnly = 0, EnoSwBCMaturity_FrozenOrReleased = 1, EnoSwBCMaturity_Any = 2 }

[ComVisible(true), Guid("5556de3d-8f3c-464e-b41f-9a6ce9690820"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwBookmarkDownload
{
    int Download(string bookmarkId, eBookmarkContentType bct, eBookmarkContentMaturity bcm, IEnoSwProgress progress);
    string TargetFolder { get; set; }
    string[] DuplicateBookmarks { get; }
    string[] WrongBookmarks { get; }
    string[] LocallyModifiedFiles { get; }
    bool IsUpToDate(string bookmarkId);
}

[ComVisible(true), Guid("4d28881b-c866-4ae2-a9fa-da96440ca949"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwBookmarkDownload3
{
    int CheckBeforeDownload(string bookmarkId, eBookmarkContentType bct, eBookmarkContentMaturity bcm, IEnoSwProgress progress);
}

/// <summary>Writes to the platform; the bridge must never call it (PlatformApiTests).</summary>
[ComVisible(true), Guid("486efd4a-a8d0-441f-98ae-d5af958ead22"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IEnoSwAuthoring
{
    string AddToBookmark(string bookmarkId, string[] phids);
    string[] Delete(string[] phids);
}
