using Optimizer.Core.Checks;

namespace Optimizer.Core.Tests;

public sealed class GpuDriverVersionTests
{
    [Theory]
    [InlineData("32.0.15.8194", "581.94")]
    [InlineData("31.0.15.8194", "581.94")]
    [InlineData("27.21.14.5671", "456.71")]
    [InlineData("31.0.15.5222", "552.22")]
    public void NvidiaMarketingVersion_ConvertsLastFiveDigits(string raw, string expected)
    {
        Assert.Equal(expected, GpuDriverVersion.NvidiaMarketingVersion(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1.2")]
    [InlineData("abc")]
    public void NvidiaMarketingVersion_ReturnsNull_ForUnusableInput(string? raw)
    {
        Assert.Null(GpuDriverVersion.NvidiaMarketingVersion(raw));
    }

    [Fact]
    public void Create_Nvidia_ShowsMarketingVersion()
    {
        var info = GpuDriverVersion.Create(
            "NVIDIA GeForce RTX 5070 Ti",
            "NVIDIA",
            "32.0.15.8194",
            "2025-11-19");

        Assert.NotNull(info);
        Assert.Equal("NVIDIA GeForce RTX 5070 Ti", info!.Name);
        Assert.Equal("NVIDIA", info.Vendor);
        Assert.Equal("581.94", info.DisplayVersion);
        Assert.Equal(new DateTime(2025, 11, 19), info.Date);
    }

    [Fact]
    public void Create_Intel_KeepsRawVersion()
    {
        var info = GpuDriverVersion.Create(
            "Intel(R) Arc(TM) B580 Graphics",
            "Intel Corporation",
            "32.0.101.9175",
            "2026-11-04");

        Assert.NotNull(info);
        Assert.Equal("Intel", info!.Vendor);
        Assert.Equal("32.0.101.9175", info.DisplayVersion);
    }

    [Fact]
    public void Create_Amd_KeepsWindowsVersion()
    {
        var info = GpuDriverVersion.Create(
            "AMD Radeon RX 9070 XT",
            "Advanced Micro Devices, Inc.",
            "32.0.21043.1005",
            "2025-11-19");

        Assert.NotNull(info);
        Assert.Equal("AMD", info!.Vendor);
        Assert.Equal("32.0.21043.1005", info.DisplayVersion);
    }

    [Fact]
    public void Create_IgnoresNonVendorAdapters()
    {
        var info = GpuDriverVersion.Create(
            "Microsoft Basic Display Adapter",
            "Microsoft",
            "10.0.26100.1",
            "2026-01-01");

        Assert.Null(info);
    }

    [Fact]
    public void Create_RequiresParseableDate()
    {
        var info = GpuDriverVersion.Create(
            "NVIDIA GeForce RTX 5070 Ti",
            "NVIDIA",
            "32.0.15.8194",
            "not-a-date");

        Assert.Null(info);
    }

    [Fact]
    public void Create_FallsBackToVendor_WhenNameMissing()
    {
        var info = GpuDriverVersion.Create(null, "NVIDIA", "32.0.15.8194", "2025-11-19");

        Assert.NotNull(info);
        Assert.Equal("NVIDIA", info!.Name);
    }

    [Fact]
    public void Preferred_PicksDiscreteGpu_OverIntelIgpu()
    {
        var igpu = GpuDriverVersion.Create(
            "Intel(R) UHD Graphics 770",
            "Intel Corporation",
            "32.0.101.9175",
            "2026-01-01",
            memoryBytes: 128L * 1024 * 1024)!;

        var dgpu = GpuDriverVersion.Create(
            "NVIDIA GeForce RTX 5070 Ti",
            "NVIDIA",
            "32.0.15.8194",
            "2025-11-19",
            memoryBytes: 16L * 1024 * 1024 * 1024)!;

        // 레지스트리 순서와 무관하게 외장을 고른다.
        Assert.Same(dgpu, GpuDriverVersion.Preferred(new[] { igpu, dgpu }));
        Assert.Same(dgpu, GpuDriverVersion.Preferred(new[] { dgpu, igpu }));
    }

    [Fact]
    public void Preferred_PicksDedicatedMemory_WhenSameVendor()
    {
        // AMD 내장(512 MB)과 NVIDIA 외장(12 GB)이 함께 있는 실제 구성.
        var igpu = GpuDriverVersion.Create(
            "AMD Radeon(TM) Graphics",
            "Advanced Micro Devices, Inc.",
            "32.0.21045.5002",
            "2026-08-17",
            memoryBytes: 512L * 1024 * 1024)!;

        var dgpu = GpuDriverVersion.Create(
            "NVIDIA GeForce RTX 5070",
            "NVIDIA",
            "32.0.16.2147",
            "2026-11-28",
            memoryBytes: 12227L * 1024 * 1024)!;

        Assert.Same(dgpu, GpuDriverVersion.Preferred(new[] { igpu, dgpu }));
    }

    [Fact]
    public void Preferred_PicksAmdDgpu_OverIntelIgpu()
    {
        var igpu = GpuDriverVersion.Create(
            "Intel(R) UHD Graphics 770",
            "Intel Corporation",
            "32.0.101.9175",
            "2026-01-01",
            memoryBytes: 128L * 1024 * 1024)!;

        var dgpu = GpuDriverVersion.Create(
            "AMD Radeon RX 9070 XT",
            "Advanced Micro Devices, Inc.",
            "32.0.21043.1005",
            "2025-11-19",
            memoryBytes: 16L * 1024 * 1024 * 1024)!;

        Assert.Same(dgpu, GpuDriverVersion.Preferred(new[] { igpu, dgpu }));
    }

    [Fact]
    public void Preferred_FallsBackToVendorRank_WhenMemoryUnknown()
    {
        var intel = GpuDriverVersion.Create(
            "Intel(R) UHD Graphics 770",
            "Intel Corporation",
            "32.0.101.9175",
            "2026-01-01")!;

        var nvidia = GpuDriverVersion.Create(
            "NVIDIA GeForce RTX 5070",
            "NVIDIA",
            "32.0.16.2147",
            "2026-11-28")!;

        Assert.Same(nvidia, GpuDriverVersion.Preferred(new[] { intel, nvidia }));
    }

    [Fact]
    public void Preferred_ReturnsNull_ForEmptyList()
    {
        Assert.Null(GpuDriverVersion.Preferred(Array.Empty<GpuDriverInfo>()));
    }
}
