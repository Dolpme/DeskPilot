using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DeskPilot.Windows;

internal static class WindowsFileIdentity
{
    public static string? Read(string path)
    {
        // Zero desired access: metadata query only, with read/write/delete sharing.
        // Network/FAT providers may not supply FileIdInfo; callers retain path references.
        using var handle=CreateFile(path,0,7,0,3,0x02000000,0);
        if(handle.IsInvalid || !GetFileInformationByHandleEx(handle,18,out var info,(uint)Marshal.SizeOf<FileIdInfo>())) return null;
        return $"{info.VolumeSerial:X16}:{info.Low:X16}{info.High:X16}";
    }
    [StructLayout(LayoutKind.Sequential)] private struct FileIdInfo { public ulong VolumeSerial,Low,High; }
    [DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern SafeFileHandle CreateFile(string name,uint desiredAccess,uint share,nint security,uint disposition,uint flags,nint template);
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file,int infoClass,out FileIdInfo info,uint size);
}
