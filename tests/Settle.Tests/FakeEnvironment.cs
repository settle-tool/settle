namespace Settle.Tests;

/// <summary>An in-memory environment: no test touches the real file system or machine.</summary>
internal sealed class FakeEnvironment
{
    public Dictionary<string, string> Files { get; } = [];
    public StringWriter Stdout { get; } = new();
    public StringWriter Stderr { get; } = new();
    public int OsBuild { get; set; } = 26100;
    public FakeRegistry Registry { get; } = new();
    public string ProcessAccount { get; set; } = @"PC\alice";
    public string? SessionAccount { get; set; } = @"PC\alice";

    public AppEnvironment ToAppEnvironment() => new(
        Files.ContainsKey,
        path => Files.TryGetValue(path, out var text) ? text : throw new FileNotFoundException(null, path),
        OsBuild,
        Registry,
        () => new Accounts(ProcessAccount, SessionAccount),
        Stdout,
        Stderr);

    public int Run(params string[] args) => App.Run(args, ToAppEnvironment());

    public const string UserSchema = """{ "$schema": "https://settle-tool.github.io/windows-user/v1.json" }""";
}
