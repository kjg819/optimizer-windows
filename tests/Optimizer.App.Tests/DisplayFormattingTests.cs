using Optimizer.Core.Cleanup;
using Optimizer.Infrastructure;
using Optimizer.ViewModels;
using Optimizer.Views;

namespace Optimizer.App.Tests;

public sealed class DisplayFormattingTests
{
    [Fact]
    public void Bytes_KeepsOneDecimalForMegabytes()
    {
        Assert.Equal("1.5 MB", Format.Bytes(1.5 * 1024 * 1024));
        Assert.Equal("500 KB", Format.Bytes(500 * 1024));
    }

    [Fact]
    public void DuplicateGroupRow_SummarizesSizeCountAndWaste()
    {
        var group = new DuplicateGroup(2 * 1024 * 1024, new[] { @"C:\a.bin", @"C:\b.bin", @"C:\c.bin" });

        var row = new DuplicateGroupRow(group);

        Assert.Contains("2 MB", row.SummaryText);
        Assert.Contains("3개", row.SummaryText);
        Assert.Contains(Format.Bytes(4 * 1024 * 1024), row.SummaryText);
        Assert.Equal(3, row.DisplayPaths.Count);
        Assert.False(row.HasMorePaths);
    }

    [Fact]
    public void DuplicateGroupRow_LimitsDisplayedPaths()
    {
        var paths = Enumerable.Range(0, 60).Select(i => $@"C:\f{i}.bin").ToArray();
        var row = new DuplicateGroupRow(new DuplicateGroup(1024, paths));

        Assert.Equal(50, row.DisplayPaths.Count);
        Assert.True(row.HasMorePaths);
        Assert.Contains("10", row.MorePathsText);
    }

    [Fact]
    public void DuplicateGroupRow_UsesFirstPathFolder()
    {
        var row = new DuplicateGroupRow(new DuplicateGroup(1024, new[]
        {
            @"C:\Games\a.bin",
            @"C:\Games\b.bin"
        }));

        Assert.Equal(@"C:\Games", row.FolderPath);
    }

    [Fact]
    public void DuplicateGroupRow_SinglePath_HasNoWaste()
    {
        var row = new DuplicateGroupRow(new DuplicateGroup(1024, new[] { @"C:\only.bin" }));

        Assert.Equal(0, row.WastedBytes);
        Assert.Contains("1개", row.SummaryText);
    }

    [Fact]
    public void DuplicateGroupRow_Exactly50Paths_NoMoreText()
    {
        var paths = Enumerable.Range(0, 50).Select(i => $@"C:\f{i}.bin").ToArray();
        var row = new DuplicateGroupRow(new DuplicateGroup(1024, paths));

        Assert.False(row.HasMorePaths);
        Assert.Equal(string.Empty, row.MorePathsText);
    }

    [Fact]
    public void RestartDetailRow_ReportsNotePresence()
    {
        Assert.True(new RestartDetailRow("A", "재시작 후 적용", "로그아웃만 해도 적용됩니다").HasNote);
        Assert.False(new RestartDetailRow("B", "재시작 후 적용").HasNote);
    }
}
