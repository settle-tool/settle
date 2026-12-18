namespace Settle.Windows;

/// <summary>Whether a program runs in settle's session, and how.</summary>
internal enum ProgramState
{
    NotRunning,

    /// <summary>It runs, but none of its processes shows a window, as a browser does with Startup boost or background apps.</summary>
    InBackground,

    WithWindow,
}

/// <summary>The programs that run in settle's session.</summary>
internal interface IRunningPrograms
{
    /// <summary>Whether any process in settle's session runs this program, and whether any of them shows a window.</summary>
    /// <param name="program">The program's full path.</param>
    ProgramState State(string program);

    /// <summary>Ends every process in settle's session that runs this program, and waits until they have exited.</summary>
    /// <param name="program">The program's full path.</param>
    void End(string program);
}
