using System.Text.Json;
using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Chromium;

/// <summary>
/// A browser built on Chromium: where it keeps its profiles, and whether it is closed. settle configures the profile
/// the browser last used, and writes only while the browser is closed.
/// </summary>
internal sealed class ChromiumBrowser : WritePrecondition
{
    const string DefaultProfile = "Default";
    const string Preferences = "Preferences";

    static readonly JsonDocumentOptions ParseOptions = new() { AllowDuplicateProperties = false };

    public static readonly ChromiumBrowser Edge = new()
    {
        FileType = FileType.Edge,
        Name = "Edge",
        ProgramName = "msedge.exe",
        UserDataPath = @"Microsoft\Edge\User Data",
        ClientKey = @"Microsoft\EdgeUpdate\Clients\{56EB18F8-B008-4CBD-B6D2-8C97FE7E9062}",
        UserKey = @"Software\Microsoft\Edge",
        PolicyKey = @"SOFTWARE\Policies\Microsoft\Edge",
        ClosingHint = "Turn off Startup boost in its settings, or end it in Task Manager.",
        KeepsAccountValues = false,
    };

    public static readonly ChromiumBrowser Chrome = new()
    {
        FileType = FileType.Chrome,
        Name = "Chrome",
        ProgramName = "chrome.exe",
        UserDataPath = @"Google\Chrome\User Data",
        ClientKey = @"Google\Update\Clients\{8A69D345-D564-463c-AFF1-A69D9E530F96}",
        UserKey = @"Software\Google\Chrome",
        PolicyKey = @"SOFTWARE\Policies\Google\Chrome",
        ClosingHint = "Turn off background apps in its settings, or end it in Task Manager.",
        KeepsAccountValues = true,
    };

    /// <summary>The file type that holds this browser's settings.</summary>
    public required FileType FileType { get; init; }

    public required string Name { get; init; }

    /// <summary>The file name of the browser's program.</summary>
    public required string ProgramName { get; init; }

    /// <summary>Where the browser keeps values of its own for the signed-in account, under HKCU.</summary>
    public required string UserKey { get; init; }

    /// <summary>The policies that control this browser.</summary>
    public required string PolicyKey { get; init; }

    /// <summary>
    /// Whether the browser keeps synced preferences apart from local ones, as account values. It then sends a changed
    /// account value to the server, and leaves local values alone. Without them, a synced preference is a local one that
    /// takes the server's value at each launch, so only a change made while the browser runs lasts.
    /// </summary>
    public required bool KeepsAccountValues { get; init; }

    /// <summary>Sets the switches on the browser's pages for its synced preferences in one launch, because sync starts once per launch.</summary>
    public SettingBatch SyncedSwitches => field ??= new SyncedSwitchBatch(this);

    /// <summary>The folder of the browser's profiles, under the local application data folder.</summary>
    public required string UserDataPath { private get; init; }

    /// <summary>Where the browser's updater records the installed version. The GUID is the Stable channel's.</summary>
    public required string ClientKey { private get; init; }

    /// <summary>How to keep the browser from starting again in the background.</summary>
    public required string ClosingHint { private get; init; }

    /// <summary>
    /// Whether the browser is installed for the machine or for this user. The key alone does not prove it: Edge's
    /// updater leaves a per-user key without a version where Edge is installed for the machine.
    /// </summary>
    public bool IsInstalled(SettingContext context) =>
        IsInstalledForEveryone(context) || HasVersion(context, new(RegistryRoot.CurrentUser, $@"Software\{ClientKey}", "pv"));

    /// <summary>Whether the browser is installed for the machine.</summary>
    public bool IsInstalledForEveryone(SettingContext context) =>
        HasVersion(context, new(RegistryRoot.LocalMachine, $@"SOFTWARE\WOW6432Node\{ClientKey}", "pv"));

    static bool HasVersion(SettingContext context, RegistryValueName version) => context.Registry.Read(version) is StringData { Value.Length: > 0 };

    /// <summary>The path of the browser's program, where Windows looks for it: an installation for this user comes first.</summary>
    /// <exception cref="UiException">Windows has no path for it.</exception>
    public string ProgramPath(SettingContext context)
    {
        foreach (var root in (RegistryRoot[])[RegistryRoot.CurrentUser, RegistryRoot.LocalMachine])
        {
            var path = new RegistryValueName(root, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{ProgramName}", "");
            if (context.Registry.Read(path) is StringData { Value: { Length: > 0 } found })
                return found.Trim('"');
        }
        throw new UiException($"Windows does not know where {Name} is");
    }

    /// <summary>Whether someone is signed in to the browser in this profile.</summary>
    public static bool IsSignedIn(JsonElement preferences) =>
        preferences.TryGetProperty("account_info", out var accounts)
        && accounts.ValueKind == JsonValueKind.Array && accounts.GetArrayLength() > 0;

    /// <summary>
    /// Takes the browser's lockfile. With --allow-browser-close, a browser that runs only in the background is ended first, and
    /// its lockfile taken at once, so that it cannot start again in between. One with a window may hold unsaved work, and one
    /// settle cannot see in its session may be anything, so settle never ends those.
    /// </summary>
    protected override IDisposable? TryHold(SettingContext context, Permissions allowed, out string unmet)
    {
        unmet = $"{Name} is running, so settle changed nothing. Close it, then run settle again.";
        if (HoldLockfile(context) is { } held)
            return held;
        if (Program(context) is not { } program || context.Env.Programs.State(program) != ProgramState.InBackground)
            return null;
        if (!allowed.BrowserClose)
        {
            unmet = $"{Name} is running in the background, so settle changed nothing. Add --allow-browser-close to let settle end it, or end it in Task Manager.";
            return null;
        }
        context.Env.Programs.End(program);
        unmet = $"{Name} kept running after settle ended it, so settle changed nothing. {ClosingHint}";
        return HoldLockfile(context);
    }

    /// <summary>The browser's program, or null if Windows does not know where it is.</summary>
    public string? Program(SettingContext context)
    {
        try
        {
            return ProgramPath(context);
        }
        catch (UiException)
        {
            return null;
        }
    }

    /// <summary>
    /// Takes the lockfile that a running browser holds, in the background too. A browser started meanwhile waits for it,
    /// so it never reads half of settle's changes, or overwrites them.
    /// </summary>
    IDisposable? HoldLockfile(SettingContext context) =>
        context.Env.HoldFile(Path.Combine(UserData(context), "lockfile"));

    /// <summary>Makes a change to the closed browser's files.</summary>
    /// <exception cref="UiException">The browser is running.</exception>
    public void WhileClosed(SettingContext context, Action change)
    {
        using var held = HoldLockfile(context) ?? throw new UiException($"{Name} started meanwhile");
        change();
    }

    /// <summary>Whether a running browser has saved a change. It saves a file by replacing it, so reading can fail for a moment.</summary>
    public static bool HasSaved(Func<bool> changed)
    {
        try
        {
            return changed();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SettingReadException)
        {
            return false;
        }
    }

    /// <summary>The folder of the profile the browser last used, chosen as the browser does.</summary>
    /// <exception cref="SettingReadException">The browser's record of it is unusable.</exception>
    public string LastUsedProfile(SettingContext context)
    {
        if (ProfileRecord(context) is not { } record || !record.TryGetProperty("last_used", out var lastUsed))
            return DefaultProfile;
        if (lastUsed.ValueKind != JsonValueKind.String)
            throw new SettingReadException($"profile.last_used in {LocalState(context)} is {lastUsed.GetRawText()}; expected a folder name.");
        var folder = lastUsed.GetString()!;
        if (folder is "" or "System Profile")
            return DefaultProfile;
        // The name becomes part of paths.
        if (folder is "." or ".." || folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new SettingReadException($"profile.last_used in {LocalState(context)} is {lastUsed.GetRawText()}; expected a folder name.");
        return folder;
    }

    /// <summary>The last-used profile as the user knows it, for output.</summary>
    public string DescribeLastUsedProfile(SettingContext context)
    {
        var folder = LastUsedProfile(context);
        return ProfileRecord(context) is { } record
            && record.TryGetProperty("info_cache", out var profiles) && profiles.ValueKind == JsonValueKind.Object
            && profiles.TryGetProperty(folder, out var profile) && profile.ValueKind == JsonValueKind.Object
            && profile.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                ? $"the profile {new TextValue(name.GetString()!)} (folder {folder})"
                : $"the profile in folder {folder}";
    }

    /// <summary>The last-used profile's preferences file.</summary>
    /// <exception cref="SettingReadException">A policy moved the profiles.</exception>
    /// <exception cref="SettingNotReadyException">The browser has not created the profile yet.</exception>
    public string PreferencesPath(SettingContext context) => Path.Combine(ProfileFolder(context), Preferences);

    /// <summary>The last-used profile's file of preferences that the browser protects with integrity hashes. Only for reading.</summary>
    /// <inheritdoc cref="PreferencesPath"/>
    public string SecurePreferencesPath(SettingContext context) => Path.Combine(ProfileFolder(context), "Secure Preferences");

    /// <summary>The last-used profile's database of web data, which holds its search engines.</summary>
    /// <inheritdoc cref="PreferencesPath"/>
    public string WebDataPath(SettingContext context)
    {
        var path = Path.Combine(ProfileFolder(context), "Web Data");
        return context.Env.FileExists(path) ? path : throw NoProfileYet();
    }

    /// <summary>
    /// The engine the profile searches with from the address bar, as its ID in the browser's built-in list (null for an engine
    /// the user added) and its name. The browser records a choice in Secure Preferences; without one, it uses its fallback.
    /// </summary>
    /// <exception cref="SettingReadException">The record is not one settle understands.</exception>
    public (int? PrepopulateId, string Name) DefaultSearchEngine(SettingContext context)
    {
        var path = SecurePreferencesPath(context);
        if (!context.Env.FileExists(path)
            || !new Preference("default_search_provider_data.template_url_data").TryGet(ReadObject(path, context), path, out var engine))
            return FallbackSearchEngine(context);
        if (engine.ValueKind == JsonValueKind.Object)
        {
            var name = engine.TryGetProperty("short_name", out var shortName) && shortName.ValueKind == JsonValueKind.String ? shortName.GetString() : null;
            if (!engine.TryGetProperty("prepopulate_id", out var id))
            {
                if (name is not null)
                    return (null, name);
            }
            else if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number))
            {
                if (number > 0)
                    return (number, name ?? $"the engine with ID {number}");
                if (name is not null)
                    return (null, name);
            }
        }
        throw new SettingReadException($"default_search_provider_data.template_url_data in {path} is not an engine settle understands.");
    }

    /// <summary>China, as Chromium encodes a country from its two letters.</summary>
    const int China = ('C' << 8) | 'N';

    /// <summary>
    /// Without a choice, Chrome uses Google wherever its list of engines for the country has it, which is everywhere but China,
    /// where it uses Baidu. Edge uses Bing.
    /// </summary>
    (int? PrepopulateId, string Name) FallbackSearchEngine(SettingContext context)
    {
        if (this == Edge)
            return (1, "Bing");
        return ReadObject(PreferencesPath(context), context).TryGetProperty("countryid_at_install", out var country)
            && country.ValueKind == JsonValueKind.Number && country.TryGetInt32(out var id) && id == China
                ? (null, "Baidu")
                : (1, "Google");
    }

    /// <summary>Whether the profile syncs its settings: any signed-in one does, unless it clearly says otherwise.</summary>
    public static bool SyncsSettings(JsonElement preferences) =>
        IsSignedIn(preferences)
        && !(preferences.TryGetProperty("sync", out var sync) && sync.ValueKind == JsonValueKind.Object
            && sync.TryGetProperty("keep_everything_synced", out var everything) && everything.ValueKind == JsonValueKind.False
            && sync.TryGetProperty("preferences", out var settings) && settings.ValueKind == JsonValueKind.False);

    /// <summary>The browser's file of browser-wide preferences.</summary>
    /// <exception cref="SettingReadException">A policy moved the profiles.</exception>
    /// <exception cref="SettingNotReadyException">The browser has not run on this account yet.</exception>
    public string LocalStatePath(SettingContext context)
    {
        RefuseMovedProfiles(context);
        var path = LocalState(context);
        return context.Env.FileExists(path) ? path : throw NoProfileYet();
    }

    string ProfileFolder(SettingContext context)
    {
        RefuseMovedProfiles(context);
        var folder = Path.Combine(UserData(context), LastUsedProfile(context));
        return context.Env.FileExists(Path.Combine(folder, Preferences)) ? folder : throw NoProfileYet();
    }

    void RefuseMovedProfiles(SettingContext context)
    {
        foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
        {
            var moved = new RegistryValueName(root, PolicyKey, "UserDataDir");
            if (context.Registry.Read(moved) is not null)
                throw new SettingReadException($"the policy {moved} moves {Name}'s profiles, which settle does not support.");
        }
    }

    SettingNotReadyException NoProfileYet() =>
        new($"{Name} has no profile on this account yet. Open and close {Name} once, then run settle again.");

    /// <summary>Whether the machine or the user has one of this browser's policies, with any value.</summary>
    public bool HasPolicy(SettingContext context, string name) =>
        ((RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser]).Any(root => context.Registry.Read(new(root, PolicyKey, name)) is not null);

    /// <summary>Reads one of this browser's policies that is a DWORD standing for a value. The machine's wins over the user's.</summary>
    /// <param name="numbers">The numbers the policy takes, and the value each forces, or null where it forces none.</param>
    /// <exception cref="SettingReadException">The policy holds something else.</exception>
    public PolicyReading? ReadNumberPolicy(SettingContext context, string name, IReadOnlyList<(uint Number, Value? Forces)> numbers)
    {
        foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
        {
            var value = new RegistryValueName(root, PolicyKey, name);
            var data = context.Registry.Read(value);
            if (data is null)
                continue;
            foreach (var (number, forces) in numbers)
            {
                if (data is DwordData dword && dword.Value == number)
                    return forces is null ? null : new PolicyReading(forces, [], $"{value} is {dword}");
            }
            var known = numbers.Select(n => n.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
            throw new SettingReadException($"{value} holds {data}; expected {string.Join(", ", known[..^1])}, or {known[^1]}.");
        }
        return null;
    }

    /// <summary>Reads one of this browser's boolean policies, a DWORD that is 0 or 1. The machine's wins over the user's.</summary>
    /// <param name="on">The setting's value that the policy's 1 forces; its 0 forces the other.</param>
    /// <param name="onlyForcesOff">Whether the policy's 1 forces nothing, as some policies only ever turn a feature off.</param>
    /// <exception cref="SettingReadException">The policy holds something else.</exception>
    public PolicyReading? ReadBoolPolicy(SettingContext context, string name, bool on = true, bool onlyForcesOff = false)
    {
        foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
        {
            var value = new RegistryValueName(root, PolicyKey, name);
            switch (context.Registry.Read(value))
            {
                case null:
                    continue;
                case DwordData { Value: 1 } when onlyForcesOff:
                    return null;
                case DwordData { Value: 0 or 1 } dword:
                    return new PolicyReading((dword.Value == 1) == on ? BoolValue.True : BoolValue.False, [], $"{value} is {dword}");
                case var other:
                    throw new SettingReadException($"{value} holds {other}; expected 0 or 1.");
            }
        }
        return null;
    }

    /// <summary>Parses one of the browser's JSON files.</summary>
    public static JsonElement ReadObject(string path, SettingContext context)
    {
        try
        {
            using var document = JsonDocument.Parse(context.Env.ReadAllText(path), ParseOptions);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.Clone()
                : throw new SettingReadException($"{path} is not a JSON object.");
        }
        catch (JsonException e)
        {
            throw new SettingReadException($"{path} is not valid JSON: {e.Message}");
        }
    }

    /// <summary>The browser's record of its profiles, or null if it has none yet.</summary>
    JsonElement? ProfileRecord(SettingContext context)
    {
        var path = LocalState(context);
        return context.Env.FileExists(path)
            && ReadObject(path, context).TryGetProperty("profile", out var profile) && profile.ValueKind == JsonValueKind.Object
                ? profile
                : null;
    }

    string LocalState(SettingContext context) => Path.Combine(UserData(context), "Local State");

    string UserData(SettingContext context) => Path.Combine(context.Env.LocalAppDataFolder, UserDataPath);
}
