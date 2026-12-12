namespace Settle;

/// <summary>Everything settle reads from its surroundings, so tests can supply their own.</summary>
internal sealed record AppEnvironment(
    Func<string, bool> FileExists,
    Func<string, string> ReadAllText,
    int OsBuild,
    TextWriter Stdout,
    TextWriter Stderr)
{
    public static AppEnvironment Real() => new(
        File.Exists,
        File.ReadAllText,
        OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0,
        Console.Out,
        Console.Error);
}
