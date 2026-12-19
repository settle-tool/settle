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

    /// <summary>The full names of this account's packages of a package family, usually one.</summary>
    public static List<string> FullNames(string family)
    {
        uint count = 0, length = 0;
        WIN32_ERROR error;
        fixed (char* name = family)
        {
            error = PInvoke.GetPackagesByPackageFamily(name, &count, null, &length, null);
            if (error == WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
            {
                var names = new PWSTR[count];
                var buffer = new char[length];
                fixed (PWSTR* n = names)
                fixed (char* b = buffer)
                {
                    error = PInvoke.GetPackagesByPackageFamily(name, &count, n, &length, b);
                    if (error == WIN32_ERROR.ERROR_SUCCESS)
                        return [.. names.Take((int)count).Select(n => n.ToString())];
                }
            }
        }
        return error == WIN32_ERROR.ERROR_SUCCESS
            ? []
            : throw new IOException($"cannot list the packages of {family}: {new Win32Exception((int)error).Message}");
    }
}
