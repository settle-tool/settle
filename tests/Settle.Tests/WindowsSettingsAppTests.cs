using System.Diagnostics;
using System.Runtime.Versioning;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Turning several switches in the real Settings app in one run, as a file that names more than one makes settle do. The desktop
/// has one Settings window, so these never run while another test uses it.
/// </summary>
[Trait("Category", "Disposable")]
[SupportedOSPlatform("windows10.0.22000")]
[Collection(nameof(AloneOnTheDesktop))]
public sealed class WindowsSettingsAppTests(ITestOutputHelper output)
{
    const string WindowClass = "ApplicationFrameWindow";

    static readonly RegistryValueName TaskView = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton");

    /// <summary>settle lists the open windows right after it closed one, which must not fail while that one goes away.</summary>
    [DisposableFact]
    public void Open_windows_can_be_listed_while_one_closes()
    {
        RefuseUnlessDisposable();
        var ui = new UiAutomation();
        var failures = new List<string>();
        for (var round = 0; round < 8; round++)
        {
            ShellProcess.Start("explorer.exe", "ms-settings:autoplay");
            var window = UiAutomation.WaitFor(
                () => ui.Windows(WindowClass).Find(w => ui.Find(w, "SystemSettings_Autoplay_IsEnabled_ToggleSwitch") is not null),
                TimeSpan.FromSeconds(60),
                "Settings did not open");
            UiAutomation.TryClose(window, unless: new HashSet<nint>());
            var closing = Stopwatch.StartNew();
            var listed = 0;
            while (closing.Elapsed < TimeSpan.FromSeconds(2))
            {
                try
                {
                    _ = ui.WindowHandles(WindowClass);
                    listed++;
                }
                catch (Exception e) when (UiAutomation.IsUiError(e))
                {
                    failures.Add($"round {round}, {closing.ElapsedMilliseconds} ms after closing: 0x{e.HResult:X8} {e.Message}");
                }
            }
            output.WriteLine($"Round {round}: listed {listed} times, {failures.Count} failures so far.");
        }
        Assert.Empty(failures);
    }

    /// <summary>Each switch opens its page right after settle closed Settings on another one.</summary>
    [DisposableFact]
    public void Switches_on_different_pages_can_follow_each_other()
    {
        RefuseUnlessDisposable();
        var registry = new WindowsRegistry();
        var settings = new WindowsSettingsApp();
        RegistryValueName[] names = [ApplyTests.DisableAutoplay, TaskView];
        var stock = names.Select(registry.Read).ToList();
        registry.Write(ApplyTests.DisableAutoplay, new DwordData(0));
        registry.Write(TaskView, new DwordData(1));
        try
        {
            for (var round = 0; round < 4; round++)
            {
                var on = round % 2 == 1;
                Flip("ms-settings:autoplay", "SystemSettings_Autoplay_IsEnabled_ToggleSwitch", ApplyTests.DisableAutoplay, on, on ? 0u : 1u);
                Flip("ms-settings:taskbar", "SystemSettings_DesktopTaskbar_TaskView_ToggleSwitch", TaskView, on, on ? 1u : 0u);
            }
        }
        finally
        {
            foreach (var (name, data) in names.Zip(stock))
            {
                if (data is null)
                    registry.Delete(name);
                else
                    registry.Write(name, data);
            }
        }

        void Flip(string uri, string automationId, RegistryValueName name, bool on, uint stored)
        {
            var started = Stopwatch.StartNew();
            settings.Flip(uri, automationId, on, () => registry.Read(name) is { } data ? data == new DwordData(stored) : on); // absent means on
            output.WriteLine($"{uri} {(on ? "on" : "off")}: {started.ElapsedMilliseconds} ms");
        }
    }

    static void RefuseUnlessDisposable()
    {
        if (!DisposableEnvironment.IsMarked)
            throw new InvalidOperationException($"Refusing to change real settings without {DisposableEnvironment.Marker}=1.");
    }
}

[CollectionDefinition(nameof(AloneOnTheDesktop), DisableParallelization = true)]
public sealed class AloneOnTheDesktop;
