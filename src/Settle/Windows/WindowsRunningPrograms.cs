using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace Settle.Windows;

/// <summary>
/// Finds a program's processes in settle's session by the full path of their image, so that another program with the same file
/// name, such as another channel of the same browser, never counts.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed unsafe class WindowsRunningPrograms : IRunningPrograms
{
    /// <summary>
    /// Any visible top-level window counts, minimized or on another virtual desktop too, because it may hold unsaved work.
    /// </summary>
    public ProgramState State(string program)
    {
        var processes = Find(program);
        var ids = processes.Select(p => (uint)p.Id).ToHashSet();
        processes.ForEach(p => p.Dispose());
        if (ids.Count == 0)
            return ProgramState.NotRunning;
        for (var window = PInvoke.FindWindowEx(HWND.Null, HWND.Null, null, null); window != HWND.Null;
            window = PInvoke.FindWindowEx(HWND.Null, window, null, null))
        {
            uint id;
            if (PInvoke.IsWindowVisible(window) && PInvoke.GetWindowThreadProcessId(window, &id) != 0 && ids.Contains(id))
                return ProgramState.WithWindow;
        }
        return ProgramState.InBackground;
    }

    public void End(string program)
    {
        var processes = Find(program);
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    process.Kill();
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                    // It is exiting already, or it ends with the browser's main process.
                }
            }
            foreach (var process in processes)
                process.WaitForExit(TimeSpan.FromSeconds(10));
        }
        finally
        {
            processes.ForEach(p => p.Dispose());
        }
    }

    static List<Process> Find(string program)
    {
        var session = Process.GetCurrentProcess().SessionId;
        var path = Path.GetFullPath(program);
        var found = new List<Process>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(program)))
        {
            if (process.SessionId == session && string.Equals(ImagePath((uint)process.Id), path, StringComparison.OrdinalIgnoreCase))
                found.Add(process);
            else
                process.Dispose();
        }
        return found;
    }

    /// <summary>The full path of a process's image, or null if settle cannot tell, as for a process that has exited.</summary>
    static string? ImagePath(uint id)
    {
        using var process = new SafeProcessHandle(PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, id), ownsHandle: true);
        if (process.IsInvalid)
            return null;
        var buffer = stackalloc char[32768];
        var size = 32768u;
        return PInvoke.QueryFullProcessImageName((HANDLE)process.DangerousGetHandle(), PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, &size)
            ? new string(buffer, 0, (int)size)
            : null;
    }
}
