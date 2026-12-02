using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PackAndGoCheckTests
{
    const string Out = @"C:\out";

    static PackFindings Check(IEnumerable<(string Source, string Copy)> copies, Dictionary<string, string[]> stored, Func<string, long?>? size = null) =>
        PackAndGoCheck.Check(Out, copies.Select(c => new PackCopy(c.Source, c.Copy)).ToList(),
            size ?? (_ => 100),
            p => stored.TryGetValue(p, out var r) ? r : new string[0]);

    [Fact]
    public void A_flattened_copy_finds_its_parts_beside_it_though_it_stores_the_originals()
    {
        var f = Check(new[] { (@"C:\src\asm.SLDASM", @"C:\out\asm.SLDASM"), (@"C:\src\parts\gear.SLDPRT", @"C:\out\gear.SLDPRT") },
            new Dictionary<string, string[]> { [@"C:\out\asm.SLDASM"] = new[] { @"C:\src\parts\gear.SLDPRT" } });
        Assert.True(f.Holds);
        var r = Assert.Single(f.References);
        Assert.Equal(PackReferenceState.Inside, r.State);
        Assert.Equal(@"C:\out\gear.SLDPRT", r.FoundAt);
    }

    [Fact]
    public void A_renamed_copy_that_still_stores_the_old_name_is_outside()
    {
        var f = Check(new[] { (@"C:\src\asm.SLDASM", @"C:\out\p-asm.SLDASM"), (@"C:\src\gear.SLDPRT", @"C:\out\p-gear.SLDPRT") },
            new Dictionary<string, string[]> { [@"C:\out\p-asm.SLDASM"] = new[] { @"C:\src\gear.SLDPRT" } });
        Assert.False(f.Holds);
        Assert.Equal(@"C:\src\gear.SLDPRT", Assert.Single(f.Outside).Reference);
    }

    [Fact]
    public void A_renamed_copy_that_stores_the_new_name_is_inside()
    {
        var f = Check(new[] { (@"C:\src\asm.SLDASM", @"C:\out\p-asm.SLDASM"), (@"C:\src\gear.SLDPRT", @"C:\out\p-gear.SLDPRT") },
            new Dictionary<string, string[]> { [@"C:\out\p-asm.SLDASM"] = new[] { @"C:\src\p-gear.SLDPRT" } });
        Assert.True(f.Holds);
        Assert.Equal(@"C:\out\p-gear.SLDPRT", Assert.Single(f.References).FoundAt);
    }

    [Fact]
    public void A_kept_structure_is_found_by_its_relative_path()
    {
        var f = Check(new[] { (@"C:\src\asm.SLDASM", @"C:\out\asm.SLDASM"), (@"C:\src\parts\gear.SLDPRT", @"C:\out\parts\gear.SLDPRT") },
            new Dictionary<string, string[]> { [@"C:\out\asm.SLDASM"] = new[] { @"C:\src\parts\gear.SLDPRT" } });
        Assert.True(f.Holds);
        Assert.Equal(@"C:\out\parts\gear.SLDPRT", Assert.Single(f.References).FoundAt);
    }

    [Fact]
    public void A_document_pack_and_go_did_not_copy_is_kept_outside()
    {
        var f = Check(new[] { (@"C:\src\asm.SLDASM", @"C:\out\asm.SLDASM"), (@"C:\toolbox\bolt.SLDPRT", "") },
            new Dictionary<string, string[]> { [@"C:\out\asm.SLDASM"] = new[] { @"C:\toolbox\bolt.SLDPRT" } });
        Assert.True(f.Holds);
        Assert.Equal(@"C:\toolbox\bolt.SLDPRT", Assert.Single(f.KeptOutside));
        Assert.Equal(PackReferenceState.KeptOutside, Assert.Single(f.References).State);
    }

    [Fact]
    public void A_reference_to_a_file_nothing_copied_is_outside()
    {
        var f = Check(new[] { (@"C:\src\asm.SLDASM", @"C:\out\asm.SLDASM") },
            new Dictionary<string, string[]> { [@"C:\out\asm.SLDASM"] = new[] { @"C:\elsewhere\nut.SLDPRT" } });
        Assert.False(f.Holds);
        Assert.Single(f.Outside);
    }

    [Fact]
    public void A_copy_missing_or_empty_fails()
    {
        var f = Check(new[] { (@"C:\src\a.SLDPRT", @"C:\out\a.SLDPRT"), (@"C:\src\b.SLDPRT", @"C:\out\b.SLDPRT") },
            new Dictionary<string, string[]>(), p => p.EndsWith("a.SLDPRT") ? (long?)null : 0);
        Assert.False(f.Holds);
        Assert.Equal(new[] { @"C:\out\a.SLDPRT", @"C:\out\b.SLDPRT" }, f.Missing);
    }

    [Fact]
    public void Inside_means_below_the_folder_not_beside_it()
    {
        Assert.True(PackAndGoCheck.Inside(Out, @"C:\out\a.SLDPRT"));
        Assert.True(PackAndGoCheck.Inside(Out, @"C:\OUT\sub\a.SLDPRT"));
        Assert.False(PackAndGoCheck.Inside(Out, @"C:\outside\a.SLDPRT"));
        Assert.False(PackAndGoCheck.Inside(Out, ""));
    }
}
