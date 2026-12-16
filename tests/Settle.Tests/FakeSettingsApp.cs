using Settle.Windows;

namespace Settle.Tests;

/// <summary>A Settings app whose toggles do what a test says. By default none works, as check must never use it.</summary>
internal sealed class FakeSettingsApp : ISettingsApp
{
    /// <summary>Every toggle flipped, in order.</summary>
    public List<string> Flips { get; } = [];

    /// <summary>What flipping a toggle to a state does, or null if Settings does not show it.</summary>
    public Action<bool>? OnFlip { get; set; }

    public void Flip(string uri, string automationId, bool on, Func<bool> changed)
    {
        if (OnFlip is null)
            throw new UiException("Settings did not show the toggle");
        Assert.False(changed(), "The toggle already has this state.");
        Flips.Add($"{uri} {automationId} {(on ? "on" : "off")}");
        OnFlip(on);
        if (!changed())
            throw new UiException("the toggle moved, but the setting did not change");
    }
}
