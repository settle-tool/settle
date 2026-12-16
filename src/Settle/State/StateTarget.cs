using Settle.Files;

namespace Settle.State;

/// <summary>What one state file covers: a file type's settings, or those of one browser profile.</summary>
/// <param name="Profile">The profile's folder, which, unlike its name, does not change; null outside profiles.</param>
internal sealed record StateTarget(FileType Type, string? Profile = null)
{
    public string FileName => Profile is null ? $"{Type.Name}.state.json" : $"{Type.Name}.{Profile}.state.json";
}
