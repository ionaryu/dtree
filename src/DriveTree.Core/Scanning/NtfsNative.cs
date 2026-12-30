using System.ComponentModel;
using System.Runtime.InteropServices;
using DriveTree.Core.Util;
using Microsoft.Win32.SafeHandles;

namespace DriveTree.Core.Scanning;

internal static class NtfsNative
{
    internal const uint FsctlGetNtfsVolumeData = 0x00090064;

    private const uint GenericRead = 0x80000000;
    private const uint FileReadAttributes = 0x00000080;
    private const uint ShareReadWriteDelete = 0x00000007;
    private const uint OpenExisting = 3;
    private const uint FileAttributeNormal = 0x00000080;
    private const uint FileFlagBackupSemantics = 0x02000000;

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct NtfsVolumeData
    {
        public long VolumeSerialNumber;
        public long NumberSectors;
        public long TotalClusters;
        public long FreeClusters;
        public long TotalReserved;
        public uint BytesPerSector;
        public uint BytesPerCluster;
        public uint BytesPerFileRecordSegment;
        public uint ClustersPerFileRecordSegment;
        public long MftValidDataLength;
        public long MftStartLcn;
        public long Mft2StartLcn;
        public long MftZoneStart;
        public long MftZoneEnd;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    public static SafeFileHandle OpenVolume(string rootPath)
    {
        var drive = PathUtil.GetDriveLetter(rootPath);
        var devicePath = $@"\\.\{drive}:";
        var handle = CreateFileW(
            devicePath,
            GenericRead,
            ShareReadWriteDelete,
            IntPtr.Zero,
            OpenExisting,
            FileAttributeNormal,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (error == 5)
                throw new UnauthorizedAccessException("NTFS 빠른 검사에는 관리자 권한이 필요합니다.");
            throw new IOException($"볼륨 {devicePath}을(를) 열지 못했습니다. Win32 오류 {error}.");
        }

        return handle;
    }

    public static NtfsVolumeData GetVolumeData(SafeFileHandle volume)
    {
        var size = (uint)Marshal.SizeOf<NtfsVolumeData>();
        if (!DeviceIoControl(
                volume,
                FsctlGetNtfsVolumeData,
                IntPtr.Zero,
                0,
                out var data,
                size,
                out _,
                IntPtr.Zero))
        {
            var error = Marshal.GetLastWin32Error();
            throw new IOException($"NTFS 볼륨 정보를 읽지 못했습니다. Win32 오류 {error} ({new Win32Exception(error).Message}).");
        }

        return data;
    }

    /// <summary>Returns the 64-bit file reference (including sequence) of the volume root directory.</summary>
    public static ulong TryGetDirectoryFileId(string directoryPath)
    {
        using var handle = CreateFileW(
            PathUtil.ToExtendedPath(directoryPath),
            FileReadAttributes,
            ShareReadWriteDelete,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics,
            IntPtr.Zero);
        if (handle.IsInvalid)
            return 0;

        if (!GetFileInformationByHandle(handle, out var information))
            return 0;

        return ((ulong)information.FileIndexHigh << 32) | information.FileIndexLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        out NtfsVolumeData lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle hFile,
        out ByHandleFileInformation lpFileInformation);
}
