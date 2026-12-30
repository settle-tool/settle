using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>Which browsers have their shortcut on the shared desktop, which every account sees beside its own.</summary>
internal static class SharedDesktopShortcuts
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        DesktopShortcut.Edge(DesktopOwner.EveryAccount),
        DesktopShortcut.Chrome(DesktopOwner.EveryAccount),
    ];
}
