using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ReferenceGraphTests
{
    const string Block = @"C:\w\block.SLDPRT";
    const string Sub = @"C:\w\sub.SLDASM";
    const string Top = @"C:\w\top.SLDASM";
    const string Drawing = @"C:\w\block.SLDDRW";

    [Fact]
    public void Paths_compare_full_without_case_or_a_trailing_separator()
    {
        Assert.True(FilePaths.Same(@"C:\W\Parts\..\BLOCK.sldprt", Block));
        Assert.True(FilePaths.Same(@"C:\w\", @"c:\W"));
        Assert.False(FilePaths.Same(@"C:\x\block.SLDPRT", Block));
        Assert.True(FilePaths.SameName(@"D:\elsewhere\Block.sldprt", Block));
        Assert.Equal(@"C:\w", FilePaths.Normalise(@" C:\w\ "));
    }

    [Fact]
    public void Direct_users_store_the_path_sorted_by_file()
    {
        var graph = new ReferenceGraph();
        graph.Add(Sub, new[] { Block });
        graph.Add(Drawing, new[] { @"c:\W\BLOCK.SLDPRT" });
        graph.Add(@"C:\w\other.SLDPRT", new string[0]);
        var hits = graph.UsersOf(Block);
        Assert.Equal(new[] { Drawing, Sub }, hits.Select(h => h.File).ToArray());
        Assert.All(hits, h => Assert.Equal(WhereUsedVia.Direct, h.Via));
        Assert.All(hits, h => Assert.Equal(WhereUsedMatch.StoredPath, h.Match));
        Assert.Equal(new[] { Drawing, Block }, hits[0].Chain.ToArray());
        Assert.Equal(@"c:\W\BLOCK.SLDPRT", hits[0].Stored);
    }

    [Fact]
    public void A_user_through_another_file_has_the_chain_down()
    {
        var graph = new ReferenceGraph();
        graph.Add(Sub, new[] { Block });
        graph.Add(Top, new[] { Sub });
        var hits = graph.UsersOf(Block);
        var top = hits.Single(h => h.File == Top);
        Assert.Equal(WhereUsedVia.Through, top.Via);
        Assert.Equal(Sub, top.Stored);
        Assert.Equal(new[] { Top, Sub, Block }, top.Chain.ToArray());
        Assert.Equal(new[] { Sub, Top }, hits.Select(h => h.File).ToArray());
    }

    [Fact]
    public void A_file_using_it_both_ways_is_direct_once()
    {
        var graph = new ReferenceGraph();
        graph.Add(Sub, new[] { Block });
        graph.Add(Top, new[] { Sub, Block });
        var hits = graph.UsersOf(Block);
        Assert.Equal(2, hits.Count);
        Assert.Equal(WhereUsedVia.Direct, hits.Single(h => h.File == Top).Via);
    }

    [Fact]
    public void Same_name_is_found_when_no_path_matches_and_a_path_match_wins()
    {
        var graph = new ReferenceGraph();
        graph.Add(Sub, new[] { @"D:\old\block.SLDPRT" });
        graph.Add(Top, new[] { @"D:\old\block.SLDPRT", Block });
        var hits = graph.UsersOf(Block);
        Assert.Equal(WhereUsedMatch.SameName, hits.Single(h => h.File == Sub).Match);
        Assert.Equal(@"D:\old\block.SLDPRT", hits.Single(h => h.File == Sub).Stored);
        Assert.Equal(WhereUsedMatch.StoredPath, hits.Single(h => h.File == Top).Match);
    }

    [Fact]
    public void Cycles_end_and_the_file_itself_is_never_its_own_user()
    {
        var graph = new ReferenceGraph();
        graph.Add(Block, new[] { Block });
        graph.Add(Sub, new[] { Block, Top });
        graph.Add(Top, new[] { Sub });
        var hits = graph.UsersOf(Block);
        Assert.Equal(new[] { Sub, Top }, hits.Select(h => h.File).ToArray());
        Assert.Equal(new[] { Top, Sub, Block }, hits[1].Chain.ToArray());
    }

    [Fact]
    public void A_file_added_twice_keeps_what_it_stores_now()
    {
        var graph = new ReferenceGraph();
        graph.Add(Sub, new[] { Block });
        graph.Add(@"c:\w\SUB.sldasm", new string[0]);
        Assert.Empty(graph.UsersOf(Block));
        Assert.Equal(1, graph.Count);
        Assert.Empty(graph.StoredBy(Sub)!);
        Assert.Null(graph.StoredBy(Top));
    }
}
