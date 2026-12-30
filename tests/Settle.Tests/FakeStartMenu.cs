using Settle.Settings;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>Start's pins as the shell describes them, in memory. Settings is installed and pinned, as on a clean install.</summary>
internal sealed class FakeStartMenu : IStartMenu
{
    public const string Settings = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";

    public FakeStartMenu() => Apps[Settings] = PinOffer.Unpin;

    /// <summary>The installed apps, and what each one's context menu offers.</summary>
    public Dictionary<string, PinOffer> Apps { get; } = [];

    /// <summary>What an app's menu offers once it is unpinned, where that is not <see cref="PinOffer.Pin"/>, as for Edge.</summary>
    public Dictionary<string, PinOffer> OnceUnpinned { get; } = [];

    /// <summary>Every change, in order, for example "explorer unpin MSEdge" or "request pin X".</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes Explorer fail as it does when it does not show the app.</summary>
    public bool ExplorerFails { get; set; }

    /// <summary>Makes Start answer a request to pin an app with false.</summary>
    public bool RefusesRequests { get; set; }

    /// <summary>Makes every change do nothing, as if Start ignored it.</summary>
    public bool IgnoresChanges { get; set; }

    /// <summary>Called before each change.</summary>
    public Action? OnChange { get; set; }

    public bool IsAnswering() => Apps[Settings] is PinOffer.Pin or PinOffer.Unpin;

    public PinOffer? Offer(string appUserModelId) => Apps.TryGetValue(appUserModelId, out var offer) ? offer : null;

    public void ChangeInExplorer(string appUserModelId, bool pin, Func<bool> changed)
    {
        if (ExplorerFails)
            throw new UiException("Explorer did not show the app");
        Change($"explorer {(pin ? "pin" : "unpin")} {appUserModelId}", appUserModelId, pin, changed);
        if (!changed())
            throw new UiException("the menu item was invoked, but Start did not change");
    }

    public void RequestPin(string appUserModelId, Func<bool> changed)
    {
        Assert.Contains('!', appUserModelId); // only packaged apps
        if (RefusesRequests)
            throw new ByHandException("Start did not pin it");
        Change($"request pin {appUserModelId}", appUserModelId, pin: true, changed);
        if (!changed())
            throw new ByHandException("Start did not pin it");
    }

    void Change(string change, string appUserModelId, bool pin, Func<bool> changed)
    {
        Assert.True(Apps.ContainsKey(appUserModelId), $"{appUserModelId} is not installed.");
        Assert.False(changed(), "Start already shows this.");
        OnChange?.Invoke();
        Changes.Add(change);
        if (!IgnoresChanges)
            Apps[appUserModelId] = pin ? PinOffer.Unpin : OnceUnpinned.GetValueOrDefault(appUserModelId, PinOffer.Pin);
    }
}
