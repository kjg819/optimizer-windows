using System.Runtime.InteropServices;

namespace Optimizer.Core.Diagnostics;

/// <summary>기본 디스플레이의 현재/지원 최대 주사율.</summary>
public sealed record DisplayModeInfo(int CurrentHz, int MaxHz, int Width, int Height);

/// <summary>
/// EnumDisplaySettings로 기본 디스플레이가 실제 지원하는 모드를 읽는다.
/// WMI(MaxRefreshRate)는 드라이버에 따라 0이나 잘못된 값을 주기 때문에 보조로 쓴다.
/// 읽기 전용이며 화면 모드를 바꾸지 않는다.
/// </summary>
public static class DisplayModes
{
    private const int EnumCurrentSettings = -1;
    private const int MaxModes = 1024;

    public static DisplayModeInfo? TryReadPrimary()
    {
        try
        {
            var current = CreateDevMode();
            if (!EnumDisplaySettings(null, EnumCurrentSettings, ref current) ||
                current.dmDisplayFrequency <= 0 ||
                current.dmPelsWidth <= 0 ||
                current.dmPelsHeight <= 0)
            {
                return null;
            }

            var max = current.dmDisplayFrequency;

            for (var index = 0; index < MaxModes; index++)
            {
                var mode = CreateDevMode();
                if (!EnumDisplaySettings(null, index, ref mode))
                {
                    break;
                }

                if (mode.dmPelsWidth != current.dmPelsWidth ||
                    mode.dmPelsHeight != current.dmPelsHeight ||
                    mode.dmBitsPerPel != current.dmBitsPerPel ||
                    mode.dmDisplayFrequency < 1 ||
                    mode.dmDisplayFrequency > 1000)
                {
                    continue;
                }

                max = Math.Max(max, mode.dmDisplayFrequency);
            }

            return new DisplayModeInfo(
                current.dmDisplayFrequency,
                Math.Max(max, current.dmDisplayFrequency),
                current.dmPelsWidth,
                current.dmPelsHeight);
        }
        catch
        {
            return null;
        }
    }

    private static DEVMODE CreateDevMode() =>
        new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;

        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }
}

/// <summary>주사율 판정. 테스트 가능한 순수 함수.</summary>
public static class DisplayModeVerdict
{
    public static bool IsBelowMax(int currentHz, int maxHz) => maxHz > currentHz + 1;
}
