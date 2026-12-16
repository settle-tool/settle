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
