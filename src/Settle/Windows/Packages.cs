using System.ComponentModel;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Settle.Windows;

[SupportedOSPlatform("windows10.0.22000")]
internal static unsafe class Packages
{
    /// <summary>Whether this account has a package of a package family.</summary>
    public static bool IsInstalled(string family)
    {
        uint count = 0, length = 0;
        WIN32_ERROR error;
        fixed (char* name = family)
            error = PInvoke.GetPackagesByPackageFamily(name, &count, null, &length, null);
        return error switch
        {
            WIN32_ERROR.ERROR_SUCCESS or WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER => count > 0, // only the count is needed
            _ => throw new IOException(
                $"cannot tell whether the package {family} is installed: {new Win32Exception((int)error).Message}"),
        };
    }
}
