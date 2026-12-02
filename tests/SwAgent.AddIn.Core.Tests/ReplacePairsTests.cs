using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ReplacePairsTests
{
    [Fact]
    public void Components_pair_by_their_mates_first_then_by_the_nearest_origin()
    {
        var old = new[]
        {
            new ReplacedSide("pin-1", new Point3(0, 0, 0), new[] { "Concentric1", "Coincident1" }),
            new ReplacedSide("pin-2", new Point3(50, 0, 0), new string[0]),
            new ReplacedSide("pin-3", new Point3(100, 0, 0), new string[0]),
        };
        var now = new[]
        {
            new ReplacedSide("longpin-1", new Point3(99, 0, 0), new string[0]),
            new ReplacedSide("longpin-2", new Point3(60, 0, 0), new[] { "coincident1", "Concentric1" }),
            new ReplacedSide("longpin-3", new Point3(49, 0, 0), new string[0]),
        };
        var pairs = ReplacePairs.Pair(old, now);
        Assert.Equal(new[] { "pin-1:longpin-2", "pin-2:longpin-3", "pin-3:longpin-1" }, pairs.Select(p => $"{p.Old.Name}:{p.New.Name}"));
    }

    [Fact]
    public void Different_counts_are_verification_failed()
    {
        var e = Assert.Throws<SwAgentException>(() => ReplacePairs.Pair(
            new[] { new ReplacedSide("pin-1", new Point3(), new string[0]) },
            new ReplacedSide[0]));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
    }
}
