namespace Settle.Cli;

internal sealed record Options
{
    public bool AllowUia { get; init; }
    public bool AllowSync { get; init; }
    public bool AllowExplorerRestart { get; init; }
    public bool AllowBrowserClose { get; init; }
    public bool SkipPolicyControlled { get; init; }
    public bool Verbose { get; init; }
}

internal abstract record Command;

internal sealed record ApplyCommand(IReadOnlyList<string> Files, Options Options) : Command;

internal sealed record CheckCommand(IReadOnlyList<string> Files, Options Options) : Command;

/// <param name="ForceKey">The one key to restore despite a conflict, or null to restore normally.</param>
internal sealed record RestoreCommand(string? ForceKey, Options Options) : Command;

/// <param name="Key">The key to forget, or null for --all.</param>
internal sealed record ForgetCommand(string? Key, Options Options) : Command;

internal sealed record HelpCommand : Command;

internal sealed record VersionCommand : Command;
