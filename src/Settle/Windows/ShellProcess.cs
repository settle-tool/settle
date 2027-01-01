using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace Settle.Windows;

/// <summary>
/// Starts programs as the user's shell does: without administrator rights, even when settle has them, because an elevated
/// browser or Explorer is a real harm. An elevated settle uses the shell's token. Making the shell the parent process
/// would do that too, but Chrome cannot start its sandboxed processes then, and exits.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal static unsafe class ShellProcess
{
    /// <exception cref="UiException">The program did not start.</exception>
    public static void Start(string program, string arguments)
    {
        try
        {
            if (Environment.IsPrivilegedProcess)
                StartWithShellToken($"\"{program}\" {arguments}");
            else
                Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = true })?.Dispose(); // the shell lets it inherit no handles
        }
        catch (Win32Exception e)
        {
            throw new UiException($"{program} did not start ({e.Message})");
        }
    }

    /// <summary>
    /// Starts a program that ends, together with every process it started, when the result is disposed. Ending only the program
    /// would leave the processes that a browser starts.
    /// </summary>
    /// <exception cref="UiException">The program did not start.</exception>
    public static ProcessJob StartInJob(string program, string arguments)
    {
        ProcessJob? job = null;
        try
        {
            job = new ProcessJob();
            // Suspended, so that it starts nothing before it is in the job. Without a console, so that it writes nothing to settle's.
            var started = Environment.IsPrivilegedProcess
                ? CreateWithShellToken($"\"{program}\" {arguments}", PROCESS_CREATION_FLAGS.CREATE_SUSPENDED)
                : Create($"\"{program}\" {arguments}", PROCESS_CREATION_FLAGS.CREATE_SUSPENDED | PROCESS_CREATION_FLAGS.DETACHED_PROCESS);
            try
            {
                job.Add(started.hProcess);
                if (PInvoke.ResumeThread(started.hThread) == uint.MaxValue)
                    throw new Win32Exception();
            }
            catch
            {
                PInvoke.TerminateProcess(started.hProcess, 1);
                throw;
            }
            finally
            {
                PInvoke.CloseHandle(started.hThread);
                PInvoke.CloseHandle(started.hProcess);
            }
            return job;
        }
        catch (Exception e)
        {
            job?.Dispose();
            if (e is Win32Exception)
                throw new UiException($"{program} did not start ({e.Message})");
            throw;
        }
    }

    static PROCESS_INFORMATION Create(string command, PROCESS_CREATION_FLAGS flags)
    {
        var startup = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        PROCESS_INFORMATION started;
        fixed (char* commandLine = command + '\0')
            Check(PInvoke.CreateProcess(null, commandLine, null, null, false, flags, null, null, &startup, &started));
        return started;
    }

    static void StartWithShellToken(string command)
    {
        var started = CreateWithShellToken(command, 0);
        PInvoke.CloseHandle(started.hThread);
        PInvoke.CloseHandle(started.hProcess);
    }

    static PROCESS_INFORMATION CreateWithShellToken(string command, PROCESS_CREATION_FLAGS flags)
    {
        if (PInvoke.GetWindowThreadProcessId(PInvoke.GetShellWindow(), out var shellId) == 0)
            throw new UiException("Explorer is not running");
        using var shell = new SafeProcessHandle(
            Checked(PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, shellId)), ownsHandle: true);
        HANDLE opened, copied;
        Check(PInvoke.OpenProcessToken((HANDLE)shell.DangerousGetHandle(), TOKEN_ACCESS_MASK.TOKEN_DUPLICATE, &opened));
        using var shellToken = new SafeAccessTokenHandle(opened);
        const TOKEN_ACCESS_MASK toStartProcesses = TOKEN_ACCESS_MASK.TOKEN_QUERY | TOKEN_ACCESS_MASK.TOKEN_DUPLICATE
            | TOKEN_ACCESS_MASK.TOKEN_ASSIGN_PRIMARY | TOKEN_ACCESS_MASK.TOKEN_ADJUST_DEFAULT | TOKEN_ACCESS_MASK.TOKEN_ADJUST_SESSIONID;
        Check(PInvoke.DuplicateTokenEx(
            opened, toStartProcesses, null, SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation, TOKEN_TYPE.TokenPrimary, &copied));
        using var token = new SafeAccessTokenHandle(copied);

        var startup = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        PROCESS_INFORMATION started;
        fixed (char* commandLine = command + '\0')
            Check(PInvoke.CreateProcessWithToken(copied, 0, null, commandLine, flags, null, null, &startup, &started));
        return started;
    }

    static void Check(bool succeeded)
    {
        if (!succeeded)
            throw new Win32Exception();
    }

    static nint Checked(HANDLE handle) => handle.IsNull ? throw new Win32Exception() : (nint)handle.Value;
}
