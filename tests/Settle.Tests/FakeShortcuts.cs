using Settle.Windows;

namespace Settle.Tests;

/// <summary>A desktop and Start's shortcuts, in memory.</summary>
internal sealed class FakeShortcuts : IShortcuts
{
    public string Desktop { get; set; } = @"C:\Users\alice\Desktop";

    /// <summary>What is on the desktop.</summary>
    public List<Shortcut> Files { get; } = [];

    public List<Shortcut> Start { get; } = [];

    /// <summary>Every change, in order, for example "delete C:\...\Microsoft Edge.lnk".</summary>
    public List<string> Changes { get; } = [];

    public IReadOnlyList<Shortcut> OnDesktop() => [.. Files];

    public IReadOnlyList<Shortcut> InStart() => [.. Start];

    public void Delete(Shortcut shortcut)
    {
        Assert.True(Files.Remove(shortcut));
        Changes.Add($"delete {shortcut.Path}");
    }

    public void CopyToDesktop(Shortcut shortcut)
    {
        var copy = shortcut with { Path = $@"{Desktop}\{Path.GetFileName(shortcut.Path)}" };
        if (Files.Any(f => f.Path == copy.Path))
            throw new IOException($"The file '{copy.Path}' already exists.");
        Files.Add(copy);
        Changes.Add($"copy {shortcut.Path}");
    }
}
