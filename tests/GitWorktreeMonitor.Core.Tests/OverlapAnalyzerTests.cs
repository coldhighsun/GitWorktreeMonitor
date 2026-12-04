using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using GitWorktreeMonitor.Git;

namespace GitWorktreeMonitor.Core.Tests;

public class OverlapAnalyzerTests
{
    private static ChangedRegions Regions(string mergeBase, params (int Start, int End)[] ranges) =>
        new(mergeBase, ranges.Select(r => new LineRange(r.Start, r.End)).ToList());

    [Fact]
    public void Classify_RunsApart_ReturnsSameFile()
    {
        var level = OverlapAnalyzer.Classify([Regions("m", (3, 4), (50, 60)), Regions("m", (10, 20), (100, 100))]);

        Assert.Equal(OverlapLevel.SameFile, level);
    }

    [Fact]
    public void Classify_RunsShareOrBorderALine_ReturnsSameRegion()
    {
        Assert.Equal(OverlapLevel.SameRegion, OverlapAnalyzer.Classify([Regions("m", (10, 20)), Regions("m", (20, 25))]));
        Assert.Equal(OverlapLevel.SameRegion, OverlapAnalyzer.Classify([Regions("m", (10, 20)), Regions("m", (21, 25))]));
        Assert.Equal(OverlapLevel.SameRegion, OverlapAnalyzer.Classify([Regions("m", (1, 2), (30, 30)), Regions("m", (5, 6), (31, 40))]));
    }

    [Fact]
    public void Classify_InsertionsAtTheSamePoint_ReturnsSameRegion()
    {
        Assert.Equal(OverlapLevel.SameRegion, OverlapAnalyzer.Classify([Regions("m", (8, 7)), Regions("m", (8, 7))]));
        Assert.Equal(OverlapLevel.SameFile, OverlapAnalyzer.Classify([Regions("m", (8, 7)), Regions("m", (20, 21))]));
    }

    [Fact]
    public void Classify_NoHunksOnOneSide_ReturnsSameFile()
    {
        // For instance a change of the file mode only
        Assert.Equal(OverlapLevel.SameFile, OverlapAnalyzer.Classify([Regions("m"), Regions("m", (1, 5))]));
    }

    [Fact]
    public void Classify_WholeFileAgainstAnyChange_ReturnsSameRegion()
    {
        var untracked = new ChangedRegions("m", [LineRange.Everything]);

        Assert.Equal(OverlapLevel.SameRegion, OverlapAnalyzer.Classify([untracked, Regions("m", (400, 401))]));
    }

    [Fact]
    public void Classify_DifferentForkPointsOrUnreadable_ReturnsUnknown()
    {
        Assert.Equal(OverlapLevel.Unknown, OverlapAnalyzer.Classify([Regions("m1", (1, 2)), Regions("m2", (50, 60))]));
        Assert.Equal(OverlapLevel.Unknown, OverlapAnalyzer.Classify([Regions("m", (1, 2)), null]));
        Assert.Equal(OverlapLevel.Unknown, OverlapAnalyzer.Classify([null, null]));
    }

    [Fact]
    public void Classify_ThreeWorktrees_AnyConflictingPairWins()
    {
        // The third has another fork point, but the first two already collide
        var level = OverlapAnalyzer.Classify([Regions("m", (5, 6)), Regions("m", (6, 9)), Regions("other", (100, 101))]);

        Assert.Equal(OverlapLevel.SameRegion, level);
    }

    [Fact]
    public void Classify_ThreeWorktreesWithoutConflictButOneUnknown_ReturnsUnknown()
    {
        var level = OverlapAnalyzer.Classify([Regions("m", (5, 6)), Regions("m", (20, 21)), Regions("other", (100, 101))]);

        Assert.Equal(OverlapLevel.Unknown, level);
    }

    [Fact]
    public void ClassifyEach_OnlyTwoOfFourCollide_TheOthersStayQuiet()
    {
        var levels = OverlapAnalyzer.ClassifyEach(
            [Regions("m", (5, 5)), Regions("m", (5, 5)), Regions("m", (2, 2)), Regions("m", (25, 25))]);

        Assert.Equal([OverlapLevel.SameRegion, OverlapLevel.SameRegion, OverlapLevel.SameFile, OverlapLevel.SameFile], levels);
    }

    [Fact]
    public void ClassifyEach_OneCannotBeCompared_OnlyItAndItsPartnersAreUnknown()
    {
        var levels = OverlapAnalyzer.ClassifyEach([Regions("m", (1, 2)), Regions("m", (50, 51)), null]);

        // The third is unknown with both, so the first two are too: each of them could not be compared with it
        Assert.Equal([OverlapLevel.Unknown, OverlapLevel.Unknown, OverlapLevel.Unknown], levels);
    }

    [Fact]
    public void TouchingEach_OnlyTwoOfFourCollide_NamesJustThosePartners()
    {
        var touching = OverlapAnalyzer.TouchingEach(
            [Regions("m", (5, 5)), Regions("m", (5, 5)), Regions("m", (2, 2)), Regions("m", (25, 25))]);

        Assert.Equal([1], touching[0]);
        Assert.Equal([0], touching[1]);
        Assert.Empty(touching[2]);
        Assert.Empty(touching[3]);
    }

    [Fact]
    public void TouchingEach_OneWorktreeTouchesTwoOthers_ListsBoth()
    {
        var touching = OverlapAnalyzer.TouchingEach([Regions("m", (10, 12)), Regions("m", (12, 14)), Regions("m", (9, 10))]);

        Assert.Equal([1, 2], touching[0]);
        Assert.Equal([0], touching[1]);
        Assert.Equal([0], touching[2]);
    }

    [Fact]
    public void TouchingEach_DifferentForkPointsOrUnreadable_AreNotPaired()
    {
        var touching = OverlapAnalyzer.TouchingEach([Regions("m1", (5, 5)), Regions("m2", (5, 5)), null]);

        Assert.All(touching, list => Assert.Empty(list));
    }

    [Fact]
    public void ClassifyEach_CollisionOutranksUnknown()
    {
        var levels = OverlapAnalyzer.ClassifyEach([Regions("m", (5, 6)), Regions("m", (6, 9)), Regions("other", (100, 101))]);

        Assert.Equal([OverlapLevel.SameRegion, OverlapLevel.SameRegion, OverlapLevel.Unknown], levels);
    }
}
