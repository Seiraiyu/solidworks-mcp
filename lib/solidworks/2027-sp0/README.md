# SOLIDWORKS 2027 SP0 interop assemblies

Copied unmodified from `SOLIDWORKS\api\redist` of SOLIDWORKS 2027 SP0.0 (3DEXPERIENCE R2027x, sldworks 35.0.0.5115,
assembly version 35.0.0.5115). `redist.txt` beside them is SOLIDWORKS' own statement that these files may be
redistributed unmodified, subject to the SOLIDWORKS license terms.

They are compile-time references only (`Private=false`): SOLIDWORKS loads its own copies at run time, and nothing
this repository builds or ships contains them. Their assembly version changes with every service pack; the loader's
resolver (`src/SwAgent.AddIn.Loader/InteropResolver.cs`) binds the add-in to the running SOLIDWORKS' copies. To build
against a local installation instead, pass `-p:SolidWorksInteropDir=<path to api\redist>\`.