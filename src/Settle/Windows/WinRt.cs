using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.System.WinRT;

namespace Settle.Windows;

/// <summary>
/// What settle needs to call WinRT APIs through raw interface pointers, as WinRT's own projection would, so that the binary needs
/// no WinRT package. Each interface's methods follow the six of IInspectable, so their slots, from Windows' metadata, start at 6.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal static unsafe partial class WinRt
{
    static readonly Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");

    /// <summary>Waits for an asynchronous operation to succeed. Its result is then there to get.</summary>
    /// <param name="who">What does the work, for errors, for example "Start".</param>
    /// <exception cref="COMException">The operation failed.</exception>
    /// <exception cref="IOException">The time is up, or the operation was canceled.</exception>
    public static void Await(Pointer operation, TimeSpan timeout, string who)
    {
        using var info = operation.As(AsyncInfo);
        var waited = Stopwatch.StartNew();
        int status;
        while (true)
        {
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(info, 7))(info, &status)); // IAsyncInfo.get_Status
            if (status != 0) // Started
                break;
            if (waited.Elapsed > timeout)
                throw new IOException($"{who} did not answer within {timeout.TotalSeconds} seconds");
            Thread.Sleep(20);
        }
        if (status != 1) // Completed; the others are Canceled and Error
        {
            int error;
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(info, 8))(info, &error)); // get_ErrorCode
            Marshal.ThrowExceptionForHR(error);
            throw new IOException($"{who} canceled the request");
        }
    }

    public static Pointer Factory(string className, Guid iid)
    {
        using var name = new Text(className);
        nint factory;
        Check(RoGetActivationFactory(name.Handle, &iid, &factory));
        return new(factory);
    }

    public static Pointer Activate(string className, Guid iid)
    {
        using var name = new Text(className);
        nint instance;
        Check(RoActivateInstance(name.Handle, &instance));
        using var inspectable = new Pointer(instance);
        return inspectable.As(iid);
    }

    /// <summary>Calls a method that only returns an interface pointer.</summary>
    public static Pointer Get(Pointer self, int slot)
    {
        nint result;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(self, slot))(self, &result));
        return new(result);
    }

    public static void* Method(nint self, int slot) => (*(void***)self)[slot];

    public static void Check(int hresult) => Marshal.ThrowExceptionForHR(hresult);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(HSTRING activatableClassId, Guid* iid, nint* factory);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(HSTRING activatableClassId, nint* instance);

    /// <summary>An interface pointer that this code holds a reference to.</summary>
    internal readonly struct Pointer(nint value) : IDisposable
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
    internal readonly struct Text : IDisposable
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
