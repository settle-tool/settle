using System.Text.Json;
using System.Text.RegularExpressions;
using Settle.Results;

namespace Settle.Files;

internal static partial class SettingsFileLoader
{
    const string SchemaKey = "$schema";

    static readonly JsonDocumentOptions ParseOptions = new() { AllowDuplicateProperties = false };

    /// <summary>Loads and validates every file, reporting all problems before returning.</summary>
    /// <returns>The files, or null if any is invalid.</returns>
    public static IReadOnlyList<SettingsFile>? LoadAll(IReadOnlyList<string> paths, AppEnvironment env, Report report)
    {
        var files = new List<SettingsFile>();
        var valid = true;
        foreach (var path in paths)
        {
            if (Load(path, env, report) is { } file)
                files.Add(file);
            else
                valid = false;
        }
        return valid ? files : null;
    }

    public static SettingsFile? Load(string path, AppEnvironment env, Report report)
    {
        string text;
        try
        {
            text = env.ReadAllText(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Invalid(report, path, "No such file.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Invalid(report, path, $"Cannot read the file: {e.Message}");
        }
        return Parse(path, text, report);
    }

    public static SettingsFile? Parse(string path, string text, Report report)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(text, ParseOptions);
            root = document.RootElement.Clone();
        }
        catch (JsonException e)
        {
            var line = e.LineNumber is { } n ? $" on line {n + 1}" : "";
            return Invalid(report, path, $"Invalid JSON{line}: {e.Message}");
        }

        if (root.ValueKind != JsonValueKind.Object)
            return Invalid(report, path, "A settings file must be a JSON object.");

        if (!root.TryGetProperty(SchemaKey, out var schema))
            return Invalid(report, path, $"Missing \"$schema\". It names the file type, for example \"{FileType.WindowsUser.SchemaUrl}\".");
        if (schema.ValueKind != JsonValueKind.String)
            return Invalid(report, path, "\"$schema\" must be a string.");

        var url = schema.GetString()!;
        var type = FileType.All.FirstOrDefault(t => t.SchemaUrl == url);
        if (type is null)
            return Invalid(report, path, UnknownSchemaMessage(url));

        var valid = true;
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name == SchemaKey)
                continue;
            report.Add(new Finding(
                FindingKind.InvalidFile,
                $"{path}: Unknown key '{property.Name}' for file type {type.Name}. A newer version of settle may support it."));
            valid = false;
        }
        return valid ? new SettingsFile(path, type, root) : null;
    }

    static string UnknownSchemaMessage(string url)
    {
        var match = SchemaUrlPattern().Match(url);
        if (match.Success
            && FileType.All.Any(t => t.Name == match.Groups["name"].Value)
            && int.TryParse(match.Groups["version"].Value, out var version)
            && version > FileType.SchemaVersion)
        {
            return $"\"$schema\" is version {version} of the {match.Groups["name"].Value} schema, "
                + $"but this version of settle supports only version {FileType.SchemaVersion}. A newer version of settle may support it.";
        }
        var known = string.Join(", ", FileType.All.Select(t => $"\"{t.SchemaUrl}\""));
        return $"\"$schema\" is not a settle file type: \"{url}\". Expected one of {known}.";
    }

    static SettingsFile? Invalid(Report report, string path, string message)
    {
        report.Add(new Finding(FindingKind.InvalidFile, $"{path}: {message}"));
        return null;
    }

    [GeneratedRegex(@"^https://settle-tool\.github\.io/(?<name>[a-z-]+)/v(?<version>[0-9]+)\.json$")]
    private static partial Regex SchemaUrlPattern();
}
