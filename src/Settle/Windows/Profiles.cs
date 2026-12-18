using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Settle.Windows;

[SupportedOSPlatform("windows")]
internal static partial class Profiles
{
    /// <summary>The Default profile's folder, usually C:\Users\Default, which Windows copies for each new account.</summary>
    public static string DefaultFolder()
    {
        var length = 260;
        while (true)
        {
            var buffer = new char[length];
            if (Get(buffer, ref length))
                return new string(buffer, 0, length - 1);
            var error = Marshal.GetLastPInvokeError();
            if (error != InsufficientBuffer)
                throw new IOException($"Cannot find the Default profile: {new System.ComponentModel.Win32Exception(error).Message}");
        }
    }

    const int InsufficientBuffer = 122;

    static unsafe bool Get(char[] buffer, ref int length)
    {
        fixed (char* start = buffer)
            return GetDefaultUserProfileDirectoryW(start, ref length);
    }

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetDefaultUserProfileDirectoryW(char* profileDir, ref int size);
}
