using System.Collections.Generic;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class SelectionLostContractTests
{
    [Fact]
    public void Each_change_evidence_names_what_was_lost_and_omits_it_when_nothing_was()
    {
        var lost = new List<string> { "face r1.face.x" };
        Assert.Contains("\"selection_lost\":[\"face r1.face.x\"]", JsonCodec.Serialize(new ModelChange { SelectionLost = lost }));
        Assert.Contains("\"selection_lost\"", JsonCodec.Serialize(new AssemblyChange { SelectionLost = lost }));
        Assert.Contains("\"selection_lost\"", JsonCodec.Serialize(new DrawingChange { SelectionLost = lost }));
        Assert.Contains("\"selection_lost\"", JsonCodec.Serialize(new RebuildResult { SelectionLost = lost }));
        Assert.DoesNotContain("selection_lost", JsonCodec.Serialize(new ModelChange()));
    }
}
