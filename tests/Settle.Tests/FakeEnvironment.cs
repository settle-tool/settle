namespace Settle.Tests;

/// <summary>An in-memory environment: no test touches the real file system or machine.</summary>
internal sealed class FakeEnvironment
{
    public FakeEnvironment() => RegionalFormats = new(Registry);

    public Dictionary<string, string> Files { get; } = [];
    public StringWriter Stdout { get; } = new();
    public StringWriter Stderr { get; } = new();
    public int OsBuild { get; set; } = 26100;
    public FakeRegistry Registry { get; } = new();
    public FakeRegionalFormats RegionalFormats { get; }
    public string ProcessAccount { get; set; } = @"PC\alice";
    public string? SessionAccount { get; set; } = @"PC\alice";

    /// <summary>Makes writing files fail as it does without permission.</summary>
    public bool FailFileWrites { get; set; }

    public const string UserStateFolder = @"C:\Users\alice\AppData\Local\settle";
    public const string UserState = UserStateFolder + @"\windows-user.state.json";

    public AppEnvironment ToAppEnvironment() => new(
        Files.ContainsKey,
        path => Files.TryGetValue(path, out var text) ? text : throw new FileNotFoundException(null, path),
        OsBuild,
        Registry,
        RegionalFormats,
        () => new Accounts(ProcessAccount, SessionAccount),
        Stdout,
        Stderr,
        UserStateFolder,
        (path, text) => Files[path] = FailFileWrites ? throw new UnauthorizedAccessException("Access is denied.") : text,
        path => Files.Remove(path));

    public int Run(params string[] args) => App.Run(args, ToAppEnvironment());

    /// <summary>Clears the output of earlier runs.</summary>
    public void ClearOutput()
    {
        Stdout.GetStringBuilder().Clear();
        Stderr.GetStringBuilder().Clear();
    }

    public const string UserSchema = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" }""";
}
