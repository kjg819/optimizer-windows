using System.Runtime.InteropServices;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Checks;

/// <summary>
/// 접근성 '필터 키' 상태를 SystemParametersInfo로 읽고 쓴다.
/// 레지스트리 Flags 값을 직접 해석하면 빌드마다 비트 의미가 달라 오판이 생기므로 API를 쓴다.
/// </summary>
internal static class FilterKeys
{
    private const uint SpiGetFilterKeys = 0x0032;
    private const uint SpiSetFilterKeys = 0x0033;
    private const uint SpifUpdateIniFile = 0x01;
    private const uint SpifSendChange = 0x02;

    /// <summary>FKF_AVAILABLE. 값이 실제로 반영되려면 이 비트가 필요하다.</summary>
    private const uint Available = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct FilterKeysData
    {
        public uint Size;
        public uint Flags;
        public uint WaitMs;
        public uint DelayMs;
        public uint RepeatMs;
        public uint BounceMs;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, ref FilterKeysData data, uint winIni);

    /// <summary>현재 필터 키 플래그. 읽지 못하면 null.</summary>
    public static uint? Read()
    {
        try
        {
            var data = new FilterKeysData { Size = (uint)Marshal.SizeOf<FilterKeysData>() };
            return SystemParametersInfo(SpiGetFilterKeys, data.Size, ref data, 0) ? data.Flags : null;
        }
        catch (Exception ex)
        {
            Log.Warn($"필터 키 상태 읽기 실패: {ex.Message}");
            return null;
        }
    }

    /// <summary>플래그를 바꿔 적용한다. 대기·지연 등 나머지 값은 현재 값을 유지한다.</summary>
    public static bool Write(uint flags)
    {
        try
        {
            var data = new FilterKeysData { Size = (uint)Marshal.SizeOf<FilterKeysData>() };
            if (!SystemParametersInfo(SpiGetFilterKeys, data.Size, ref data, 0))
            {
                return false;
            }

            data.Flags = flags | Available;
            return SystemParametersInfo(SpiSetFilterKeys, data.Size, ref data, SpifUpdateIniFile | SpifSendChange);
        }
        catch (Exception ex)
        {
            Log.Warn($"필터 키 설정 실패: {ex.Message}");
            return false;
        }
    }
}
