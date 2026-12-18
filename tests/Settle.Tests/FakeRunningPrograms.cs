using Settle.Windows;

namespace Settle.Tests;

/// <summary>Programs that run in settle's session, by their full paths.</summary>
internal sealed class FakeRunningPrograms : IRunningPrograms
{
    /// <summary>The programs that run, and whether each shows a window.</summary>
    public Dictionary<string, bool> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The programs settle ended, in order.</summary>
    public List<string> Ended { get; } = [];

    /// <summary>Called after settle ends a program, so a test can let go of what it held.</summary>
    public Action<string>? OnEnd { get; set; }

    public ProgramState State(string program) =>
        !Running.TryGetValue(program, out var window) ? ProgramState.NotRunning
        : window ? ProgramState.WithWindow
        : ProgramState.InBackground;

    public void End(string program)
    {
        Running.Remove(program);
        Ended.Add(program);
        OnEnd?.Invoke(program);
    }
}
