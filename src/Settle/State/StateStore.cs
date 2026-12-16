using System.Text.Json;
using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.State;

/// <summary>Reads and writes the user scope's state files.</summary>
internal sealed class StateStore(AppEnvironment env)
{
    const string OriginalKey = "original";
    const string AppliedKey = "applied";

    static readonly JsonDocumentOptions ParseOptions = new() { AllowDuplicateProperties = false };

    /// <summary>The file types whose state this store keeps: those that configure the signed-in account.</summary>
    public static IReadOnlyList<FileType> Scope { get; } = [.. FileType.All.Where(t => t.ConfiguresSignedInAccount)];

    public string PathFor(StateTarget target) =>
        Scope.Contains(target.Type)
            ? System.IO.Path.Combine(env.UserStateFolder, target.FileName)
            : throw new NotSupportedException($"settle does not keep state for {target.Type.Name} files yet.");

    public bool Exists(StateTarget target) => env.FileExists(PathFor(target));

    /// <summary>Loads a target's state; a missing file is empty state.</summary>
    /// <returns>The state, or null if the file is invalid, which is reported.</returns>
    public StateFile? Load(StateTarget target, Report report)
    {
        var type = target.Type;
        var path = PathFor(target);
        var state = new StateFile(target, path);
        if (!env.FileExists(path))
            return state;

        string text;
        try
        {
            text = env.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Invalid($"Cannot read the file: {e.Message}");
        }

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(text, ParseOptions);
            root = document.RootElement.Clone();
        }
        catch (JsonException e)
        {
            var line = e.LineNumber is { } n ? $" on line {n + 1}" : "";
            return Invalid($"Invalid JSON{line}: {e.Message}");
        }
        if (root.ValueKind != JsonValueKind.Object)
            return Invalid("A state file must be a JSON object.");

        foreach (var property in root.EnumerateObject())
        {
            if (property.Name is not (OriginalKey or AppliedKey))
                return Invalid($"Unknown key '{property.Name}'.");
        }
        if (Section(root, OriginalKey) is not { } original || Section(root, AppliedKey) is not { } applied)
            return null;

        foreach (var entry in applied.Entries)
            state.Applied[entry.Setting] = entry.Desired;
        foreach (var entry in original.Entries)
        {
            if (!state.Applied.ContainsKey(entry.Setting))
                return Invalid($"'{entry.Setting.Key}' has an original but no applied value.");
            state.Original[entry.Setting] = entry.Desired;
        }
        return state;

        SettingsFile? Section(JsonElement root, string name)
        {
            if (!root.TryGetProperty(name, out var section))
            {
                Invalid($"Missing \"{name}\".");
                return null;
            }
            var file = SettingsFileLoader.Parse($"{path} ({name})", section.GetRawText(), report, Catalog.All);
            if (file is not null && file.Type != type)
            {
                report.Add(new Finding(
                    FindingKind.InvalidFile,
                    $"{path} ({name}): \"$schema\" is {file.Type.Name}, but this is the {type.Name} state file."));
                return null;
            }
            return file;
        }

        StateFile? Invalid(string message)
        {
            report.Add(new Finding(FindingKind.InvalidFile, $"{path}: {message}"));
            return null;
        }
    }

    /// <summary>Writes the state in one step, or deletes the file when nothing is tracked.</summary>
    /// <returns>Whether it succeeded; a failure is reported as "<paramref name="failure"/>: reason".</returns>
    public bool Save(StateFile state, Report report, string failure)
    {
        try
        {
            if (state.Applied.Count > 0)
                env.WriteAllTextAtomically(state.Path, state.ToJson());
            else if (env.FileExists(state.Path))
                env.DeleteFile(state.Path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report.Add(new Finding(FindingKind.Failure, $"{failure}: {e.Message}"));
            return false;
        }
    }
}
