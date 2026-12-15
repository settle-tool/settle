using Settle.Windows;

namespace Settle;

/// <param name="Process">The account settle runs as, for example PC\alice.</param>
/// <param name="Session">The account signed in to settle's session, or null if none is.</param>
internal sealed record Accounts(string Process, string? Session);

/// <summary>Everything settle reads from its surroundings, so tests can supply their own.</summary>
/// <param name="UserStateFolder">The folder that holds the user scope's state files.</param>
/// <param name="WriteAllTextAtomically">Replaces a file's contents in one step, creating its folder if needed.</param>
internal sealed record AppEnvironment(
    Func<string, bool> FileExists,
    Func<string, string> ReadAllText,
    int OsBuild,
    IRegistry Registry,
    IRegionalFormats RegionalFormats,
    Func<Accounts> GetAccounts,
    TextWriter Stdout,
    TextWriter Stderr,
    string UserStateFolder,
    Action<string, string> WriteAllTextAtomically,
    Action<string> DeleteFile)
{
    public static AppEnvironment Real() => new(
        File.Exists,
        File.ReadAllText,
        OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0,
        OperatingSystem.IsWindows() ? new WindowsRegistry() : new NoRegistry(),
        OperatingSystem.IsWindows() ? new WindowsRegionalFormats() : new NoRegionalFormats(),
        () => OperatingSystem.IsWindows() ? Session.Accounts() : throw new PlatformNotSupportedException(),
        Console.Out,
        Console.Error,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "settle"),
        WriteAtomically,
        File.Delete);

    /// <summary>Writes a temporary file next to the target, then renames it over the target.</summary>
    static void WriteAtomically(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Stands in off Windows, where settle refuses to run before touching any setting.</summary>
    sealed class NoRegistry : IRegistry
    {
        public bool KeyExists(RegistryRoot root, string key) => throw new PlatformNotSupportedException();
        public RegistryData? Read(RegistryValueName value) => throw new PlatformNotSupportedException();
        public void Write(RegistryValueName value, RegistryData data) => throw new PlatformNotSupportedException();
        public void Delete(RegistryValueName value) => throw new PlatformNotSupportedException();
    }

    /// <inheritdoc cref="NoRegistry"/>
    sealed class NoRegionalFormats : IRegionalFormats
    {
        public string LocaleDefault(RegionalFormatType type) => throw new PlatformNotSupportedException();
        public void Set(RegionalFormatType type, string format) => throw new PlatformNotSupportedException();
        public void NotifyChanged() => throw new PlatformNotSupportedException();
    }
}
