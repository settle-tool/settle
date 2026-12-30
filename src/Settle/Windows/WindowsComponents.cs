using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Settle.Windows;

/// <summary>
/// Windows components through the DISM API, which is what dism.exe, Settings, and Windows features use. CsWin32's metadata
/// does not cover it, so the calls are declared here. The first call opens a session, which loads Windows' servicing data for
/// seconds, so it stays open for the rest of the run. What was read is kept until a change.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsComponents : IComponents
{
    const string OnlineImage = "DISM_{53BFAE52-B167-4E2F-A258-0A37B57FF845}"; // DISM_ONLINE_IMAGE
    const int ReloadRequired = 1; // DISMAPI_S_RELOAD_IMAGE_SESSION_REQUIRED
    const int RebootRequired = 3010; // ERROR_SUCCESS_REBOOT_REQUIRED, which DISM returns as a success
    const int UnknownFeature = unchecked((int)0x800F080C); // CBS_E_UNKNOWN_UPDATE
    const int LogErrors = 0; // DismLogErrors
    const int NoPackage = 0; // DismPackageNone

    /// <summary>A DismCapability: a name and a state, packed to 1 byte as dismapi.h declares it. A DismFeatureInfo starts with the same two.</summary>
    static readonly int EntrySize = nint.Size + sizeof(int);

    readonly Dictionary<string, ComponentState?> features = new(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, ComponentState>? capabilities;
    uint? open;

    public ComponentState? Feature(string name)
    {
        if (!features.TryGetValue(name, out var state))
            features[name] = state = ReadFeature(Session($"read {name}"), name);
        return state;
    }

    public IReadOnlyDictionary<string, ComponentState> Capabilities() => capabilities ??= ReadCapabilities(Session("list components"));

    public bool Add(ComponentKind kind, string name) => Change($"add {name}", session => kind == ComponentKind.Feature
        ? DismEnableFeature(session, name, null, NoPackage, limitAccess: 0, null, 0, enableAll: 0, 0, 0, 0)
        : DismAddCapability(session, name, limitAccess: 0, null, 0, 0, 0, 0));

    public bool Remove(ComponentKind kind, string name) => Change($"remove {name}", session => kind == ComponentKind.Feature
        ? DismDisableFeature(session, name, null, removePayload: 0, 0, 0, 0)
        : DismRemoveCapability(session, name, 0, 0, 0));

    public void Close()
    {
        if (open is not { } session)
            return;
        open = null;
        _ = DismCloseSession(session);
        _ = DismShutdown();
    }

    /// <summary>Changing one component can change others, such as a feature's children, so everything is read again.</summary>
    bool Change(string what, Func<uint, int> call)
    {
        features.Clear();
        capabilities = null;
        var session = Session(what);
        var usable = false;
        try
        {
            var result = Check(call(session), what);
            usable = result != ReloadRequired;
            return result == RebootRequired;
        }
        finally
        {
            if (!usable)
                Close(); // the next call opens another
        }
    }

    static ComponentState? ReadFeature(uint session, string name)
    {
        nint info;
        var result = DismGetFeatureInfo(session, name, null, NoPackage, &info);
        if (result == UnknownFeature)
            return null;
        Check(result, $"read {name}");
        try
        {
            return StateOf((byte*)info);
        }
        finally
        {
            _ = DismDelete(info);
        }
    }

    static Dictionary<string, ComponentState> ReadCapabilities(uint session)
    {
        nint entries;
        uint count;
        Check(DismGetCapabilities(session, &entries, &count), "list components");
        try
        {
            var components = new Dictionary<string, ComponentState>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < count; i++)
            {
                var entry = (byte*)entries + (i * EntrySize);
                var name = new string(Unsafe.ReadUnaligned<nint>(entry) is var text and not 0 ? (char*)text : null);
                components[name] = StateOf(entry);
            }
            return components;
        }
        finally
        {
            _ = DismDelete(entries);
        }
    }

    static ComponentState StateOf(byte* entry) => (ComponentState)Unsafe.ReadUnaligned<int>(entry + nint.Size);

    /// <summary>The open session, or a new one.</summary>
    uint Session(string what)
    {
        if (open is { } session)
            return session;
        Check(DismInitialize(LogErrors, null, null), what);
        try
        {
            Check(DismOpenSession(OnlineImage, null, null, &session), what);
        }
        catch (IOException)
        {
            _ = DismShutdown();
            throw;
        }
        open = session;
        return session;
    }

    /// <summary>Throws for a failed HRESULT, with DISM's own message, and returns a successful one.</summary>
    static int Check(int result, string what)
    {
        if (result >= 0)
            return result;
        var message = LastErrorMessage() ?? Marshal.GetPInvokeErrorMessage(result);
        throw new IOException($"DISM could not {what} (0x{result:X8}): {message.Trim().TrimEnd('.')}");
    }

    static string? LastErrorMessage()
    {
        nint text;
        if (DismGetLastErrorMessage(&text) < 0 || text == 0)
            return null;
        try
        {
            var value = *(char**)text; // DismString holds one PCWSTR
            return value is null ? null : new string(value);
        }
        finally
        {
            _ = DismDelete(text);
        }
    }

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismInitialize(int logLevel, string? logFilePath, string? scratchDirectory);

    [LibraryImport("dismapi.dll")]
    private static partial int DismShutdown();

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismOpenSession(string imagePath, string? windowsDirectory, string? systemDrive, uint* session);

    [LibraryImport("dismapi.dll")]
    private static partial int DismCloseSession(uint session);

    [LibraryImport("dismapi.dll")]
    private static partial int DismDelete(nint structure);

    [LibraryImport("dismapi.dll")]
    private static partial int DismGetLastErrorMessage(nint* message);

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismGetFeatureInfo(uint session, string featureName, string? identifier, int packageIdentifier, nint* featureInfo);

    [LibraryImport("dismapi.dll")]
    private static partial int DismGetCapabilities(uint session, nint* capabilities, uint* count);

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismEnableFeature(
        uint session, string featureName, string? identifier, int packageIdentifier, int limitAccess, nint* sourcePaths, uint sourcePathCount,
        int enableAll, nint cancelEvent, nint progress, nint userData);

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismDisableFeature(
        uint session, string featureName, string? packageName, int removePayload, nint cancelEvent, nint progress, nint userData);

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismAddCapability(
        uint session, string name, int limitAccess, nint* sourcePaths, uint sourcePathCount, nint cancelEvent, nint progress, nint userData);

    [LibraryImport("dismapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DismRemoveCapability(uint session, string name, nint cancelEvent, nint progress, nint userData);
}
