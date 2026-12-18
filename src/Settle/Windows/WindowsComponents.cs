using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Settle.Windows;

/// <summary>
/// Windows components through the DISM API, which is what dism.exe, Settings, and Windows features use. CsWin32's metadata
/// does not cover it, so the calls are declared here. Each call opens its own session; listings are kept until a change.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsComponents : IComponents
{
    const string OnlineImage = "DISM_{53BFAE52-B167-4E2F-A258-0A37B57FF845}"; // DISM_ONLINE_IMAGE
    const int RebootRequired = 3010; // ERROR_SUCCESS_REBOOT_REQUIRED, which DISM returns as a success
    const int LogErrors = 0; // DismLogErrors
    const int NoPackage = 0; // DismPackageNone

    /// <summary>A DismFeature or DismCapability: a name and a state, packed to 1 byte as dismapi.h declares them.</summary>
    static readonly int EntrySize = nint.Size + sizeof(int);

    readonly Dictionary<ComponentKind, IReadOnlyDictionary<string, ComponentState>> listed = [];

    public IReadOnlyDictionary<string, ComponentState> List(ComponentKind kind)
    {
        if (!listed.TryGetValue(kind, out var components))
            listed[kind] = components = InSession("list components", session => Read(session, kind));
        return components;
    }

    public bool Add(ComponentKind kind, string name) => Change($"add {name}", session => kind == ComponentKind.Feature
        ? DismEnableFeature(session, name, null, NoPackage, limitAccess: 0, null, 0, enableAll: 0, 0, 0, 0)
        : DismAddCapability(session, name, limitAccess: 0, null, 0, 0, 0, 0));

    public bool Remove(ComponentKind kind, string name) => Change($"remove {name}", session => kind == ComponentKind.Feature
        ? DismDisableFeature(session, name, null, removePayload: 0, 0, 0, 0)
        : DismRemoveCapability(session, name, 0, 0, 0));

    bool Change(string what, Func<uint, int> call)
    {
        listed.Clear();
        var result = InSession(what, session => Check(call(session), what));
        return result == RebootRequired;
    }

    static Dictionary<string, ComponentState> Read(uint session, ComponentKind kind)
    {
        nint entries;
        uint count;
        Check(kind == ComponentKind.Feature
            ? DismGetFeatures(session, null, NoPackage, &entries, &count)
            : DismGetCapabilities(session, &entries, &count), "list components");
        try
        {
            var components = new Dictionary<string, ComponentState>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < count; i++)
            {
                var entry = (byte*)entries + (i * EntrySize);
                var name = new string(Unsafe.ReadUnaligned<nint>(entry) is var text and not 0 ? (char*)text : null);
                components[name] = (ComponentState)Unsafe.ReadUnaligned<int>(entry + nint.Size);
            }
            return components;
        }
        finally
        {
            _ = DismDelete(entries);
        }
    }

    static T InSession<T>(string what, Func<uint, T> action)
    {
        Check(DismInitialize(LogErrors, null, null), what);
        try
        {
            uint session;
            Check(DismOpenSession(OnlineImage, null, null, &session), what);
            try
            {
                return action(session);
            }
            finally
            {
                _ = DismCloseSession(session);
            }
        }
        finally
        {
            _ = DismShutdown();
        }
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
    private static partial int DismGetFeatures(uint session, string? identifier, int packageIdentifier, nint* features, uint* count);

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
