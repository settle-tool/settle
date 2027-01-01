using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;

namespace Settle.Windows;

/// <summary>
/// Finds and operates controls through UI Automation. It finds them by UI Automation ID or class where it can, which, unlike the
/// label, do not depend on the display language, and operates them through patterns, which need neither the mouse nor the keyboard.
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
        return List(automation.GetRootElement().FindAll(
            TreeScope.TreeScope_Children,
            automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ClassNamePropertyId, ComVariant.Create(className))));
    }

    /// <summary>The first control with this ID anywhere in a window, or null.</summary>
    public IUIAutomationElement? Find(IUIAutomationElement window, string automationId) => window.FindFirst(
        TreeScope.TreeScope_Descendants,
        automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_AutomationIdPropertyId, ComVariant.Create(automationId)));

    /// <summary>The first control of a type with this ID anywhere in an element, or null.</summary>
    public IUIAutomationElement? Find(IUIAutomationElement within, UIA_CONTROLTYPE_ID type, string automationId) => within.FindFirst(
        TreeScope.TreeScope_Descendants,
        automation.CreateAndCondition(
            automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ControlTypePropertyId, ComVariant.Create((int)type)),
            automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_AutomationIdPropertyId, ComVariant.Create(automationId))));

    /// <summary>The window with this handle.</summary>
    public unsafe IUIAutomationElement Window(nint handle) => automation.ElementFromHandle(new HWND((void*)handle));

    /// <summary>The first control of a class anywhere in a window, or null.</summary>
    public IUIAutomationElement? FindByClass(IUIAutomationElement window, string className) => window.FindFirst(
        TreeScope.TreeScope_Descendants,
        automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ClassNamePropertyId, ComVariant.Create(className)));

    /// <summary>The first control of a type anywhere in an element that meets a condition, or null.</summary>
    public IUIAutomationElement? Find(IUIAutomationElement within, UIA_CONTROLTYPE_ID type, Func<IUIAutomationElement, bool> where) =>
        FindAll(within, type).FirstOrDefault(where);

    /// <summary>The controls of a type anywhere in an element, in the page's order.</summary>
    public List<IUIAutomationElement> FindAll(IUIAutomationElement within, UIA_CONTROLTYPE_ID type) => List(within.FindAll(
        TreeScope.TreeScope_Descendants,
        automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ControlTypePropertyId, ComVariant.Create((int)type))));

    /// <summary>The element itself or the first one in it that can be invoked, such as the link in a row, or null.</summary>
    public IUIAutomationElement? FindInvokable(IUIAutomationElement within) => within.FindFirst(
        TreeScope.TreeScope_Subtree,
        automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_IsInvokePatternAvailablePropertyId, ComVariant.Create(true)));

    static List<IUIAutomationElement> List(IUIAutomationElementArray found) =>
        [.. Enumerable.Range(0, found.get_Length()).Select(found.GetElement)];

    public static string Name(IUIAutomationElement element) => Text(element.get_CurrentName());

    public static string ClassName(IUIAutomationElement element) => Text(element.get_CurrentClassName());

    public static string AutomationId(IUIAutomationElement element) => Text(element.get_CurrentAutomationId());

    /// <summary>Whether a control can be used, and is not greyed out.</summary>
    public static bool IsEnabled(IUIAutomationElement element) => element.get_CurrentIsEnabled();

    /// <summary>Whether an item in a list is selected.</summary>
    public static bool IsSelected(IUIAutomationElement item) =>
        Pattern<IUIAutomationSelectionItemPattern>(item, UIA_PATTERN_ID.UIA_SelectionItemPatternId).get_CurrentIsSelected();

    /// <summary>Whether an input field holds a text, or a page an address. Not every page has one while it loads.</summary>
    public static bool HasValue(IUIAutomationElement element, string value) => Value(element) == value;

    /// <summary>The text in an input field, or a page's address, or null if it has none.</summary>
    public static string? Value(IUIAutomationElement element)
    {
        element.GetCurrentPatternAs(UIA_PATTERN_ID.UIA_ValuePatternId, out IUIAutomationValuePattern? pattern);
        return pattern is null ? null : Text(pattern.get_CurrentValue());
    }

    public static unsafe void SetValue(IUIAutomationElement element, string value)
    {
        var text = (BSTR)Marshal.StringToBSTR(value);
        try
        {
            Pattern<IUIAutomationValuePattern>(element, UIA_PATTERN_ID.UIA_ValuePatternId).SetValue(text);
        }
        finally
        {
            Marshal.FreeBSTR(text);
        }
    }

    public static void Invoke(IUIAutomationElement element) =>
        Pattern<IUIAutomationInvokePattern>(element, UIA_PATTERN_ID.UIA_InvokePatternId).Invoke();

    static unsafe string Text(BSTR text)
    {
        try
        {
            return text.ToString() ?? "";
        }
        finally
        {
            Marshal.FreeBSTR(text);
        }
    }

    public static T Pattern<T>(IUIAutomationElement element, UIA_PATTERN_ID id) where T : class
    {
        element.GetCurrentPatternAs(id, out T pattern);
        return pattern ?? throw new UiException("a control does not work as expected");
    }

    /// <summary>
    /// The handles of the top-level windows of a window class, to tell later which ones were already open. One that is closing,
    /// such as the one settle used just before, can go away while it is asked for its handle, so an error means to list again.
    /// </summary>
    /// <exception cref="UiException">A window keeps failing to answer.</exception>
    public HashSet<nint> WindowHandles(string className) => WaitFor(
        () => Windows(className).Select(Handle).ToHashSet(), TimeSpan.FromSeconds(10), "an open window did not answer");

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

    /// <summary>The process that owns a window. Chrome gives its own windows' UI Automation process ID as 0, so this asks Windows.</summary>
    /// <exception cref="ArgumentException">It has exited.</exception>
    public static Process ProcessOf(IUIAutomationElement window)
    {
        _ = PInvoke.GetWindowThreadProcessId(window.get_CurrentNativeWindowHandle(), out var id);
        return Process.GetProcessById((int)id);
    }

    public static unsafe nint Handle(IUIAutomationElement window) => (nint)window.get_CurrentNativeWindowHandle().Value;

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

    /// <summary>
    /// Repeats an action until it has had its effect, with time in between for that. An app can ignore one that comes
    /// while it is loading a page, or just after it shows a dialog.
    /// </summary>
    /// <param name="action">Returns whether it could act.</param>
    /// <inheritdoc cref="WaitFor{T}"/>
    public static void RepeatUntil(Func<bool> condition, Func<bool> action, TimeSpan between, TimeSpan timeout, string otherwise)
    {
        Stopwatch? acted = null;
        WaitUntil(
            () =>
            {
                if (condition())
                    return true;
                if ((acted is null || acted.Elapsed > between) && action())
                    acted = Stopwatch.StartNew();
                return false;
            },
            timeout,
            otherwise);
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
    public static bool IsUiError(Exception e) =>
        e is COMException or InvalidOperationException or TimeoutException or UnauthorizedAccessException;
}
