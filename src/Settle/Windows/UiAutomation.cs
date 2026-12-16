using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;

namespace Settle.Windows;

/// <summary>
/// Finds and operates controls through UI Automation. It finds them by UI Automation ID, which, unlike the label, does not
/// depend on the display language, and operates them through patterns, which need neither the mouse nor the keyboard.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed class UiAutomation
{
    readonly IUIAutomation automation;

    public UiAutomation()
    {
        PInvoke.CoCreateInstance(typeof(CUIAutomation8).GUID, null, CLSCTX.CLSCTX_INPROC_SERVER, out automation).ThrowOnFailure();
    }

    /// <summary>The top-level windows of a window class.</summary>
    public List<IUIAutomationElement> Windows(string className)
    {
        var found = automation.GetRootElement().FindAll(
            TreeScope.TreeScope_Children,
            automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ClassNamePropertyId, ComVariant.Create(className)));
        return [.. Enumerable.Range(0, found.get_Length()).Select(found.GetElement)];
    }

    /// <summary>The first control with this ID anywhere in a window, or null.</summary>
    public IUIAutomationElement? Find(IUIAutomationElement window, string automationId) => window.FindFirst(
        TreeScope.TreeScope_Descendants,
        automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_AutomationIdPropertyId, ComVariant.Create(automationId)));

    public static T Pattern<T>(IUIAutomationElement element, UIA_PATTERN_ID id) where T : class
    {
        element.GetCurrentPatternAs(id, out T pattern);
        return pattern ?? throw new UiException("a control does not work as expected");
    }

    /// <summary>The handles of the top-level windows of a window class, to tell later which ones were already open.</summary>
    public HashSet<nint> WindowHandles(string className) => [.. Windows(className).Select(Handle)];

    /// <summary>Closes a window, unless it is one of those that were already open. One that does not close is no failure: the change is made.</summary>
    public static void TryClose(IUIAutomationElement window, IReadOnlySet<nint> unless)
    {
        try
        {
            if (!unless.Contains(Handle(window)))
                Pattern<IUIAutomationWindowPattern>(window, UIA_PATTERN_ID.UIA_WindowPatternId).Close();
        }
        catch (Exception e) when (e is UiException || IsUiError(e))
        {
        }
    }

    static unsafe nint Handle(IUIAutomationElement window) => (nint)window.get_CurrentNativeWindowHandle().Value;

    /// <summary>Repeats until a result is there. Controls come and go while a page loads, so errors only mean "not yet".</summary>
    /// <param name="otherwise">What is wrong when the time is up, as a clause.</param>
    /// <exception cref="UiException">The time is up.</exception>
    public static T WaitFor<T>(Func<T?> result, TimeSpan timeout, string otherwise) where T : class
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                if (result() is { } found)
                    return found;
            }
            catch (Exception e) when (e is UiException || IsUiError(e))
            {
            }
            if (waited.Elapsed > timeout)
                throw new UiException(otherwise);
            Thread.Sleep(100);
        }
    }

    /// <summary>Waits until a condition holds.</summary>
    /// <inheritdoc cref="WaitFor{T}"/>
    public static void WaitUntil(Func<bool> condition, TimeSpan timeout, string otherwise) =>
        WaitFor(() => condition() ? "" : null, timeout, otherwise);

    /// <summary>Runs steps in the UI, so that any error they meet says that the UI failed.</summary>
    public static void Run(Action steps)
    {
        try
        {
            steps();
        }
        catch (Exception e) when (IsUiError(e))
        {
            throw new UiException($"UI Automation failed ({e.Message})");
        }
    }

    /// <summary>UI Automation's own HRESULTs arrive as these exceptions.</summary>
    static bool IsUiError(Exception e) =>
        e is COMException or InvalidOperationException or TimeoutException or UnauthorizedAccessException;
}
