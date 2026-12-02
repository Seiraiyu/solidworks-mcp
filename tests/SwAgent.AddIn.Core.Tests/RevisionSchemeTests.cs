using SwAgent.AddIn.Core;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>Plan 12.F, Task 2 (deviation 2): the revision after the table's last one.</summary>
public class RevisionSchemeTests
{
    [Theory]
    [InlineData(null, "A")]
    [InlineData("", "A")]
    [InlineData("A", "B")]
    [InlineData(" B ", "C")]
    [InlineData("Z", "AA")]
    [InlineData("AZ", "BA")]
    [InlineData("ZZ", "AAA")]
    [InlineData("1", "2")]
    [InlineData("09", "10")]
    [InlineData("99", "100")]
    public void The_next_revision_follows_the_last(string? last, string next) => Assert.Equal(next, RevisionScheme.Next(last));

    [Theory]
    [InlineData("A1")]
    [InlineData("b")]
    [InlineData("-")]
    public void A_last_revision_that_is_neither_letters_nor_a_number_has_no_next(string last) => Assert.Null(RevisionScheme.Next(last));
}
