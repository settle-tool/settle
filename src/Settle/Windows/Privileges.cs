using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Settle.Windows;

/// <summary>Turns on privileges that settle's token has but that are off until asked for, as reg load does.</summary>
[SupportedOSPlatform("windows")]
internal static partial class Privileges
{
    const uint AdjustPrivileges = 0x20; // TOKEN_ADJUST_PRIVILEGES
    const uint Query = 0x8; // TOKEN_QUERY
    const uint Enabled = 0x2; // SE_PRIVILEGE_ENABLED
    const int NotAllAssigned = 1300;

    /// <exception cref="UnauthorizedAccessException">settle's token lacks a privilege, as it does when not elevated.</exception>
    public static void Enable(params string[] names)
    {
        if (!OpenProcessToken(GetCurrentProcess(), AdjustPrivileges | Query, out var token))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            foreach (var name in names)
            {
                if (!LookupPrivilegeValueW(null, name, out var luid))
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                var privileges = new TokenPrivileges { Count = 1, Luid = luid, Attributes = Enabled };
                var adjusted = AdjustTokenPrivileges(token, false, in privileges, 0, 0, 0);
                var error = Marshal.GetLastPInvokeError();
                if (!adjusted || error == NotAllAssigned)
                    throw new UnauthorizedAccessException($"settle lacks {name}, which loading another account's settings needs.");
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] // a LUID is two 32-bit halves
    struct TokenPrivileges
    {
        public uint Count;
        public long Luid;
        public uint Attributes;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValueW(string? system, string name, out long luid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(
        nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, in TokenPrivileges newState, int length, nint previous, nint returnLength);
}
