using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32.System.WinRT;
using static Settle.Windows.WinRt;

namespace Settle.Windows;

/// <summary>
/// The settings of the Windows package that holds AppActions.exe, opened with <c>ApplicationDataManager</c>, a WinRT API. They have
/// a container with a Boolean, true, named after the package family of each app that is off. Settings removes it to turn the app on.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed unsafe class WindowsAppActions : IAppActions
{
    const string Package = "MicrosoftWindows.Client.CBS_cw5n1h2txyewy";
    const string Container = "DisabledApps";

    static readonly Guid ApplicationDataManagerStatics = new("1e1862e3-698e-49a1-9752-dee94925b9b3");
    static readonly Guid Map = new("1b0d3570-0877-5ec2-8a2c-3b9539506aca"); // IMap<String, Object>
    static readonly Guid PropertyValueStatics = new("629bdbc8-d932-4ff4-96b9-8d96c5c1e858");
    static readonly Guid PropertyValue = new("4bd682dd-7554-40e9-9a9b-82654ede7e62");

    public bool IsOff(string family) => Try(settings =>
    {
        using var containers = Get(settings, 9); // IApplicationDataContainer.get_Containers, an IMapView
        if (!Has(containers, Container))
            return false;
        using var name = new Text(Container);
        nint found;
        Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, nint*, int>)Method(containers, 6))(containers, name.Handle, &found)); // Lookup
        using var container = new Pointer(found);
        using var values = Values(container);
        if (!Has(values, family))
            return false;
        using var key = new Text(family);
        nint boxed;
        Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, nint*, int>)Method(values, 6))(values, key.Handle, &boxed)); // Lookup
        using var inspectable = new Pointer(boxed);
        using var value = inspectable.As(PropertyValue);
        int type;
        Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(value, 6))(value, &type)); // get_Type
        if (type != 11) // Boolean
            throw new IOException($"{Container} {family} in the settings of {Package} is not a Boolean");
        byte off;
        Check(((delegate* unmanaged[Stdcall]<nint, byte*, int>)Method(value, 18))(value, &off)); // GetBoolean
        return off != 0;
    });

    public void Set(string family, bool off) => Try(settings =>
    {
        using var name = new Text(Container);
        nint created;
        Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, int, nint*, int>)Method(settings, 10))(settings, name.Handle, 0, &created)); // CreateContainer, Always
        using var container = new Pointer(created);
        using var values = Values(container);
        using var key = new Text(family);
        if (off)
        {
            using var statics = Factory("Windows.Foundation.PropertyValue", PropertyValueStatics);
            nint boxed;
            Check(((delegate* unmanaged[Stdcall]<nint, byte, nint*, int>)Method(statics, 17))(statics, 1, &boxed)); // CreateBoolean
            using var value = new Pointer(boxed);
            byte replaced;
            Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, nint, byte*, int>)Method(values, 10))(values, key.Handle, value, &replaced)); // Insert
        }
        else if (Has(values, family))
        {
            Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, int>)Method(values, 11))(values, key.Handle)); // Remove
        }
        return true;
    });

    static Pointer Values(Pointer container)
    {
        using var values = Get(container, 8); // IApplicationDataContainer.get_Values, an IPropertySet
        return values.As(Map);
    }

    /// <summary>Calls HasKey, which IMap and IMapView have at the same place.</summary>
    static bool Has(Pointer map, string key)
    {
        using var text = new Text(key);
        byte has;
        Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, byte*, int>)Method(map, 8))(map, text.Handle, &has));
        return has != 0;
    }

    /// <summary>Opens the package's local settings, and reports a failed call as the storage error it is.</summary>
    static T Try<T>(Func<Pointer, T> use)
    {
        try
        {
            using var statics = Factory("Windows.Management.Core.ApplicationDataManager", ApplicationDataManagerStatics);
            using var family = new Text(Package);
            nint data;
            Check(((delegate* unmanaged[Stdcall]<nint, HSTRING, nint*, int>)Method(statics, 6))(statics, family.Handle, &data)); // CreateForPackageFamily
            using var applicationData = new Pointer(data);
            using var settings = Get(applicationData, 10); // IApplicationData.get_LocalSettings
            return use(settings);
        }
        catch (COMException e)
        {
            throw new IOException($"the settings of {Package} did not open ({e.Message})", e);
        }
    }
}
