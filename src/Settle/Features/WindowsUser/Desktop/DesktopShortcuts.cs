using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Which browsers have their shortcut on the account's own desktop. The machine file has those on the shared one.</summary>
internal static class DesktopShortcuts
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        DesktopShortcut.Edge(DesktopOwner.ThisAccount),
        DesktopShortcut.Chrome(DesktopOwner.ThisAccount),
    ];
}
