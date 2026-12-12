using Settle.Files;

namespace Settle.Settings;

/// <summary>One key in one file type, and the code that reads and writes it.</summary>
internal abstract class Setting
{
    public abstract FileType FileType { get; }

    /// <summary>The key's path in its file, for example "autoPlay" or "taskbar.search".</summary>
    public abstract string Key { get; }

    public abstract SettingType Type { get; }

    /// <summary>The key as the CLI, the state file, and output name it, for example "windows-user:autoPlay".</summary>
    public string QualifiedKey => $"{FileType.Name}:{Key}";
}
