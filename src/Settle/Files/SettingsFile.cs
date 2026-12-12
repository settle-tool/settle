using Settle.Settings;

namespace Settle.Files;

/// <summary>A valid settings file: the settings it names, in file order, with the values it asks for.</summary>
internal sealed record SettingsFile(string Path, FileType Type, IReadOnlyList<SettingEntry> Entries);

internal sealed record SettingEntry(Setting Setting, Value Desired);
