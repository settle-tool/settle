namespace Settle.Windows;

/// <summary>A shortcut file.</summary>
/// <param name="AppUserModelId">The app user model ID that its maker gave it, or null if it has none, as most shortcuts.</param>
/// <param name="Target">The path of what it opens, or empty if that is not a file.</param>
/// <param name="Arguments">The arguments it passes, or empty.</param>
internal sealed record Shortcut(string Path, string? AppUserModelId, string Target, string Arguments);

/// <summary>The shortcuts on the account's own desktop and in Start, so tests can supply in-memory ones.</summary>
internal interface IShortcuts
{
    /// <summary>The account's own desktop folder, which OneDrive may have moved into its own.</summary>
    string Desktop { get; }

    /// <summary>The shortcuts on the account's own desktop, not in its subfolders.</summary>
    IReadOnlyList<Shortcut> OnDesktop();

    /// <summary>The shortcuts that programs put in Start for every account, then those for this one.</summary>
    IReadOnlyList<Shortcut> InStart();

    /// <summary>Deletes a shortcut from the desktop, not into the Recycle Bin.</summary>
    void Delete(Shortcut shortcut);

    /// <summary>Copies a shortcut to the desktop, never over a file that is there.</summary>
    /// <exception cref="IOException">The desktop has a file of the same name.</exception>
    void CopyToDesktop(Shortcut shortcut);
}
