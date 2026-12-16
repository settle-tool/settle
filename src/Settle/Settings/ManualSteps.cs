using System.Text.Json;
using Settle.Files;

namespace Settle.Settings;

/// <summary>How to give a setting a value by hand, from the schemas, which are the only place that says so.</summary>
/// <param name="Uri">A URI that opens the page holding the setting, or null.</param>
/// <param name="Steps">The UI path, ending with the control's label.</param>
/// <param name="AutomationId">The UI Automation ID of the control the steps end at, or null.</param>
internal sealed record ManualSteps(string? Uri, IReadOnlyList<string> Steps, string? AutomationId)
{
    /// <summary>Reads the steps from the assembled schema in the binary.</summary>
    public static ManualSteps For(Setting setting, Value value)
    {
        using var stream = typeof(ManualSteps).Assembly.GetManifestResourceStream($@"{setting.FileType.Name}\v{FileType.SchemaVersion}.json")!;
        using var schema = JsonDocument.Parse(stream);
        var node = schema.RootElement;
        foreach (var name in setting.Key.Split('.'))
            node = node.GetProperty("properties").GetProperty(name);
        var manual = node.GetProperty("x-settle").GetProperty("manual");
        if (manual.TryGetProperty(value.ToJson(), out var forValue))
            manual = forValue;
        return new ManualSteps(
            manual.TryGetProperty("uri", out var uri) ? uri.GetString() : null,
            [.. manual.GetProperty("steps").EnumerateArray().Select(s => s.GetString()!)],
            manual.TryGetProperty("automationId", out var id) ? id.GetString() : null);
    }

    public override string ToString() => string.Join(" > ", Steps) + (Uri is null ? "" : $" ({Uri})");
}
