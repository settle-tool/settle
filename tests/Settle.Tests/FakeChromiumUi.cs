using Settle.Chromium;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>A browser whose UI does what a test says. By default it does not work, as check must never use it.</summary>
internal sealed class FakeChromiumUi : IChromiumUi
{
    /// <summary>Every extension removed, in order: the program, the profile, the page, and the control.</summary>
    public List<string> Removals { get; } = [];

    /// <summary>Whether settle considers the extension gone, while the browser is open.</summary>
    public Func<bool>? Removed { get; private set; }

    /// <summary>What removing an extension does, or null if the browser does not show it.</summary>
    public Action? OnRemove { get; set; }

    /// <summary>Every switch settle set while the browser syncs, in order: the program, the profile, the page, the label, and the value.</summary>
    public List<string> Switches { get; } = [];

    /// <summary>How many times settle opened the browser to set synced switches.</summary>
    public int Launches { get; private set; }

    /// <summary>What setting a synced switch, by its label, to a value does, or null if the browser does not show it.</summary>
    public Action<string, bool>? OnSetSynced { get; set; }

    public void SetSynced(string program, string profile, IReadOnlyList<SyncedSwitch> switches)
    {
        Launches++;
        foreach (var s in switches)
            Assert.True(s.Saved(), "Without the wanted value in the file, nothing shows when sync has started.");
        foreach (var s in switches)
        {
            if (OnSetSynced is null)
            {
                s.Error = new UiException("Edge did not show the switch");
                continue;
            }
            if (s.GreyedOutBy is { } by)
                Set(by, true);
            Set(s, s.On);
            if (s.GreyedOutBy is { } again)
                Set(again, false);

            void Set(SyncedSwitch which, bool on)
            {
                Switches.Add($"{program} [{profile}] {which.Uri} {which.Label} {(on ? "on" : "off")}");
                OnSetSynced(which.Label, on);
            }
        }
        foreach (var s in switches.Concat(switches.Select(s => s.GreyedOutBy).OfType<SyncedSwitch>()).Where(s => s.Error is null && !s.Saved()))
            s.Error = new UiException("Edge did not keep the value");
    }

    public void RemoveExtension(string program, string profile, string uri, string automationId, Func<bool> removed)
    {
        if (OnRemove is null)
            throw new UiException("Chrome did not show the extension");
        Assert.False(removed(), "The extension is already gone.");
        Removals.Add($"{program} [{profile}] {uri} {automationId}");
        Removed = removed;
        OnRemove();
        if (!removed())
            throw new UiException("Chrome did not remove the extension");
    }
}
