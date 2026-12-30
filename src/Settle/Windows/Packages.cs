using System.ComponentModel;
using System.Runtime.Versioning;
using Settle.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.WinRT;
using static Settle.Windows.WinRt;

namespace Settle.Windows;

[SupportedOSPlatform("windows10.0.22000")]
internal static unsafe class Packages
{
    static readonly Guid PackageManager = new("9a7d4b65-5e8f-4fc7-a2e5-7f6925cb8b53");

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

    /// <summary>
    /// Uninstalls a package family for this account, as Settings does: other accounts keep it, and its data goes with it.
    /// Needs no administrator rights.
    /// </summary>
    /// <exception cref="ByHandException">Windows did not uninstall it.</exception>
    public static void Remove(string family)
    {
        try
        {
            using var manager = Activate("Windows.Management.Deployment.PackageManager", PackageManager);
            foreach (var fullName in FullNames(family))
            {
                using var name = new Text(fullName);
                nint result;
                Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, nint*, int>)Method(manager, 8))(manager, name.Handle, &result)); // IPackageManager.RemovePackageAsync
                using var operation = new Pointer(result);
                Await(operation, TimeSpan.FromMinutes(2), "Windows");
            }
        }
        catch (Exception e) when (UiAutomation.IsUiError(e) || e is IOException)
        {
            throw new ByHandException($"Windows did not uninstall it ({e.Message})");
        }
        if (IsInstalled(family))
            throw new ByHandException("Windows reported success, but the app is still there");
    }
}
