using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Settle.Windows;

[SupportedOSPlatform("windows10.0.22000")]
internal sealed unsafe class WindowsShortcuts : IShortcuts
{
    const string Pattern = "*.lnk";

    public string Desktop(DesktopOwner owner) => Environment.GetFolderPath(
        owner == DesktopOwner.EveryAccount ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory);

    public IReadOnlyList<Shortcut> OnDesktop(DesktopOwner owner) => In(Desktop(owner), SearchOption.TopDirectoryOnly);

    public IReadOnlyList<Shortcut> InStart(DesktopOwner owner) =>
    [
        .. In(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), SearchOption.AllDirectories),
        .. owner == DesktopOwner.EveryAccount ? [] : In(Environment.GetFolderPath(Environment.SpecialFolder.Programs), SearchOption.AllDirectories),
    ];

    public void Delete(Shortcut shortcut) => File.Delete(shortcut.Path);

    public void CopyToDesktop(Shortcut shortcut, DesktopOwner owner) =>
        File.Copy(shortcut.Path, Path.Combine(Desktop(owner), Path.GetFileName(shortcut.Path)), overwrite: false);

    static List<Shortcut> In(string folder, SearchOption depth) => !Directory.Exists(folder) ? [] :
    [
        .. Directory.EnumerateFiles(folder, Pattern, depth).Select(path => new Shortcut(
            path,
            Property(path, PInvoke.PKEY_AppUserModel_ID),
            Property(path, PInvoke.PKEY_Link_TargetParsingPath) ?? "",
            Property(path, PInvoke.PKEY_Link_Arguments) ?? "")),
    ];

    /// <summary>A text property of a file as the shell reads it, or null if the file has none.</summary>
    static string? Property(string path, PROPERTYKEY key)
    {
        try
        {
            if (ContextMenu.Item(path) is not IShellItem2 item)
                return null;
            item.GetString(key, out var text);
            try
            {
                return text.ToString();
            }
            finally
            {
                PInvoke.CoTaskMemFree(text.Value);
            }
        }
        catch (Exception e) when (UiAutomation.IsUiError(e) || e is ArgumentException)
        {
            return null; // the shell reports a missing property as an error
        }
    }
}
