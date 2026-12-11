using Optimizer.Core.Checks;

namespace Optimizer.Core.Tests;

public sealed class RebootPendingTests
{
    [Fact]
    public void Analyze_IgnoresDeleteOnlyTempEntries()
    {
        // 실제 PC에서 흔한 값: 부팅 후 남아 있는 '임시 파일 삭제 예약'
        var renames = new[]
        {
            @"*1\??\C:\Windows\Temp\BC1FC4.tmp", "",
            @"*1\??\C:\Windows\System32\drivers\SET70DB.tmp", "",
            @"*1\??\C:\Users\me\AppData\Local\Temp\INS_754c72ef.TMP", ""
        };

        var info = RebootPending.Analyze(renames, componentPending: false, updatePending: false, fileExists: _ => true);

        Assert.False(info.Any);
        Assert.Equal(0, info.Renames);
        Assert.Empty(info.Evidence);
    }

    [Fact]
    public void Analyze_CountsRealRename()
    {
        var renames = new[]
        {
            @"\??\C:\Windows\System32\old.dll", @"\??\C:\Windows\System32\new.dll"
        };

        var info = RebootPending.Analyze(renames, false, false);

        Assert.True(info.Any);
        Assert.Equal(1, info.Renames);
        Assert.Contains("파일 교체 대기 1건", info.Evidence);
    }

    [Fact]
    public void Analyze_CountsDeleteOfExistingNonTempFile()
    {
        var renames = new[]
        {
            @"*1\??\C:\Program Files\App\locked.dll", ""
        };

        var info = RebootPending.Analyze(renames, false, false, _ => true);

        Assert.Equal(1, info.Renames);
    }

    [Fact]
    public void Analyze_IgnoresDeleteWhenFileIsGone()
    {
        var renames = new[]
        {
            @"*1\??\C:\Program Files\App\already-gone.dll", ""
        };

        var info = RebootPending.Analyze(renames, false, false, _ => false);

        Assert.False(info.Any);
    }

    [Theory]
    [InlineData(true, false, "구성 요소 설치 대기")]
    [InlineData(false, true, "Windows Update 대기")]
    public void Analyze_ReportsSystemKeys(bool component, bool update, string expected)
    {
        var info = RebootPending.Analyze(Array.Empty<string>(), component, update);

        Assert.True(info.Any);
        Assert.Equal(expected, info.Evidence);
    }

    [Fact]
    public void Analyze_EmptyValues_NoPending()
    {
        Assert.False(RebootPending.Analyze(null, false, false).Any);
        Assert.False(RebootPending.Analyze(Array.Empty<string>(), false, false).Any);
    }

    [Theory]
    [InlineData(@"*1\??\C:\Windows\Temp\a.tmp", @"C:\Windows\Temp\a.tmp")]
    [InlineData(@"\??\C:\Windows\a.dll", @"C:\Windows\a.dll")]
    [InlineData(@"!C:\Windows\a.dll", @"C:\Windows\a.dll")]
    public void Normalize_StripsPrefixes(string raw, string expected)
    {
        Assert.Equal(expected, RebootPending.Normalize(raw));
    }
}
