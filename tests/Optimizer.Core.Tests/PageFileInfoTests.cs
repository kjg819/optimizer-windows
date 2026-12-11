using Optimizer.Core.Checks;

namespace Optimizer.Core.Tests;

public sealed class PageFileInfoTests
{
    [Fact]
    public void Parse_ReadsSystemManagedEntry()
    {
        var entries = PageFileInfo.Parse(new[] { @"C:\pagefile.sys 0 0" });

        var entry = Assert.Single(entries);
        Assert.True(entry.IsSystemManaged);
        Assert.Equal("C:", entry.Drive);
        Assert.Equal("C: 시스템 관리", PageFileInfo.Describe(entries));
    }

    [Fact]
    public void Parse_ReadsCustomSize()
    {
        var entries = PageFileInfo.Parse(new[] { @"C:\pagefile.sys 4096 8192" });

        var entry = Assert.Single(entries);
        Assert.False(entry.IsSystemManaged);
        Assert.Equal(4096, entry.InitialMb);
        Assert.Equal(8192, entry.MaximumMb);
        Assert.Equal("C: 사용자 지정 4,096–8,192 MB", PageFileInfo.Describe(entries));
    }

    [Fact]
    public void Parse_NormalizesDriveLetterToUppercase()
    {
        var entries = PageFileInfo.Parse(new[] { @"c:\pagefile.sys 0 0" });

        Assert.Equal("C:", Assert.Single(entries).Drive);
    }

    [Fact]
    public void Parse_ReadsMultipleDrives()
    {
        var entries = PageFileInfo.Parse(new[]
        {
            @"C:\pagefile.sys 0 0",
            @"D:\pagefile.sys 2048 2048"
        });

        Assert.Equal(2, entries.Count);
        Assert.Equal("C: 시스템 관리 / D: 사용자 지정 2,048 MB", PageFileInfo.Describe(entries));
        Assert.Equal("C: / D:", PageFileInfo.DriveList(entries));
    }

    [Fact]
    public void Parse_IgnoresBlankAndMalformedEntries()
    {
        var entries = PageFileInfo.Parse(new[] { "", "  ", @"C:\pagefile.sys", @"C:\pagefile.sys 0", "not a page file" });

        Assert.Empty(entries);
        Assert.Equal("없음", PageFileInfo.Describe(entries));
        Assert.Equal(string.Empty, PageFileInfo.DriveList(entries));
    }

    [Fact]
    public void Parse_HandlesNull()
    {
        Assert.Empty(PageFileInfo.Parse(null));
    }

    [Theory]
    [InlineData(512, true)]
    [InlineData(1023, true)]
    [InlineData(1024, false)]
    [InlineData(4096, false)]
    public void IsTooSmall_UsesOneGigabyteThreshold(int maximumMb, bool expected)
    {
        var entries = PageFileInfo.Parse(new[] { $@"C:\pagefile.sys 256 {maximumMb}" });

        Assert.Equal(expected, PageFileInfo.IsTooSmall(entries));
    }

    [Fact]
    public void IsTooSmall_IgnoresSystemManagedEntries()
    {
        var entries = PageFileInfo.Parse(new[]
        {
            @"C:\pagefile.sys 0 0",
            @"D:\pagefile.sys 256 512"
        });

        Assert.False(PageFileInfo.IsTooSmall(entries));
    }

    [Fact]
    public void IsTooSmall_SumsMultipleCustomEntries()
    {
        var entries = PageFileInfo.Parse(new[]
        {
            @"C:\pagefile.sys 256 512",
            @"D:\pagefile.sys 256 512"
        });

        Assert.False(PageFileInfo.IsTooSmall(entries));
    }

    [Fact]
    public void Catalog_PageFileCheck_IsDisplayOnly()
    {
        var check = SystemCheckCatalog.CreateAll().Single(c => c.Id == "storage.pagefile");

        Assert.False(check.HasFix);
        Assert.Contains("페이지 파일", check.Description);
    }
}
