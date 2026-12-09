using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Optimizer.Infrastructure;

/// <summary>파일·폴더의 셸 아이콘을 읽는다. SHGetFileInfo 동시 호출을 직렬화한다.</summary>
public static class ShellIcons
{
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;

    private static readonly object Gate = new();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path,
        uint fileAttributes,
        ref ShFileInfo fileInfo,
        uint fileInfoSize,
        uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShStockIconInfo
    {
        public uint Size;
        public IntPtr Icon;
        public int SystemImageIndex;
        public int IconIndex;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Path;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetStockIconInfo(uint iconId, uint flags, ref ShStockIconInfo info);

    private const uint ShgsiIcon = 0x000000100;
    private const uint SiidRecycleBin = 31;

    /// <summary>Windows 기본 휴지통 아이콘.</summary>
    public static ImageSource? LoadRecycleBin()
    {
        lock (Gate)
        {
            try
            {
                var info = new ShStockIconInfo
                {
                    Size = (uint)Marshal.SizeOf<ShStockIconInfo>()
                };

                var result = SHGetStockIconInfo(SiidRecycleBin, ShgsiIcon, ref info);
                if (result != 0 || info.Icon == IntPtr.Zero)
                {
                    return null;
                }

                try
                {
                    return FromHIcon(info.Icon);
                }
                finally
                {
                    DestroyIcon(info.Icon);
                }
            }
            catch
            {
                return null;
            }
        }
    }

    private static ImageSource? FromHIcon(IntPtr handle)
    {
        var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
            handle,
            Int32Rect.Empty,
            BitmapSizeOptions.FromWidthAndHeight(32, 32));
        source.Freeze();
        return source;
    }

    public static ImageSource? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) && !Directory.Exists(path))
        {
            return null;
        }

        var iconPath = path!;

        lock (Gate)
        {
            try
            {
                var info = new ShFileInfo();
                var result = SHGetFileInfo(
                    iconPath,
                    0,
                    ref info,
                    (uint)Marshal.SizeOf<ShFileInfo>(),
                    ShgfiIcon | ShgfiLargeIcon);

                if (result == IntPtr.Zero || info.Icon == IntPtr.Zero)
                {
                    return null;
                }

                try
                {
                    return FromHIcon(info.Icon);
                }
                finally
                {
                    DestroyIcon(info.Icon);
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
