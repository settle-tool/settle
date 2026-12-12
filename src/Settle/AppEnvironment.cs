using Settle.Windows;

namespace Settle;

/// <summary>Everything settle reads from its surroundings, so tests can supply their own.</summary>
internal sealed record AppEnvironment(
    Func<string, bool> FileExists,
    Func<string, string> ReadAllText,
    int OsBuild,
    IRegistry Registry,
    TextWriter Stdout,
    TextWriter Stderr)
{
    public static AppEnvironment Real() => new(
        File.Exists,
        File.ReadAllText,
        OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0,
        OperatingSystem.IsWindows() ? new WindowsRegistry() : new NoRegistry(),
        Console.Out,
        Console.Error);

    /// <summary>Stands in off Windows, where settle refuses to run before touching any setting.</summary>
    sealed class NoRegistry : IRegistry
    {
        public bool KeyExists(RegistryRoot root, string key) => throw new PlatformNotSupportedException();
        public RegistryData? Read(RegistryValueName value) => throw new PlatformNotSupportedException();
        public void Write(RegistryValueName value, RegistryData data) => throw new PlatformNotSupportedException();
        public void Delete(RegistryValueName value) => throw new PlatformNotSupportedException();
    }
}
