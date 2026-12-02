using System;
using System.Collections.Generic;

namespace SwAgent.AddIn;

/// <summary>Mirror and replace (plan 12.C). Task 4 replaces these stubs.</summary>
internal sealed partial class SolidWorksAssembly
{
    public IReadOnlyList<object> Mirrors() => throw new NotSupportedException("plan 12.C Task 4");

    public MirrorFacts ReadMirror(object mirror) => throw new NotSupportedException("plan 12.C Task 4");

    public object? Mirror(ComponentMirrorSpec spec, out string tried) => throw new NotSupportedException("plan 12.C Task 4");

    public void DeleteMirrors(IReadOnlyList<object> mirrors) => throw new NotSupportedException("plan 12.C Task 4");

    public FileConfigurationFacts ConfigurationsOf(string path) => throw new NotSupportedException("plan 12.C Task 4");

    public bool Replace(ReplaceSpec spec, out string tried) => throw new NotSupportedException("plan 12.C Task 4");
}
