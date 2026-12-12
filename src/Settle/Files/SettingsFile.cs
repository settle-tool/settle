using System.Text.Json;

namespace Settle.Files;

internal sealed record SettingsFile(string Path, FileType Type, JsonElement Root);
