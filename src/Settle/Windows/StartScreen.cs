using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.System.WinRT;

namespace Settle.Windows;

/// <summary>
/// Asks Start to pin a packaged app through <c>StartScreenManager</c>, a WinRT API. settle calls it through raw interface
/// pointers, as WinRT's own projection would, so that the binary needs no WinRT package. Each interface's methods follow the
/// six of IInspectable, so their slots, from Windows' metadata, start at 6.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal static unsafe partial class StartScreen
{
    static readonly Guid StartScreenManagerStatics = new("7865ef0f-b585-464e-8993-34e8f8738d48");
    static readonly Guid PackageManager = new("9a7d4b65-5e8f-4fc7-a2e5-7f6925cb8b53");
    static readonly Guid Package8 = new("2c584f7b-ce2a-4be6-a093-77cfbb2a7ea1");
    static readonly Guid AppListEntry2 = new("d0a618ad-bf35-42ac-ac06-86eeeb41d04b");
    static readonly Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");

    /// <summary>Asks Start to pin a packaged app. It answers within a second, without a prompt.</summary>
    /// <param name="appUserModelId">The app's package family and its ID in the package, joined by "!".</param>
    /// <returns>Whether Start says it pinned the app.</returns>
    /// <exception cref="COMException">A call failed.</exception>
    /// <exception cref="IOException">Start did not answer as expected.</exception>
    public static bool RequestAdd(string appUserModelId)
    {
        using var entry = Entry(appUserModelId) ?? throw new IOException($"the package has no app {appUserModelId}");
        using var statics = Factory("Windows.UI.StartScreen.StartScreenManager", StartScreenManagerStatics);
        using var manager = Get(statics, 6); // IStartScreenManagerStatics.GetDefault
        nint result;
        Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Method(manager, 9))(manager, entry, &result)); // RequestAddAppListEntryAsync
        using var operation = new Pointer(result);
        return Await(operation);
    }

    /// <summary>The app's entry in its package's list of apps, an AppListEntry, or null if it has none.</summary>
    static Pointer? Entry(string appUserModelId)
    {
        var family = appUserModelId[..appUserModelId.IndexOf('!', StringComparison.Ordinal)];
        using var manager = Activate("Windows.Management.Deployment.PackageManager", PackageManager);
        using var none = new Text("");
        foreach (var fullName in Packages.FullNames(family))
        {
            using var name = new Text(fullName);
            nint found;
            // IPackageManager.FindPackageForUser; an empty user means this one.
            Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, HSTRING, nint*, int>)Method(manager, 21))(manager, none.Handle, name.Handle, &found));
            if (found == 0)
                continue;
            using var package = new Pointer(found);
            using var package8 = package.As(Package8);
            using var entries = Get(package8, 16); // IPackage8.GetAppListEntries, an IVectorView
            uint count;
            Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Method(entries, 7))(entries, &count)); // get_Size
            for (uint i = 0; i < count; i++)
            {
                nint item;
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Method(entries, 6))(entries, i, &item)); // GetAt
                var entry = new Pointer(item);
                using (var entry2 = entry.As(AppListEntry2))
                {
                    nint id;
                    Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(entry2, 6))(entry2, &id)); // get_AppUserModelId
                    using var text = new Text(new HSTRING(id));
                    if (string.Equals(text.ToString(), appUserModelId, StringComparison.OrdinalIgnoreCase))
                        return entry;
                }
                entry.Dispose();
            }
        }
        return null;
    }

    /// <summary>Waits for an IAsyncOperation&lt;bool&gt; to finish, and returns its result.</summary>
    static bool Await(Pointer operation)
    {
        using var info = operation.As(AsyncInfo);
        var waited = Stopwatch.StartNew();
        int status;
        while (true)
        {
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(info, 7))(info, &status)); // IAsyncInfo.get_Status
            if (status != 0) // Started
                break;
            if (waited.Elapsed > TimeSpan.FromSeconds(30))
                throw new IOException("Start did not answer within 30 seconds");
            Thread.Sleep(20);
        }
        if (status != 1) // Completed; the others are Canceled and Error
        {
            int error;
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(info, 8))(info, &error)); // get_ErrorCode
            Marshal.ThrowExceptionForHR(error);
            throw new IOException("Start canceled the request");
        }
        byte pinned;
        Check(((delegate* unmanaged[Stdcall]<nint, byte*, int>)Method(operation, 8))(operation, &pinned)); // GetResults
        return pinned != 0;
    }

    static Pointer Factory(string className, Guid iid)
    {
        using var name = new Text(className);
        nint factory;
        Check(RoGetActivationFactory(name.Handle, &iid, &factory));
        return new(factory);
    }

    static Pointer Activate(string className, Guid iid)
    {
        using var name = new Text(className);
        nint instance;
        Check(RoActivateInstance(name.Handle, &instance));
        using var inspectable = new Pointer(instance);
        return inspectable.As(iid);
    }

    /// <summary>Calls a method that only returns an interface pointer.</summary>
    static Pointer Get(Pointer self, int slot)
    {
        nint result;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(self, slot))(self, &result));
        return new(result);
    }

    static void* Method(nint self, int slot) => (*(void***)self)[slot];

    static void Check(int hresult) => Marshal.ThrowExceptionForHR(hresult);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(HSTRING activatableClassId, Guid* iid, nint* factory);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(HSTRING activatableClassId, nint* instance);

    /// <summary>An interface pointer that this code holds a reference to.</summary>
    readonly struct Pointer(nint value) : IDisposable
    {
        readonly nint value = value;

        public Pointer As(Guid iid)
        {
            Check(Marshal.QueryInterface(value, in iid, out var other));
            return new(other);
        }

        public void Dispose()
        {
            if (value != 0)
                Marshal.Release(value);
        }

        public static implicit operator nint(Pointer pointer) => pointer.value;
    }

    /// <summary>A WinRT string, which this code deletes.</summary>
    readonly struct Text : IDisposable
    {
        public Text(string text)
        {
            HSTRING handle;
            fixed (char* chars = text)
                Check(PInvoke.WindowsCreateString(chars, (uint)text.Length, &handle));
            Handle = handle;
        }

        public Text(HSTRING handle) => Handle = handle;

        public HSTRING Handle { get; }

        public override string ToString()
        {
            uint length;
            var chars = PInvoke.WindowsGetStringRawBuffer(Handle, &length);
            return new string(chars.Value, 0, (int)length);
        }

        public void Dispose() => PInvoke.WindowsDeleteString(Handle);
    }
}
