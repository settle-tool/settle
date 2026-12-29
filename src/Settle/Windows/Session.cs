using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace Settle.Windows;

[SupportedOSPlatform("windows")]
internal static partial class Session
{
    /// <summary>The security identifier of the account settle runs as.</summary>
    public static string UserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!.Value;
    }

    const int CurrentSession = -1;
    const int WtsUserName = 5;
    const int WtsDomainName = 7;

    public static Accounts Accounts()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = Query(WtsUserName);
        var session = string.IsNullOrEmpty(user) ? null : $@"{Query(WtsDomainName)}\{user}";
        return new Accounts(identity.Name, session, new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator));
    }

    static string? Query(int infoClass)
    {
        if (!WTSQuerySessionInformationW(0, CurrentSession, infoClass, out var buffer, out _))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformationW(nint server, int sessionId, int infoClass, out nint buffer, out int bytes);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(nint memory);
}
