using Settle.Windows;

namespace Settle.Tests;

/// <summary>Windows' list of the apps whose actions are off, in memory.</summary>
internal sealed class FakeAppActions : IAppActions
{
    /// <summary>The package families that are off.</summary>
    public HashSet<string> Off { get; } = [];

    /// <summary>Every change, in order, for example "off Microsoft.Paint_8wekyb3d8bbwe".</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes every call fail as it does when the component's settings do not open.</summary>
    public bool Fails { get; set; }

    public bool IsOff(string family) => Fails ? throw new IOException("the settings did not open") : Off.Contains(family);

    public void Set(string family, bool off)
    {
        Changes.Add($"{(off ? "off" : "on")} {family}");
        if (off)
            Off.Add(family);
        else
            Off.Remove(family);
    }
}
