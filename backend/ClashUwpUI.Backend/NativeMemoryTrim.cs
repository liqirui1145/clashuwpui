using System.Runtime.InteropServices;

namespace ClashUwpUI.Backend;

/// <summary>
/// 让空闲页从工作集中回收（SetProcessWorkingSetSize(-1,-1)）。只降低常驻工作集，不改变逻辑内存需求；
/// 被回收的页面在需要时会由系统重新调入，因此仅在空闲周期做低频调用。
/// </summary>
internal static class NativeMemoryTrim
{
    private const uint PROCESS_SET_QUOTA = 0x0100;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    public static void TrimSelf()
    {
        try
        {
            SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
        }
        catch
        {
        }
    }

    public static void TrimProcess(int pid)
    {
        if (pid <= 0)
        {
            return;
        }

        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_INFORMATION, false, pid);
            if (handle != IntPtr.Zero)
            {
                SetProcessWorkingSetSize(handle, (IntPtr)(-1), (IntPtr)(-1));
            }
        }
        catch
        {
        }
        finally
        {
            if (handle != IntPtr.Zero)
            {
                CloseHandle(handle);
            }
        }
    }
}
