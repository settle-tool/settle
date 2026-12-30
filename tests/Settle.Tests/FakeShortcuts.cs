using Settle.Windows;

namespace Settle.Tests;

/// <summary>The desktops and Start's shortcuts, in memory.</summary>
internal sealed class FakeShortcuts : IShortcuts
{
    public string OwnDesktop { get; set; } = @"C:\Users\alice\Desktop";

    public const string SharedDesktop = @"C:\Users\Public\Desktop";

    /// <summary>What is on the account's own desktop.</summary>
    public List<Shortcut> Files { get; } = [];

    /// <summary>What is on the shared desktop.</summary>
    public List<Shortcut> Shared { get; } = [];

    /// <summary>What Start has for every account.</summary>
    public List<Shortcut> Start { get; } = [];

    /// <summary>What Start has for this account only.</summary>
    public List<Shortcut> OwnStart { get; } = [];

    /// <summary>Every change, in order, for example "delete C:\...\Microsoft Edge.lnk".</summary>
    public List<string> Changes { get; } = [];

    public string Desktop(DesktopOwner owner) => owner == DesktopOwner.EveryAccount ? SharedDesktop : OwnDesktop;

    public IReadOnlyList<Shortcut> OnDesktop(DesktopOwner owner) => [.. On(owner)];

    public IReadOnlyList<Shortcut> InStart(DesktopOwner owner) => owner == DesktopOwner.EveryAccount ? [.. Start] : [.. Start, .. OwnStart];

    List<Shortcut> On(DesktopOwner owner) => owner == DesktopOwner.EveryAccount ? Shared : Files;

    public void Delete(Shortcut shortcut)
    {
        Assert.True(Files.Remove(shortcut) || Shared.Remove(shortcut));
        Changes.Add($"delete {shortcut.Path}");
    }

    public void CopyToDesktop(Shortcut shortcut, DesktopOwner owner)
    {
        var copy = shortcut with { Path = $@"{Desktop(owner)}\{Path.GetFileName(shortcut.Path)}" };
        if (On(owner).Any(f => f.Path == copy.Path))
            throw new IOException($"The file '{copy.Path}' already exists.");
        On(owner).Add(copy);
        Changes.Add($"copy {shortcut.Path}");
    }
}
