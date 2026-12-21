using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Wmi;

namespace Settle.Windows;

/// <summary>
/// Defender's preferences through its WMI provider, which Set-MpPreference uses too. Only Defender's service can write the
/// registry values behind them.
/// </summary>
[SupportedOSPlatform("windows6.0.6000")]
internal sealed unsafe partial class WindowsDefender : IDefender
{
    const string Namespace = @"ROOT\Microsoft\Windows\Defender";
    const string Preferences = "MSFT_MpPreference";

    public void Set(string preference, byte? value)
    {
        try
        {
            // Set takes a preference's value, and Remove takes true for each preference to remove.
            if (value is { } v)
                Call("Set", preference, ComVariant.Create(v));
            else
                Call("Remove", preference, ComVariant.Create(true));
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException)
        {
            throw new IOException($"WMI error 0x{e.HResult:X8}");
        }
    }

    /// <summary>Calls a static method of the preferences class with one argument.</summary>
    static void Call(string method, string argument, ComVariant value)
    {
        var services = Connect();
        using var path = new Text(Preferences);
        IWbemClassObject_unmanaged* found = null;
        services.GetObject(path.Value, 0, null!, &found, null);
        IWbemClassObject preferences;
        try
        {
            preferences = ComInterfaceMarshaller<IWbemClassObject>.ConvertToManaged(found)!;
        }
        finally
        {
            ComInterfaceMarshaller<IWbemClassObject>.Free(found);
        }
        fixed (char* methodName = method, argumentName = argument)
        {
            preferences.GetMethod(methodName, 0, out var signature, out _);
            signature.SpawnInstance(0, out var arguments);
            arguments.Put(argumentName, 0, value, 0);
            using var name = new Text(method);
            services.ExecMethod(path.Value, name.Value, 0, null!, arguments, null, null);
        }
    }

    static IWbemServices Connect()
    {
        PInvoke.CoCreateInstance(typeof(WbemLocator).GUID, null, CLSCTX.CLSCTX_INPROC_SERVER, out IWbemLocator locator).ThrowOnFailure();
        using var path = new Text(Namespace);
        locator.ConnectServer(path.Value, default, default, default, 0, default, null!, out var services);
        // WMI acts as settle's own account, and by default a connection does not let it.
        var proxy = ComInterfaceMarshaller<IWbemServices>.ConvertToUnmanaged(services);
        try
        {
            const uint AuthnWinNt = 10, AuthzNone = 0, AuthnLevelCall = 3, ImpLevelImpersonate = 3, CapabilitiesNone = 0;
            Marshal.ThrowExceptionForHR(CoSetProxyBlanket(proxy, AuthnWinNt, AuthzNone, null, AuthnLevelCall, ImpLevelImpersonate, 0, CapabilitiesNone));
        }
        finally
        {
            ComInterfaceMarshaller<IWbemServices>.Free(proxy);
        }
        return services;
    }

    /// <summary>Declared here because CsWin32's version takes an object, and the blanket belongs to one interface pointer.</summary>
    [LibraryImport("ole32.dll")]
    private static partial int CoSetProxyBlanket(
        void* proxy, uint authenticationService, uint authorizationService, char* serverPrincipalName, uint authenticationLevel,
        uint impersonationLevel, nint authenticationInfo, uint capabilities);

    /// <summary>A BSTR, which this code frees.</summary>
    readonly struct Text(string text) : IDisposable
    {
        readonly nint pointer = Marshal.StringToBSTR(text);

        public BSTR Value => new((char*)pointer);

        public void Dispose() => Marshal.FreeBSTR(pointer);
    }
}
