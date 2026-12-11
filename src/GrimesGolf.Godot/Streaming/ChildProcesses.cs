using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GrimesGolf.Game.Streaming;

/// <summary>
/// Ties programs the game starts to the game itself: when the game ends, however it ends (closed, crashed, stopped
/// from Task Manager), Windows stops them too. Without it a crash would leave ffmpeg capturing the screen and the
/// video server holding its ports. A Windows job object with "kill on close": the game holds the only handle, which
/// Windows closes with the process. Elsewhere it does nothing.
/// </summary>
internal static class ChildProcesses
{
    private static readonly object Gate = new();
    private static IntPtr _job;

    /// <summary>From now on <paramref name="process"/> can't outlive the game. False if Windows wouldn't have it.</summary>
    public static bool Tie(Process process)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            lock (Gate)
            {
                if (_job == IntPtr.Zero)
                {
                    IntPtr job = CreateJobObject(IntPtr.Zero, null);
                    if (job == IntPtr.Zero) return false;
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION { BasicLimitInformation = { LimitFlags = KillOnJobClose } };
                    int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
                    IntPtr memory = Marshal.AllocHGlobal(size);
                    try
                    {
                        Marshal.StructureToPtr(info, memory, false);
                        if (!SetInformationJobObject(job, ExtendedLimitInformation, memory, (uint)size)) { CloseHandle(job); return false; }
                    }
                    finally { Marshal.FreeHGlobal(memory); }
                    _job = job;
                }
                return AssignProcessToJobObject(_job, process.Handle);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or EntryPointNotFoundException or DllNotFoundException)
        {
            return false;
        }
    }

    private const uint KillOnJobClose = 0x2000;
    private const int ExtendedLimitInformation = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
