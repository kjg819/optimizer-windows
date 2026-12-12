using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Optimizer.Core.Cleanup;

/// <summary>파일 ID(볼륨 일련번호 + 파일 인덱스). 하드링크를 같은 파일로 묶는 데 쓴다.</summary>
internal static class FileIdentity
{
    public static (uint Volume, ulong Index)? TryGet(string path)
    {
        var info = TryGetWithLinks(path);
        return info is { } value ? (value.Volume, value.Index) : null;
    }

    public static (uint Volume, ulong Index, uint Links)? TryGetWithLinks(string path)
    {
        try
        {
            using var handle = File.OpenHandle(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            if (!GetFileInformationByHandle(handle, out var info))
            {
                return null;
            }

            return (
                info.VolumeSerialNumber,
                ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow,
                info.NumberOfLinks);
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle file,
        out ByHandleFileInformation info);
}
