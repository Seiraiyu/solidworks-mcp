using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace SwAgent.AddIn.Core;

/// <summary>The maturity a bookmark download takes (EnoSwApiItf's eBookmarkContentMaturity, same values).</summary>
public enum BookmarkMaturity
{
    ReleasedOnly = 0,
    FrozenOrReleased = 1,
    Any = 2,
}

/// <summary>What a bookmark download reported: the add-in's return code, and the files and bookmarks it left aside.</summary>
public sealed class BookmarkDownloadOutcome
{
    public BookmarkDownloadOutcome(int code, IReadOnlyList<string> locallyModified, IReadOnlyList<string> duplicate, IReadOnlyList<string> wrong)
    {
        Code = code;
        LocallyModified = locallyModified;
        Duplicate = duplicate;
        Wrong = wrong;
    }

    public int Code { get; }
    public IReadOnlyList<string> LocallyModified { get; }
    public IReadOnlyList<string> Duplicate { get; }
    public IReadOnlyList<string> Wrong { get; }
}

/// <summary>
/// IEnoSwProgress is the add-in's own interface, known only at run time, so its implementation is emitted: one sealed
/// type per interface, built once, whose Step(actual, total) calls a delegate. Returning false asks the add-in to stop.
/// </summary>
public static class PlatformProgress
{
    const string MeasuredStep = "Step(Int32,Int32):Boolean";

    static readonly object Gate = new object();
    static readonly Dictionary<Type, Type> Built = new Dictionary<Type, Type>();

    public static object Create(Type progressInterface, Func<int, int, bool> step)
    {
        Type type;
        lock (Gate)
        {
            if (!Built.TryGetValue(progressInterface, out type))
            {
                type = Build(progressInterface);
                Built[progressInterface] = type;
            }
        }
        return Activator.CreateInstance(type, step);
    }

    static Type Build(Type iface)
    {
        var step = iface.GetMethod("Step");
        if (step == null || PlatformMembers.SignatureOf(step) != MeasuredStep)
        {
            throw PlatformApi.Unavailable("api_changed",
                $"{iface.Name}.Step is {(step == null ? "missing" : PlatformMembers.SignatureOf(step))}, not {MeasuredStep} as swmcp was measured with",
                iface.Name + ".Step");
        }
        var name = new AssemblyName("SwAgent.PlatformProgress." + Guid.NewGuid().ToString("N"));
        var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule(name.Name);
        var type = module.DefineType("SwAgent.PlatformProgress.Progress",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, typeof(object), new[] { iface });
        var field = type.DefineField("_step", typeof(Func<int, int, bool>), FieldAttributes.Private | FieldAttributes.InitOnly);

        var ctor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, new[] { typeof(Func<int, int, bool>) });
        var il = ctor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes));
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, field);
        il.Emit(OpCodes.Ret);

        var method = type.DefineMethod("Step",
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
            typeof(bool), new[] { typeof(int), typeof(int) });
        il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Callvirt, typeof(Func<int, int, bool>).GetMethod("Invoke"));
        il.Emit(OpCodes.Ret);
        type.DefineMethodOverride(method, step);
        return type.CreateType();
    }
}
