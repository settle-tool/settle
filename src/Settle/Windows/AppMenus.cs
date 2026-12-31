using System.Diagnostics;
using Settle.Settings;

namespace Settle.Windows;

/// <summary>
/// The commands in apps' context menus, by their verbs. Windows takes up to a fifth of a second to build a menu, and one menu
/// answers for both Start's pins and the taskbar's, so a run builds each app's once, until it starts to write.
/// </summary>
/// <param name="read">Reads the verbs in an app's menu now, or null if the shell does not list the app.</param>
/// <param name="isInstalled">Whether an app that the shell does not list is installed after all.</param>
/// <param name="patience">How long the shell gets to list an installed app, or null for the usual time.</param>
internal sealed class AppMenus(
    Func<string, IReadOnlyDictionary<string, string>?> read, Func<string, bool> isInstalled, TimeSpan? patience = null)
{
    public const string PinToStart = "PinToStartScreen";
    public const string UnpinFromStart = "UnpinFromStartScreen";

    /// <summary>Settings, which Start always offers to pin or unpin while it answers.</summary>
    public const string SettingsApp = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";

    /// <summary>Far longer than the gap on CI whose length is known, which was over in less than half a second.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    readonly Dictionary<string, IReadOnlyDictionary<string, string>?> kept = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether menus are still kept.</summary>
    public bool Keeps { get; private set; } = true;

    /// <summary>
    /// The verbs in an app's menu, or null if the app is not installed. A menu with neither of Start's commands is never kept,
    /// because Start may only not be answering, which <see cref="StartAnswers"/> must be asked right after.
    /// </summary>
    /// <exception cref="SettingReadException">The app is installed, but the shell does not list it.</exception>
    public IReadOnlyDictionary<string, string>? Verbs(string appUserModelId)
    {
        if (Keeps && kept.TryGetValue(appUserModelId, out var known))
            return known;
        var verbs = ReadListed(appUserModelId);
        if (Keeps && (verbs is null || HasStartCommand(verbs)))
            kept[appUserModelId] = verbs;
        return verbs;
    }

    /// <summary>
    /// Reads an app's menu. The shell's list can lack an installed app for a moment. Taken as not installed, the app would satisfy
    /// false, and settle would report success for a pin that is still there.
    /// </summary>
    IReadOnlyDictionary<string, string>? ReadListed(string appUserModelId)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            if (read(appUserModelId) is { } verbs)
                return verbs;
            if (!isInstalled(appUserModelId))
                return null;
            if (waited.Elapsed > (patience ?? Patience))
                throw new SettingReadException($"{appUserModelId} is installed, but the shell does not list it now. Try again in a moment.");
            Thread.Sleep(100);
        }
    }

    /// <summary>Whether Start answers now, which is always asked afresh.</summary>
    public bool StartAnswers() => read(SettingsApp) is { } verbs && HasStartCommand(verbs);

    /// <summary>Reads every menu afresh from now on, because writes change them, and wait until they have.</summary>
    public void StopKeeping() => Keeps = false;

    static bool HasStartCommand(IReadOnlyDictionary<string, string> verbs) => verbs.ContainsKey(PinToStart) || verbs.ContainsKey(UnpinFromStart);
}
