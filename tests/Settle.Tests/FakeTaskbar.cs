using Settle.Settings;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>The taskbar's pins as the shell describes them, in memory.</summary>
internal sealed class FakeTaskbar : ITaskbar
{
    /// <summary>The installed apps, and whether each is pinned.</summary>
    public Dictionary<string, bool> Apps { get; } = [];

    /// <summary>Every change, in order, for example "unpin MSEdge" or "explorer pin MSEdge".</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes Explorer fail as it does when it does not show the app.</summary>
    public bool ExplorerFails { get; set; }

    /// <summary>Makes the taskbar keep a pin that it is told to remove.</summary>
    public bool KeepsPins { get; set; }

    public bool? IsPinned(string appUserModelId) => Apps.TryGetValue(appUserModelId, out var pinned) ? pinned : null;

    public void Unpin(string appUserModelId)
    {
        if (KeepsPins)
            throw new ByHandException("the taskbar did not unpin it");
        Change($"unpin {appUserModelId}", appUserModelId, pinned: false);
    }

    public void PinInExplorer(string appUserModelId)
    {
        if (ExplorerFails)
            throw new UiException("Explorer did not show the app");
        Change($"explorer pin {appUserModelId}", appUserModelId, pinned: true);
    }

    void Change(string change, string appUserModelId, bool pinned)
    {
        Assert.Equal(!pinned, Apps[appUserModelId]); // a change is needed, and the app is installed
        Changes.Add(change);
        Apps[appUserModelId] = pinned;
    }
}
