using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git.Tests;

public class DiffParserTests
{
    private const string Header = "diff --git a/f b/f\nindex 111..222 100644\n--- a/f\n+++ b/f\n";

    [Fact]
    public void Diff_NumbersLines()
    {
        var diff = DiffParser.Parse("f", Header + "@@ -1,3 +1,4 @@ class A\n one\n-two\n+TWO\n+extra\n three\n", false);

        var hunk = Assert.Single(diff.Hunks);
        Assert.Equal("@@ -1,3 +1,4 @@ class A", hunk.Header);
        Assert.Equal(
            [
                new DiffLine(DiffLineKind.Context, 1, 1, "one"),
                new DiffLine(DiffLineKind.Removed, 2, null, "two"),
                new DiffLine(DiffLineKind.Added, null, 2, "TWO"),
                new DiffLine(DiffLineKind.Added, null, 3, "extra"),
                new DiffLine(DiffLineKind.Context, 3, 4, "three"),
            ],
            hunk.Lines);
        Assert.False(diff.IsBinary);
    }

    [Fact]
    public void Diff_Binary()
    {
        var diff = DiffParser.Parse("x.png", "diff --git a/x.png b/x.png\nindex 1..2 100644\nBinary files a/x.png and b/x.png differ\n", false);

        Assert.True(diff.IsBinary);
        Assert.Empty(diff.Hunks);
    }

    [Fact]
    public void Diff_IgnoresNoNewlineMarker()
    {
        var diff = DiffParser.Parse("f", Header + "@@ -1 +1 @@\n-a\n\\ No newline at end of file\n+b\n\\ No newline at end of file\n", false);

        Assert.Equal(2, Assert.Single(diff.Hunks).Lines.Count);
    }

    [Fact]
    public void Diff_ContentThatLooksLikeHeadersStaysContent()
    {
        var diff = DiffParser.Parse("f", Header + "@@ -1 +1 @@\n--- old comment\n+++ new comment\n", true);

        Assert.Equal(["-- old comment", "++ new comment"], diff.Hunks[0].Lines.Select(l => l.Text));
        Assert.True(diff.IsTruncated);
    }
}
