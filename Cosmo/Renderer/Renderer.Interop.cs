
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Cosmo;

public unsafe partial class Renderer
{
	[DllImport("libc", SetLastError = true, EntryPoint = "write")]
	internal static extern int libcWrite(int fd, byte* buf, uint len);

	[DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetStdHandle")]
	internal static extern IntPtr k32GetStdHandle(int nStdHandle);

	[DllImport("kernel32.dll", EntryPoint = "WriteFile")]
	internal static extern bool k32WriteFile(nint fFile, byte* lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, nint lpOverlapped);

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    internal static extern void winmmTimeBeginPeriod(int Period);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    internal static extern void winmmTimeEndPeriod(int Period);
}

public static partial class ThreadAffinity
{
    // Windows
    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nuint SetThreadAffinityMask(nint hThread, nuint mask);

    // Linux
    [LibraryImport("libc", SetLastError = true)]
    private static partial int sched_setaffinity(nint pid, nint cpusetsize, ref ulong cpuset);

    public static void PinCurrentThread(int processor)
    {
        if (OperatingSystem.IsWindows())
        {
            if (SetThreadAffinityMask(GetCurrentThread(), 1u << processor) == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        else if (OperatingSystem.IsLinux())
        {
            ulong mask = 1UL << processor;
            if (sched_setaffinity(0, sizeof(ulong), ref mask) != 0)
                throw new Exception("sched_setaffinity failed");
        }
        else
        {
            throw new PlatformNotSupportedException();
        }
    }
}