using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using Settle.Chromium;
using Settle.Features.WindowsMachine;
using Settle.Features.WindowsUser;
using Settle.Results;
using Settle.Settings;
using Settle.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Settle.Tests;

/// <summary>
/// The fast tier: real reads and writes through the real environment, in a disposable one only. For each setting:
/// check finds drift, apply, check passes, apply again changes nothing, and restore returns the stored original.
/// </summary>
[Trait("Category", "Disposable")]
[SupportedOSPlatform("windows")]
public sealed class FastTierTests(ITestOutputHelper output) : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("settle-fast-tier-").FullName;
    readonly WindowsRegistry registry = new();

    /// <summary>The published binary to test, or null to run settle in this process. CI sets it to cover Native AOT.</summary>
    static readonly string? Binary = Environment.GetEnvironmentVariable("SETTLE_BINARY");

    /// <summary>Whether this is Windows Server, which one of CI's runners has and which lacks some of Windows 11's features.</summary>
    static bool IsServer => Microsoft.Win32.Registry.GetValue(
        @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "InstallationType", null) is not "Client";

    /// <summary>Where settle keeps its state: in this test's folder, or, for the binary, which has no option for that, in the real ones.</summary>
    AppEnvironment Env => Binary is null
        ? AppEnvironment.Real() with { UserStateFolder = Path.Combine(folder, "state"), MachineStateFolder = Path.Combine(folder, "machine-state") }
        : AppEnvironment.Real();

    /// <summary>The binary uses the real state folders, so a failed test would leave its originals for the next test's restore.</summary>
    public void Dispose()
    {
        if (Binary is not null && ran)
            Run("forget", "--all");
        Directory.Delete(folder, recursive: true);
    }

    [DisposableFact]
    public void AutoPlay_from_its_stock_value()
    {
        RefuseUnlessDisposable();
        AutoPlayRoundTrip(registry.Read(ApplyTests.DisableAutoplay));
    }

    [DisposableFact]
    public void AutoPlay_from_an_absent_value()
    {
        RefuseUnlessDisposable();
        var stock = registry.Read(ApplyTests.DisableAutoplay);
        registry.Delete(ApplyTests.DisableAutoplay);
        try
        {
            AutoPlayRoundTrip(null);
        }
        finally
        {
            if (stock is not null)
                registry.Write(ApplyTests.DisableAutoplay, stock);
        }
    }

    [DisposableFact]
    public void RegionalFormat_from_its_stock_values()
    {
        RefuseUnlessDisposable();
        RegionalFormatRoundTrip();
    }

    /// <summary>A new account stores no formats; it uses its locale's.</summary>
    [DisposableFact]
    public void RegionalFormat_from_absent_values()
    {
        RefuseUnlessDisposable();
        FromInternationalValues(key =>
        {
            foreach (var name in key.GetValueNames())
                key.DeleteValue(name);
        });
    }

    [DisposableFact]
    public void RegionalFormat_from_stored_values()
    {
        RefuseUnlessDisposable();
        FromInternationalValues(_ =>
        {
            var formats = new WindowsRegionalFormats();
            foreach (var type in Enum.GetValues<RegionalFormatType>())
                formats.Set(type, formats.LocaleDefault(type));
        });
    }

    /// <summary>Round-trips from prepared values, then puts back the stock ones for the other tests.</summary>
    void FromInternationalValues(Action<Microsoft.Win32.RegistryKey> prepare, bool roundTrip = true)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(International, writable: true)!;
        var stock = InternationalValues();
        try
        {
            prepare(key);
            if (roundTrip)
                RegionalFormatRoundTrip();
        }
        finally
        {
            foreach (var name in key.GetValueNames())
                key.DeleteValue(name);
            foreach (var (name, value) in stock)
                key.SetValue(name, value);
        }
    }

    [DisposableFact]
    public void One_regional_format_restores_on_its_own()
    {
        RefuseUnlessDisposable();
        var before = InternationalValues();
        Assert.Equal(ExitCodes.Success, Run("apply", RegionalFormatFile()));
        Assert.Equal(ExitCodes.Success, Run("restore", "--force", "regionalFormat.shortDate"));

        var after = InternationalValues();
        foreach (var name in (string[])["sShortDate", "iDate", "sDate"])
            Assert.Equal(before.GetValueOrDefault(name), after.GetValueOrDefault(name));
        Assert.Equal("dddd, dd MMMM yyyy", after["sLongDate"]);
        Assert.Equal(ExitCodes.Success, Run("restore"));
        Assert.Equal(before, InternationalValues());
    }

    /// <summary>Applies formats no locale has, then restores, including every value Windows derives from them.</summary>
    void RegionalFormatRoundTrip()
    {
        var before = InternationalValues();
        output.WriteLine(string.Join(Environment.NewLine, before.Select(v => $"Stock {v.Key}: {v.Value}")));
        RoundTrip(RegionalFormatFile());
        Assert.Equal(before, InternationalValues());
    }

    const string RegionalFormatJson = """
        "regionalFormat": { "shortDate": "yyyy-MM-dd", "longDate": "dddd, dd MMMM yyyy", "shortTime": "HH.mm", "longTime": "HH.mm.ss" }
        """;

    string RegionalFormatFile() => WriteFile(RegionalFormatJson);

    const string International = @"Control Panel\International";

    static SortedDictionary<string, string> InternationalValues() => InternationalValues(Microsoft.Win32.Registry.CurrentUser, "");

    static SortedDictionary<string, string> InternationalValues(Microsoft.Win32.RegistryKey root, string prefix)
    {
        using var key = root.OpenSubKey(prefix + International)!;
        return new(key.GetValueNames().ToDictionary(n => n, n => $"{key.GetValue(n)}"), StringComparer.Ordinal);
    }

    /// <summary>Applies the opposite of the current value, then restores, ending exactly where it started.</summary>
    void AutoPlayRoundTrip(RegistryData? original)
    {
        output.WriteLine($"Stock {ApplyTests.DisableAutoplay}: {original?.ToString() ?? "absent"}");
        var on = original is null or DwordData { Value: 0 };
        RoundTrip(WriteFile($"\"autoPlay\": {(on ? "false" : "true")}"));
        Assert.Equal(original, registry.Read(ApplyTests.DisableAutoplay));
    }

    public static TheoryData<string> RegistrySettings => [.. RegistrySettingTests.Written.Select(r => r.Data.Item1).Distinct()];

    /// <summary>
    /// Each value of a registry setting, from the setting's stock values and from absent ones: settle writes what Windows
    /// writes, reads it back, and restore ends exactly where it started.
    /// </summary>
    [DisposableTheory]
    [MemberData(nameof(RegistrySettings))]
    public void Registry_setting(string key)
    {
        RefuseUnlessDisposable();
        var rows = RegistrySettingTests.Written.Select(r => r.Data).Where(r => r.Item1 == key).ToList();
        if (RegistrySettingTests.Registrations.TryGetValue(key, out var registration) && !registry.KeyExists(RegistryRoot.LocalMachine, registration))
        {
            Assert.Equal(ExitCodes.Incomplete, Run("apply", WriteFile(RegistrySettingTests.Json(key, rows[0].Item2))));
            Assert.Contains("this PC does not have the feature", lastStderr, StringComparison.Ordinal);
            return;
        }
        using var lifted = new LiftedPolicies(registry, PoliciesOf(key));
        var package = Path.Combine(folder, "package");
        using var app = key switch
        {
            "gameBar.openWithController" => StandInPackage.GameBar(package),
            "lockScreen.widgets.enabled" => StandInPackage.Named(package, RegistrySettingTests.WidgetsPlatform),
            "mobileDevices.access" => StandInPackage.Named(package, RegistrySettingTests.CrossDevice),
            _ => null,
        };
        var listed = key == "resume.apps.oneDrive" && registry.Read(RegistrySettingTests.OneDriveName) is null;
        if (listed)
            registry.Write(RegistrySettingTests.OneDriveName, new StringData("ResumeOneDrive"));
        var names = rows.SelectMany(r => RegistrySettingTests.Parse(r.Item3).Select(p => p.Name)).Distinct().ToList();
        var stock = names.Select(registry.Read).ToList();
        output.WriteLine($"Stock: {string.Join("; ", names.Zip(stock, (n, d) => $"{n} {d?.ToString() ?? "absent"}"))}");
        try
        {
            foreach (var start in (List<RegistryData?>[])[stock, [.. names.Select(_ => (RegistryData?)null)]])
            {
                Put(start);
                // A state Windows leaves that settle does not write, such as a new account's, restores as the value's written form.
                var restored = start.All(d => d is null) || rows.Any(r => RegistrySettingTests.Parse(r.Item3).Select(s => s.Data).SequenceEqual(start))
                    ? start
                    : [.. RegistrySettingTests.Parse(rows.First(r => Run("check", WriteFile(RegistrySettingTests.Json(key, r.Item2))) == ExitCodes.Success).Item3).Select(s => s.Data)];
                var first = true;
                foreach (var (_, value, state) in rows)
                {
                    var file = WriteFile(RegistrySettingTests.Json(key, value));
                    if (Run("check", file) == ExitCodes.Success)
                        continue;
                    if (first)
                    {
                        RoundTrip(file);
                        first = false;
                    }
                    Assert.Equal(ExitCodes.Success, Run("apply", file));
                    Assert.Equal(RegistrySettingTests.Parse(state).Select(s => s.Data), names.Select(registry.Read));
                    Assert.Equal(ExitCodes.Success, Run("check", file));
                    Assert.Equal(ExitCodes.Success, Run("restore"));
                    Assert.Equal(restored, names.Select(registry.Read));
                    Put(start);
                }
            }
        }
        finally
        {
            Put(stock);
            if (listed)
                registry.DeleteKey(RegistryRoot.CurrentUser, RegistrySettingTests.OneDriveName.Key);
        }

        void Put(IReadOnlyList<RegistryData?> data)
        {
            foreach (var (name, d) in names.Zip(data))
            {
                if (d is null)
                    registry.Delete(name);
                else
                    registry.Write(name, d);
            }
        }
    }

    static IEnumerable<RegistryValueName> PoliciesOf(string key) => RegistrySettingTests.Policies.Select(p => (Key: p.Data.Item1, Policy: p.Data.Item2))
        .Concat(RegistrySettingTests.NoEffect.Select(p => (Key: p.Data.Item1, Policy: p.Data.Item2)))
        .Where(p => p.Key == key)
        .SelectMany(p => RegistrySettingTests.Parse(p.Policy).Select(v => v.Name))
        .Distinct();

    /// <summary>
    /// Removes policies while a test runs, then puts them back. CI's runners turn off diagnostic data and Game Mode by policy, which
    /// keeps the settings under test from taking effect.
    /// </summary>
    sealed class LiftedPolicies : IDisposable
    {
        readonly WindowsRegistry registry;
        readonly List<(RegistryValueName Name, RegistryData Data)> lifted = [];

        public LiftedPolicies(WindowsRegistry registry, IEnumerable<RegistryValueName> policies)
        {
            this.registry = registry;
            foreach (var name in policies)
            {
                if (registry.Read(name) is not { } data)
                    continue;
                lifted.Add((name, data));
                registry.Delete(name);
            }
        }

        public void Dispose()
        {
            foreach (var (name, data) in lifted)
                registry.Write(name, data);
        }
    }

    /// <summary>Asks for the ID as apps do, because Windows also keeps a copy of the value, which it might prefer.</summary>
    [DisposableFact]
    public void Advertising_ID()
    {
        RefuseUnlessDisposable();
        const string Info = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
        List<RegistryValueName> names =
        [
            new(RegistryRoot.CurrentUser, Info, "Enabled"),
            new(RegistryRoot.CurrentUser, Info, "Id"),
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CPSS\Store\AdvertisingInfo", "Value"),
        ];
        var stock = names.Select(registry.Read).ToList();
        output.WriteLine($"Stock: {string.Join("; ", names.Zip(stock, (n, d) => $"{n.Name} {(d is null ? "absent" : n.Name == "Id" ? "present" : d)}"))}");
        try
        {
            foreach (var start in (bool?[])[true, false, null])
            {
                foreach (var name in names)
                    registry.Delete(name);
                if (start is { } on)
                    registry.Write(names[0], new DwordData(on ? 1u : 0u));
                Assert.Equal(start ?? false, HasId());
                if (start is null)
                    names.ForEach(registry.Delete);
                var file = WriteFile($"\"advertisingId\": {(start is true ? "false" : "true")}");
                Assert.Equal(ExitCodes.Success, Run("apply", file));
                Assert.Equal(start is not true, HasId());
                Assert.Equal(ExitCodes.Success, Run("check", file));
                Assert.Equal(ExitCodes.Success, Run("restore"));
                Assert.Equal(start ?? false, HasId());
                RoundTrip(file);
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

        static bool HasId()
        {
            const string Ask = "[Windows.System.UserProfile.AdvertisingManager, Windows.System.UserProfile, ContentType = WindowsRuntime]::AdvertisingId.Length";
            var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", Ask]) { RedirectStandardOutput = true };
            start.Environment.Remove("PSModulePath");
            using var process = Process.Start(start)!;
            var length = process.StandardOutput.ReadToEnd().Trim();
            Assert.Contains(length, (string[])["0", "32"]);
            return length == "32";
        }
    }

    /// <summary>Asks for the level as apps do, because Windows also keeps a copy of it, which it might prefer.</summary>
    [DisposableFact]
    public void Diagnostic_data()
    {
        RefuseUnlessDisposable();
        List<RegistryValueName> names =
        [
            new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry"),
            new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "MaxTelemetryAllowed"),
            new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CPSS\Store\AllowTelemetry", "Value"),
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Input\TIPC", "Enabled"),
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CPSS\Store\ImproveInkingAndTyping", "Value"),
        ];
        using var lifted = new LiftedPolicies(registry, DiagnosticDataTests.Policies);
        var stock = names.Select(registry.Read).ToList();
        output.WriteLine($"Stock: {string.Join("; ", names.Zip(stock, (n, d) => $"{n} {d?.ToString() ?? "absent"}"))}; level {Level()}");
        try
        {
            foreach (var (level, copy) in ((uint?, uint?)[])[(3, 3), (1, 1), (null, 1), (null, 3), (null, null)])
            {
                Put(names[0], level);
                Put(names[1], level);
                Put(names[2], copy);
                var on = (level ?? copy) == 3;
                Assert.Equal(on ? "Full" : "Basic", Level());
                var file = WriteFile($"\"diagnosticData\": {{ \"optional\": {(on ? "false" : "true")} }}", "windows-machine");
                Assert.Equal(ExitCodes.Success, Run("apply", file));
                Assert.Equal(on ? "Basic" : "Full", Level());
                Assert.Equal(ExitCodes.Success, Run("restore"));
                Assert.Equal(on ? "Full" : "Basic", Level());
                RoundTrip(file, "windows-machine.state.json");
            }
            foreach (var (value, copy) in ((uint?, uint?)[])[(1, 1), (0, 0), (null, 1), (null, null)])
            {
                Put(names[3], value);
                Put(names[4], copy);
                RoundTrip(WriteFile($"\"diagnosticData\": {{ \"inkingAndTyping\": {((value ?? copy ?? 0) == 1 ? "false" : "true")} }}"));
                Assert.Equal(new DwordData(value ?? copy ?? 0), registry.Read(names[3]));
            }
        }
        finally
        {
            foreach (var (name, data) in names.Zip(stock))
                Put(name, (data as DwordData)?.Value);
        }

        void Put(RegistryValueName name, uint? data)
        {
            if (data is { } d)
                registry.Write(name, new DwordData(d));
            else
                registry.Delete(name);
        }

        static string Level()
        {
            const string Ask = "[Windows.System.Profile.PlatformDiagnosticsAndUsageDataSettings, Windows.System.Profile, ContentType = WindowsRuntime]::CollectionLevel";
            var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", Ask]) { RedirectStandardOutput = true };
            start.Environment.Remove("PSModulePath");
            using var process = Process.Start(start)!;
            return process.StandardOutput.ReadToEnd().Trim();
        }
    }

    /// <summary>settle reads what Windows stored, and leaves it alone when the file wants the other value.</summary>
    [DisposableFact]
    public void Location_services()
    {
        RefuseUnlessDisposable();
        var stock = Assert.IsType<StringData>(registry.Read(LocationServicesTests.Consent));
        output.WriteLine($"Stock: {stock}");
        var on = stock == new StringData("Allow");

        Assert.Equal(ExitCodes.Success, Run("check", WriteFile($"\"locationServices\": {(on ? "true" : "false")}", "windows-machine")));
        Assert.Equal(ExitCodes.Incomplete, Run("apply", WriteFile($"\"locationServices\": {(on ? "false" : "true")}", "windows-machine")));
        Assert.Contains("so do it by hand", lastStderr, StringComparison.Ordinal);
        Assert.Equal(stock, registry.Read(LocationServicesTests.Consent));
    }

    /// <summary>
    /// settle reads the dismissals that Windows keeps for the whole PC, and leaves them alone. Windows Sandbox has no Windows
    /// Security app to dismiss a warning in, so the test stores what the app stored on a PC.
    /// </summary>
    [DisposableFact]
    public void Dismissed_machine_wide_warnings()
    {
        RefuseUnlessDisposable();
        Assert.All(DismissedWarningTests.Locations(Session.UserSid()), warning =>
        {
            var (key, location) = warning;
            string File(bool value) => WriteFile(DismissedWarningTests.Setting(key, value), DismissedWarningTests.FileType(key));
            var stock = registry.Read(location);
            Assert.Null(stock);
            try
            {
                Assert.Equal(ExitCodes.Success, Run("check", File(true)));
                Assert.Equal(ExitCodes.Incomplete, Run("apply", File(false)));
                Assert.Contains("so do it by hand", lastStderr, StringComparison.Ordinal);
                Assert.Null(registry.Read(location));

                registry.Write(location, new DwordData(0));
                Assert.Equal(ExitCodes.Success, Run("check", File(false)));
                Assert.Equal(ExitCodes.Incomplete, Run("apply", File(true)));
                Assert.Equal(new DwordData(0), registry.Read(location));
            }
            finally
            {
                registry.Delete(location);
            }
        });
    }

    /// <summary>Windows Sandbox lacks the Xbox app. A stand-in makes settle write, though Settings keeps its switch greyed out.</summary>
    [DisposableFact]
    public void Xbox_mode()
    {
        RefuseUnlessDisposable();
        using var app = StandInPackage.Named(Path.Combine(folder, "xbox"), XboxModeTests.Package);
        var stock = registry.Read(XboxModeTests.HomeApp);
        output.WriteLine($"Stock: {stock?.ToString() ?? "absent"}; the Xbox app is {app}");
        if (!registry.KeyExists(RegistryRoot.LocalMachine, XboxModeTests.Registration))
        {
            // Windows Server has no XBOX mode.
            Assert.Equal(ExitCodes.Incomplete, Run("apply", WriteFile("\"xboxMode\": true")));
            Assert.Contains("this PC does not have the feature", lastStderr, StringComparison.Ordinal);
            return;
        }
        try
        {
            registry.Delete(XboxModeTests.HomeApp);
            RoundTrip(WriteFile("\"xboxMode\": false"));
            Assert.Null(registry.Read(XboxModeTests.HomeApp));
            registry.Write(XboxModeTests.HomeApp, new StringData(""));
            RoundTrip(WriteFile("\"xboxMode\": true"));
            Assert.Equal(new StringData(""), registry.Read(XboxModeTests.HomeApp));
        }
        finally
        {
            if (stock is null)
                registry.Delete(XboxModeTests.HomeApp);
            else
                registry.Write(XboxModeTests.HomeApp, stock);
        }
    }

    /// <summary>Windows Sandbox lacks the apps, so stand-ins take their place, which have no actions of their own.</summary>
    [DisposableTheory]
    [InlineData("copilot")]
    [InlineData("paint")]
    [InlineData("photoViewer")]
    public void App_actions(string app)
    {
        RefuseUnlessDisposable();
        var family = AppActionsTests.Apps.Select(a => a.Data).Single(a => a.Item1 == app).Item2;
        using var package = StandInPackage.Named(Path.Combine(folder, app), family);
        var actions = AppEnvironment.Real().AppActions;
        var stock = actions.IsOff(family);
        output.WriteLine($"Stock: {(stock ? "off" : "on")}; the app is {package}");
        try
        {
            foreach (var off in (bool[])[false, true])
            {
                actions.Set(family, off);
                RoundTrip(WriteFile($"\"appActions\": {{ \"{app}\": {(off ? "true" : "false")} }}"));
                Assert.Equal(off, actions.IsOff(family));
            }
        }
        finally
        {
            actions.Set(family, stock);
        }
    }

    /// <summary>Windows Sandbox lacks the startup entry a normal PC has, so this adds it there.</summary>
    [DisposableFact]
    public void WindowsSecurityNotificationIcon()
    {
        RefuseUnlessDisposable();
        using var run = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(MachineTests.Run.Key, writable: true)!;
        var added = run.GetValue(MachineTests.Run.Name) is null;
        if (added)
            run.SetValue(MachineTests.Run.Name, @"%windir%\system32\SecurityHealthSystray.exe", Microsoft.Win32.RegistryValueKind.ExpandString);
        var stock = registry.Read(MachineTests.Approved);
        output.WriteLine($"Stock startup entry: {(added ? "absent" : "present")}; {MachineTests.Approved}: {stock?.ToString() ?? "absent"}");
        try
        {
            foreach (var flags in (byte?[])[null, 0, 1, 2, 5, 6])
            {
                RegistryData? original = flags is { } f ? new BinaryData([f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]) : null;
                if (original is null)
                    registry.Delete(MachineTests.Approved);
                else
                    registry.Write(MachineTests.Approved, original);
                var on = flags is null || flags % 2 == 0;
                RoundTrip(WriteFile($"\"startupApps\": {{ \"windowsSecurityNotificationIcon\": {(on ? "false" : "true")} }}", "windows-machine"), "windows-machine.state.json");
                var restored = registry.Read(MachineTests.Approved);
                if (on)
                    Assert.Equal(original, restored);
                else
                    Assert.Equal([flags!.Value, 0, 0, 0], Assert.IsType<BinaryData>(restored).Value[..4]); // the time is new
            }
        }
        finally
        {
            if (added)
                run.DeleteValue(MachineTests.Run.Name);
            if (stock is null)
                registry.Delete(MachineTests.Approved);
            else
                registry.Write(MachineTests.Approved, stock);
        }
    }

    /// <summary>
    /// The account's startup entries: Edge's, found by its prefix, and OneDrive's. Windows Sandbox has neither, because Edge adds
    /// its own when it turns on startup boost, and OneDrive when it is set up, so the test adds a missing one with the app's
    /// command line.
    /// </summary>
    [DisposableTheory]
    [InlineData("microsoftEdge", "MicrosoftEdgeAutoLaunch_", "0123456789ABCDEF0123456789ABCDEF", @"""C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"" --no-startup-window --win-session-start")]
    [InlineData("oneDrive", "OneDrive", "", @"""C:\Program Files\Microsoft OneDrive\OneDrive.exe"" /background")]
    public void Account_startup_entry(string key, string prefix, string hash, string command)
    {
        RefuseUnlessDisposable();
        using var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)!;
        var name = run.GetValueNames().FirstOrDefault(
            n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && n.Length == prefix.Length + hash.Length);
        var added = name is null;
        name ??= prefix + hash;
        if (added)
            run.SetValue(name, command);
        var approved = new RegistryValueName(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", name);
        var stock = registry.Read(approved);
        output.WriteLine($"Stock startup entry: {(added ? "absent" : "present")}; {approved}: {stock?.ToString() ?? "absent"}");
        try
        {
            foreach (var flags in (byte?[])[null, 0, 1, 2, 3])
            {
                RegistryData? original = flags is { } f ? new BinaryData([f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]) : null;
                if (original is null)
                    registry.Delete(approved);
                else
                    registry.Write(approved, original);
                var on = flags is null || flags % 2 == 0;
                RoundTrip(WriteFile($"\"startupApps\": {{ \"{key}\": {(on ? "false" : "true")} }}"));
                var restored = registry.Read(approved);
                if (on)
                    Assert.Equal(original, restored);
                else
                    Assert.Equal([flags!.Value, 0, 0, 0], Assert.IsType<BinaryData>(restored).Value[..4]); // the time is new
            }
        }
        finally
        {
            if (added)
                run.DeleteValue(name);
            if (stock is null)
                registry.Delete(approved);
            else
                registry.Write(approved, stock);
        }
    }

    /// <summary>Turns off a sender whose key is there or not. Only Settings can turn it on, which deletes the value.</summary>
    [DisposableTheory]
    [MemberData(nameof(AppNotificationTests.Senders), MemberType = typeof(AppNotificationTests))]
    public void App_notifications(string key, string sender, string name)
    {
        RefuseUnlessDisposable();
        var enabled = AppNotificationTests.Enabled(sender);
        var stock = registry.Read(enabled);
        output.WriteLine($"Stock {name}: {stock?.ToString() ?? "absent"}");
        var file = WriteFile($"\"notifications\": {{ \"apps\": {{ \"{key}\": false }} }}");
        try
        {
            registry.Delete(enabled);
            Assert.Equal(ExitCodes.Incomplete, Run("check", file));
            Assert.Equal(ExitCodes.Success, Run("apply", file));
            Assert.Equal(ExitCodes.Success, Run("check", file));
            Assert.Equal(new DwordData(0), registry.Read(enabled));
            Assert.Equal(ExitCodes.Incomplete, Run("restore"));
            Assert.Contains("do it by hand: Settings > System > Notifications", lastStderr, StringComparison.Ordinal);
            registry.Delete(enabled);
            Assert.Equal(ExitCodes.Success, Run("restore"));
        }
        finally
        {
            if (stock is not null)
                registry.Write(enabled, stock);
        }
    }

    /// <summary>
    /// Uninstalls an app, or its stand-in, which settle cannot bring back. Another app stays. Where the real app was there, as on
    /// CI, Windows still has its files, so the command that settle lists for apps the Store does not offer brings it back.
    /// </summary>
    [DisposableFact]
    public void Apps_uninstall()
    {
        RefuseUnlessDisposable();
        const string Weather = "Microsoft.BingWeather_8wekyb3d8bbwe";
        const string Calculator = "Microsoft.WindowsCalculator_8wekyb3d8bbwe";
        using var weather = StandInPackage.Named(Path.Combine(folder, "weather"), Weather);
        using var calculator = StandInPackage.Calculator(Path.Combine(folder, "calculator"));
        output.WriteLine($"Weather is {weather}, Calculator {calculator}.");
        var file = WriteFile("\"apps\": { \"weather\": false }");

        Assert.Equal(ExitCodes.Incomplete, Run("check", file));
        Assert.True(Env.PackageInstalled(Weather));
        Assert.Equal(ExitCodes.Success, Run("apply", file));
        Assert.False(Env.PackageInstalled(Weather));
        Assert.True(Env.PackageInstalled(Calculator));
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run("apply", "-v", file));
        Assert.Equal("", lastStdout);

        Assert.Equal(ExitCodes.Incomplete, Run("restore"));
        Assert.Contains("do it by hand: Microsoft Store > MSN Weather > Install", lastStderr, StringComparison.Ordinal);
        if (weather.IsReal)
            StandInPackage.PowerShell($"Add-AppxPackage -RegisterByFamilyName -MainPackage {Weather}", StandInPackage.Limit);
        using var again = StandInPackage.Named(Path.Combine(folder, "again"), Weather);
        Assert.Equal(weather.IsReal, again.IsReal);
        Assert.Equal(ExitCodes.Success, Run("restore"));
    }

    /// <summary>A packaged app's startup task, from no state at all and from each one that Settings or the app leaves.</summary>
    [DisposableTheory]
    [MemberData(nameof(StartupTaskTests.Tasks), MemberType = typeof(StartupTaskTests))]
    public void Startup_task(string key, string family, string task)
    {
        RefuseUnlessDisposable();
        using var app = StandInPackage.Named(Path.Combine(folder, "app"), family, task);
        var values = ((string[])["State", "UserEnabledStartupOnce", "LastDisabledTime"]).Select(n => StartupTaskTests.Value(family, task, n)).ToArray();
        var state = values[0];
        var stock = values.Select(registry.Read).ToArray();
        output.WriteLine($"{key} is {app}. Stock: {string.Join("; ", values.Zip(stock, (v, d) => $"{v.Name} {d?.ToString() ?? "absent"}"))}");
        try
        {
            foreach (var start in (uint?[])[null, 0, 1, 2])
            {
                if (start is { } s)
                    registry.Write(state, new DwordData(s));
                else
                    registry.DeleteKey(RegistryRoot.CurrentUser, state.Key);
                var on = start is null or 2;
                RoundTrip(WriteFile($"\"startupApps\": {{ \"{key}\": {(on ? "false" : "true")} }}"));
                Assert.Equal(start is null ? null : new DwordData(on ? 2u : 1u), registry.Read(state));
            }
        }
        finally
        {
            foreach (var (value, data) in values.Zip(stock))
            {
                if (data is null)
                    registry.Delete(value);
                else
                    registry.Write(value, data);
            }
        }
    }

    /// <summary>
    /// Flips the toggle in the real Settings app, both ways. Windows 11 denies writing the value, so settle itself makes
    /// the stored 0 that the second round starts from.
    /// </summary>
    [DisposableFact]
    public void Taskbar_widgets()
    {
        RefuseUnlessDisposable();
        if (IsServer)
        {
            // Windows Server has no Widgets, and its Settings shows no toggle even with a stand-in.
            Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", WriteFile("\"taskbar\": { \"widgets\": false }")));
            Assert.Equal(ExitCodes.Incomplete, Run("apply", "--allow-uia", WriteFile("\"taskbar\": { \"widgets\": true }")));
            Assert.Contains("this PC does not have the feature", lastStderr, StringComparison.Ordinal);
            return;
        }
        using var widgets = StandInPackage.Widgets(Path.Combine(folder, "widgets"));
        var stock = registry.Read(UiaTests.TaskbarDa);
        output.WriteLine($"Widgets from {widgets}. Stock {UiaTests.TaskbarDa}: {stock?.ToString() ?? "absent"}");
        Assert.Throws<UnauthorizedAccessException>(() => registry.Write(UiaTests.TaskbarDa, new DwordData(0)));
        registry.Delete(UiaTests.TaskbarDa);
        try
        {
            var off = WriteFile("\"taskbar\": { \"widgets\": false }");
            Assert.Equal(ExitCodes.Incomplete, Run("apply", off));
            Assert.Contains("Add --allow-uia", lastStderr, StringComparison.Ordinal);
            RoundTrip(off, flag: "--allow-uia");
            Assert.Null(registry.Read(UiaTests.TaskbarDa));

            Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", off));
            Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
            RoundTrip(WriteFile("\"taskbar\": { \"widgets\": true }"), flag: "--allow-uia");
            Assert.Equal(new DwordData(0), registry.Read(UiaTests.TaskbarDa));
        }
        finally
        {
            registry.Delete(UiaTests.TaskbarDa);
        }
    }

    /// <summary>
    /// Unpins and pins Edge, a desktop app, through Explorer: once unpinned, only its shortcut offers to pin it again. Then
    /// Calculator, a packaged app, which a stand-in replaces where it is missing, as in Windows Sandbox: Explorer unpins it,
    /// and true pins it directly, without --allow-uia. Explorer's classic menu needs a screen that no other program covers.
    /// </summary>
    [DisposableFact]
    [Trait("Needs", "Screen")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Start_pins()
    {
        RefuseUnlessDisposable();
        using var windows = new WindowLog(output);
        var menus = new AppMenus(ContextMenu.VerbsOf, WindowsStartMenu.IsInstalled);
        menus.StopKeeping();
        var start = new WindowsStartMenu(menus);
        UiAutomation.WaitUntil(start.IsAnswering, TimeSpan.FromSeconds(60), "Start is not answering");
        using var calculator = StandInPackage.Calculator(Path.Combine(folder, "calculator"));
        Assert.True(WindowsStartMenu.IsInstalled(StartPinsTests.Edge));
        Assert.True(WindowsStartMenu.IsInstalled(StartPinsTests.Calculator));
        Assert.False(WindowsStartMenu.IsInstalled("NoSuchApp"));
        Assert.False(WindowsStartMenu.IsInstalled("NoSuchApp_8wekyb3d8bbwe!App"));
        output.WriteLine($"Calculator from {calculator}. Edge offers {start.Offer(StartPinsTests.Edge)}, Calculator {start.Offer(StartPinsTests.Calculator)}.");

        if (Pinned(StartPinsTests.Edge))
        {
            Assert.Equal(ExitCodes.Incomplete, Run("apply", Pins("microsoftEdge", false)));
            Assert.Contains("Add --allow-uia", lastStderr, StringComparison.Ordinal);
        }
        PinRoundTrips("microsoftEdge", StartPinsTests.Edge);

        PinRoundTrips("calculator", StartPinsTests.Calculator);
        Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", Pins("calculator", false)));
        Assert.Equal(ExitCodes.Success, Run("apply", Pins("calculator", true)));
        Assert.True(Pinned(StartPinsTests.Calculator));
        Assert.Equal(ExitCodes.Success, Run("forget", "--all"));

        bool Pinned(string app) => start.Offer(app) == PinOffer.Unpin;

        string Pins(string key, bool pinned) => WriteFile($"\"start\": {{ \"pins\": {{ \"{key}\": {(pinned ? "true" : "false")} }} }}");

        // Round trips to the other value, then from it, so that both values are applied and restored.
        void PinRoundTrips(string key, string app)
        {
            var pinned = Pinned(app);
            var other = Pins(key, !pinned);
            RoundTrip(other, flag: "--allow-uia");
            Assert.Equal(pinned, Pinned(app));
            Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", other));
            Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
            RoundTrip(Pins(key, pinned), flag: "--allow-uia");
            Assert.Equal(!pinned, Pinned(app));
        }
    }

    /// <summary>
    /// Explorer can ignore a request to open a window, as it once did on CI. Here Windows starts another program in place of the
    /// first explorer.exe, which stands in for that.
    /// </summary>
    [DisposableFact]
    [Trait("Needs", "Screen")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Start_pin_when_Explorer_ignores_the_first_request()
    {
        RefuseUnlessDisposable();
        using var windows = new WindowLog(output);
        const string Options = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\explorer.exe";
        var menus = new AppMenus(ContextMenu.VerbsOf, WindowsStartMenu.IsInstalled);
        menus.StopKeeping();
        var start = new WindowsStartMenu(menus);
        UiAutomation.WaitUntil(start.IsAnswering, TimeSpan.FromSeconds(60), "Start is not answering");
        var pinned = start.Offer(StartPinsTests.Edge) == PinOffer.Unpin;
        var file = WriteFile($"\"start\": {{ \"pins\": {{ \"microsoftEdge\": {(pinned ? "false" : "true")} }} }}");
        var ignored = Path.Combine(folder, "ignored.txt");

        using (var options = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(Options))
            options.SetValue("Debugger", $"cmd.exe /d /c echo.>{ignored}&rem");
        using var stopIgnoring = new Timer(
            _ =>
            {
                if (File.Exists(ignored))
                    Microsoft.Win32.Registry.LocalMachine.DeleteSubKey(Options, throwOnMissingSubKey: false);
            },
            null, TimeSpan.Zero, TimeSpan.FromMilliseconds(100));
        try
        {
            Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", file));
        }
        finally
        {
            Microsoft.Win32.Registry.LocalMachine.DeleteSubKey(Options, throwOnMissingSubKey: false);
        }
        Assert.True(File.Exists(ignored));
        Assert.Equal(!pinned, start.Offer(StartPinsTests.Edge) == PinOffer.Unpin);
        Assert.Equal(ExitCodes.Success, Run("restore", "--allow-uia"));
        Assert.Equal(pinned, start.Offer(StartPinsTests.Edge) == PinOffer.Unpin);
    }

    /// <summary>
    /// Explorer can select another app beside the one settle selected, as it did on CI, and its menu is then for both. Here the
    /// test selects Edge beside Calculator, either before the menu opens or once it is open, when only a new window helps. settle
    /// must still unpin Calculator, and only it.
    /// </summary>
    [DisposableTheory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Needs", "Screen")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Start_pin_when_Explorer_selects_another_app_too(bool menuIsOpen)
    {
        RefuseUnlessDisposable();
        using var windows = new WindowLog(output);
        var menus = new AppMenus(ContextMenu.VerbsOf, WindowsStartMenu.IsInstalled);
        menus.StopKeeping();
        var start = new WindowsStartMenu(menus);
        UiAutomation.WaitUntil(start.IsAnswering, TimeSpan.FromSeconds(60), "Start is not answering");
        using var calculator = StandInPackage.Calculator(Path.Combine(folder, "calculator"));
        Assert.Equal(ExitCodes.Success, Run("apply", File(true)));
        Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
        var edge = start.Offer(StartPinsTests.Edge);

        using var stop = new CancellationTokenSource();
        var before = new UiAutomation().WindowHandles("CabinetWClass");
        var selecting = Task.Run(() => SelectToo(StartPinsTests.Calculator, StartPinsTests.Edge, menuIsOpen, before, stop.Token));
        int exitCode;
        try
        {
            exitCode = Run("apply", "--allow-uia", File(false));
        }
        finally
        {
            stop.Cancel();
        }
        Assert.True(selecting.Result, "The test did not select Edge too.");
        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotEqual(PinOffer.Unpin, start.Offer(StartPinsTests.Calculator));
        Assert.Equal(edge, start.Offer(StartPinsTests.Edge));
        Assert.Equal(ExitCodes.Success, Run("restore"));
        Assert.Equal(PinOffer.Unpin, start.Offer(StartPinsTests.Calculator));

        string File(bool pinned) => WriteFile($"\"start\": {{ \"pins\": {{ \"calculator\": {(pinned ? "true" : "false")} }} }}");
    }

    /// <summary>
    /// Selects another app beside the one settle selected in a new Explorer window: once, when the menu is open, or again each
    /// time settle selects only its own, until the menu opens or a few seconds have passed.
    /// </summary>
    /// <param name="before">The Explorer windows that were already open.</param>
    /// <returns>Whether it did.</returns>
    [SupportedOSPlatform("windows10.0.22000")]
    static bool SelectToo(string selected, string other, bool menuIsOpen, HashSet<nint> before, CancellationToken stop)
    {
        Stopwatch? since = null;
        while (!stop.IsCancellationRequested && !(since?.Elapsed > TimeSpan.FromSeconds(5)))
        {
            try
            {
                var open = PInvoke.IsWindowVisible(PInvoke.FindWindowEx(HWND.Null, HWND.Null, "#32768", null));
                if (open && since is not null)
                    break;
                if (open == menuIsOpen && ExplorerMenu.NewWindow(before) is { } window
                    && ExplorerMenu.IsOnlySelection(window.View, $@"{ContextMenu.AppsFolder}\{selected}"))
                {
                    const uint AddToSelection = 0x1;
                    ExplorerMenu.Select(window.View, $@"{ContextMenu.AppsFolder}\{other}", AddToSelection);
                    since ??= Stopwatch.StartNew();
                }
            }
            catch (Exception e) when (e is UiException || UiAutomation.IsUiError(e))
            {
                // A new window has no folder yet, and one that is closing stops answering.
            }
            Thread.Sleep(5);
        }
        return since is not null;
    }

    /// <summary>
    /// Deletes each installed browser's shortcut from the account's own desktop, or the shared one, and copies it back from
    /// Start. The other desktop, and every other file on the same one, stay as they are. Where a browser was copied
    /// into place without an installer, as Chrome is in Windows Sandbox, Start has nothing to copy, and settle says so.
    /// </summary>
    [DisposableTheory]
    [InlineData("windows-user")]
    [InlineData("windows-machine")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Desktop_shortcuts(string fileType)
    {
        RefuseUnlessDisposable();
        var shortcuts = new WindowsShortcuts();
        var owner = fileType == "windows-machine" ? DesktopOwner.EveryAccount : DesktopOwner.ThisAccount;
        var state = $"{fileType}.state.json";
        var context = new SettingContext(Env);
        foreach (var setting in fileType == "windows-machine" ? SharedDesktopShortcuts.Settings : DesktopShortcuts.Settings)
        {
            var id = setting.Key.Split('.')[1];
            if (!setting.IsPresent(context))
            {
                Assert.NotEqual("microsoftEdge", id);
                output.WriteLine($"{id} is not installed.");
                Assert.Equal(ExitCodes.Success, Run("check", File(id, false)));
                continue;
            }
            var shown = Shown(setting);
            if (!shown && id == "googleChrome" && !shortcuts.InStart(owner).Any(s => s.AppUserModelId == "Chrome"))
            {
                Assert.Equal(ExitCodes.Incomplete, Run("apply", File(id, true)));
                Assert.Contains("Start has no shortcut to copy", lastStderr, StringComparison.Ordinal);
                continue;
            }
            var (own, shared) = Desktops();
            output.WriteLine($"{id}: {(shown ? "shown" : "not shown")}. Own desktop: {string.Join(", ", own)}. Shared: {string.Join(", ", shared)}.");

            RoundTrip(File(id, !shown), state);
            Assert.Equal(shown, Shown(setting));
            Assert.Equal(ExitCodes.Success, Run("apply", File(id, !shown)));
            Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
            RoundTrip(File(id, shown), state);
            Assert.Equal(!shown, Shown(setting));
            Assert.Equal(ExitCodes.Success, Run("apply", File(id, shown)));
            Assert.Equal(ExitCodes.Success, Run("forget", "--all"));

            Assert.Equal(own, Desktops().Own);
            Assert.Equal(shared, Desktops().Shared);
        }

        bool Shown(Setting setting) => setting.Read(context).Effective == BoolValue.True;

        string File(string key, bool on) => WriteFile($"\"desktopShortcuts\": {{ \"{key}\": {(on ? "true" : "false")} }}", fileType);

        (string[] Own, string[] Shared) Desktops() =>
            (Names(shortcuts.Desktop(DesktopOwner.ThisAccount)), Names(shortcuts.Desktop(DesktopOwner.EveryAccount)));

        static string[] Names(string folder) => [.. Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Unpins Edge, a desktop app, and Microsoft Store, a packaged one, directly, and pins them through Explorer. A stand-in
    /// replaces the Store where it is missing, as in Windows Sandbox. The taskbar's own list of pins proves each change.
    /// Explorer's classic menu needs a screen that no other program covers.
    /// </summary>
    [DisposableFact]
    [Trait("Needs", "Screen")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Taskbar_pins()
    {
        RefuseUnlessDisposable();
        using var windows = new WindowLog(output);
        using var store = StandInPackage.MicrosoftStore(Path.Combine(folder, "store"));
        output.WriteLine($"Microsoft Store from {store}. Pinned: Edge {Pinned(TaskbarPinsTests.Edge)}, Store {Pinned(TaskbarPinsTests.Store)}.");

        foreach (var (key, app) in new[] { ("microsoftEdge", TaskbarPinsTests.Edge), ("microsoftStore", TaskbarPinsTests.Store) })
        {
            // Pinned first, so that both values are applied and restored whatever the stock value is.
            if (!Pinned(app))
            {
                Assert.Equal(ExitCodes.Incomplete, Run("apply", Pins(key, true)));
                Assert.Contains("Add --allow-uia", lastStderr, StringComparison.Ordinal);
                Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", Pins(key, true)));
                Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
                Assert.True(Pinned(app));
            }
            RoundTrip(Pins(key, false), flag: "--allow-uia");
            Assert.True(Pinned(app));

            Assert.Equal(ExitCodes.Success, Run("apply", Pins(key, false))); // without the flag
            Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
            Assert.False(Pinned(app));
            RoundTrip(Pins(key, true), flag: "--allow-uia");
            Assert.False(Pinned(app));
        }

        // Every file has the same path, so each is written just before it is used.
        string Pins(string key, bool pinned) => WriteFile($"\"taskbar\": {{ \"pins\": {{ \"{key}\": {(pinned ? "true" : "false")} }} }}");

        // Explorer stores the list as shell items, which name each app by its ID.
        bool Pinned(string app) =>
            registry.Read(new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband", "Favorites")) is BinaryData list
            && list.Value.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes(app)) >= 0;
    }

    /// <summary>
    /// Makes Start show a placeholder pin, as Windows does for a promoted app that is not installed: a stand-in app is pinned,
    /// then uninstalled, and Start's layout from before the uninstall comes back with a collection that names the app. false
    /// hides the pin, and restore cannot bring it back. Windows Server's Start shows no placeholders, so there only the collection
    /// goes.
    /// </summary>
    [DisposableFact]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Ads_start_pins()
    {
        RefuseUnlessDisposable();
        var off = WriteFile("\"ads\": { \"startPins\": false }");
        if (!Env.PackageInstalled(StartHostPackage))
        {
            Assert.Equal(ExitCodes.Success, Run("apply", off));
            return;
        }
        var app = $"{StandInPackage.PromotedFamily}!App";
        var tile = $"tile-P~{app}";
        var collection = registry.SubKeyNames(RegistryRoot.CurrentUser, PlaceholderCollection.Cache)
            .Where(k => k.EndsWith("$$windows.data.placeholdertilecollection", StringComparison.OrdinalIgnoreCase))
            .Select(k => new RegistryValueName(RegistryRoot.CurrentUser, $@"{PlaceholderCollection.Cache}\{k}\Current", "Data"))
            .DefaultIfEmpty(PlaceholderCollection.Data())
            .First();
        var stock = registry.Read(collection);
        var layout = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Packages\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\LocalState\start2.bin");
        var pinnedLayout = Path.Combine(folder, "start2.bin");
        output.WriteLine($"Stock {collection}: {stock?.ToString() ?? "absent"}. Tiles: {string.Join(", ", StartTiles())}");
        using (StandInPackage.Promoted(Path.Combine(folder, "promoted")))
        {
            var requested = DateTime.UtcNow;
            Assert.True(StartScreen.RequestAdd(app));
            WaitUntil(() => StartTiles().Contains(tile), "Start pins the stand-in");
            WaitUntil(() => File.GetLastWriteTimeUtc(layout) > requested, "Start saves its layout with the stand-in");
            Thread.Sleep(TimeSpan.FromSeconds(1)); // in case it is still writing
            File.Copy(layout, pinnedLayout);
        }
        WaitUntil(() => !StartTiles().Contains(tile), "Start unpins the uninstalled stand-in");
        Thread.Sleep(TimeSpan.FromSeconds(3)); // for Start to save the layout without it
        try
        {
            var placeholders = PlaceholderCollection.With(app);
            RestartStartHost(() =>
            {
                File.Copy(pinnedLayout, layout, overwrite: true);
                registry.Write(collection, placeholders);
            });
            if (!IsServer)
                WaitUntil(() => StartTiles().Contains(tile), "Start shows the placeholder", WhatStartHas);

            // This wait failed once on CI, with nothing to tell whether Windows had replaced what Start's host reads. A layout
            // replaced a few seconds after the host started means that Start read it and dropped the pin.
            string WhatStartHas()
            {
                var list = registry.Read(collection);
                return $"""
                    Layout: {Describe(() => File.ReadAllBytes(layout).AsSpan().SequenceEqual(File.ReadAllBytes(pinnedLayout))
                        ? "as the test wrote it"
                        : $"replaced at {File.GetLastWriteTimeUtc(layout):HH:mm:ss.fff}")}
                    List: {(placeholders.Equals(list) ? "as the test wrote it" : $"now {list?.ToString() ?? "absent"}")}
                    Start's host: {Describe(() => string.Join(", ", Process.GetProcessesByName("StartMenuExperienceHost")
                        .Select(p => $"started at {p.StartTime.ToUniversalTime():HH:mm:ss.fff}").DefaultIfEmpty("not running")))}
                    Now: {DateTime.UtcNow:HH:mm:ss.fff}
                    Tiles: {string.Join(", ", StartTiles())}
                    """;
            }

            Assert.Equal(ExitCodes.Incomplete, Run("check", off));
            Assert.Equal(ExitCodes.Success, Run("apply", off));
            WaitUntil(() => StartTiles() is var tiles && tiles.Contains(SettingsTile) && !tiles.Contains(tile), "Start hides the placeholder");
            var left = registry.Read(collection);
            Assert.True(left is null || PlaceholderCollection.IsEmpty(left), $"{collection} holds {left}");
            Assert.Equal(ExitCodes.Success, Run("check", off));
            Assert.Equal(ExitCodes.Success, Run("apply", "-v", off));
            Assert.Equal("", lastStdout);

            Assert.Equal(ExitCodes.Incomplete, Run("restore"));
            Assert.Contains("only Windows can bring back Start's pins", lastStderr, StringComparison.Ordinal);
            Assert.DoesNotContain(tile, StartTiles());
            Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
        }
        finally
        {
            if (stock is null)
                registry.Delete(collection);
            else
                registry.Write(collection, stock);
        }
    }

    /// <summary>
    /// Against the real Start, whose view button names the view it shows, also while Start is closed. One change and its restore,
    /// because Explorer starts Start's host again only five times, which other tests need too.
    /// </summary>
    [DisposableFact]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Start_all_apps_view()
    {
        RefuseUnlessDisposable();
        var list = WriteFile("\"start\": { \"allAppsView\": \"list\" }");
        if (!registry.KeyExists(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_LayoutOptions_All"))
        {
            Assert.Equal(ExitCodes.Incomplete, Run("apply", list));
            Assert.Contains("this PC does not have the feature", lastStderr, StringComparison.Ordinal);
            return;
        }
        var view = new RegistryValueName(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", "AllAppsViewMode");
        var stock = registry.Read(view);
        WaitUntil(() => StartView().Length > 0, "Start has its view button");
        output.WriteLine($"Stock {view}: {stock?.ToString() ?? "absent"}. Start: {StartView()}");
        try
        {
            Assert.EndsWith("Category", StartView(), StringComparison.Ordinal);
            Assert.Equal(ExitCodes.Success, Run("check", WriteFile("\"start\": { \"allAppsView\": \"category\" }")));

            list = WriteFile("\"start\": { \"allAppsView\": \"list\" }");
            Assert.Equal(ExitCodes.Incomplete, Run("check", list));
            Assert.Equal(ExitCodes.Success, Run("apply", list));
            WaitUntil(() => StartView().EndsWith("List", StringComparison.Ordinal), "Start shows the list");
            Assert.Equal(ExitCodes.Success, Run("check", list));
            Assert.Equal(ExitCodes.Success, Run("apply", "-v", list));
            Assert.Equal("", lastStdout);

            Assert.Equal(ExitCodes.Success, Run("restore"));
            Assert.Equal(stock, registry.Read(view));
            WaitUntil(() => StartView().EndsWith("Category", StringComparison.Ordinal), "Start shows categories again");
        }
        finally
        {
            if (stock is null)
                registry.Delete(view);
            else
                registry.Write(view, stock);
        }
    }

    /// <summary>The name of the button that chooses Start's view, which ends in the view, or empty while Start's host restarts.</summary>
    [SupportedOSPlatform("windows10.0.22000")]
    static string StartView()
    {
        nint window = global::Windows.Win32.PInvoke.FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", "Start");
        if (window == 0)
            return "";
        try
        {
            var ui = new UiAutomation();
            return ui.FindAll(ui.Window(window), global::Windows.Win32.UI.Accessibility.UIA_CONTROLTYPE_ID.UIA_ButtonControlTypeId)
                .Where(b => UiAutomation.AutomationId(b) == "ViewSelectionButton")
                .Select(UiAutomation.Name)
                .FirstOrDefault("");
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return ""; // the window closed
        }
    }

    const string StartHostPackage = "Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy";
    const string SettingsTile = $"tile-P~{FakeStartMenu.Settings}";

    /// <summary>
    /// The IDs of Start's pins, from its window, which UI Automation shows even while Start is closed, or none while Start's host
    /// restarts.
    /// </summary>
    [SupportedOSPlatform("windows10.0.22000")]
    static List<string> StartTiles()
    {
        nint window = global::Windows.Win32.PInvoke.FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", "Start");
        if (window == 0)
            return [];
        try
        {
            var ui = new UiAutomation();
            return [.. ui.FindAll(ui.Window(window), global::Windows.Win32.UI.Accessibility.UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId)
                .Select(UiAutomation.AutomationId)
                .Where(id => id.StartsWith("tile-", StringComparison.Ordinal))];
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return []; // the window closed
        }
    }

    /// <summary>
    /// Changes what Start's host reads when it starts, then ends it, and waits until Explorer has started it again and Start shows
    /// Settings. The host writes its layout only when the layout changes, and Explorer starts it again within seconds, so the change
    /// comes first.
    /// </summary>
    [SupportedOSPlatform("windows10.0.22000")]
    static void RestartStartHost(Action change)
    {
        change();
        foreach (var host in Process.GetProcessesByName("StartMenuExperienceHost"))
        {
            using (host)
            {
                host.Kill();
                host.WaitForExit();
            }
        }
        WaitUntil(() => StartTiles().Contains(SettingsTile), "Start's host starts again");
    }

    static readonly string[] SystemHives = [".DEFAULT", "S-1-5-19", "S-1-5-20"];

    /// <summary>
    /// Each background and its ads, from every background. Windows Sandbox greys the choice out, because Windows there is not
    /// activated, but its Settings reads and writes the same values.
    /// </summary>
    [DisposableFact]
    public void Lock_screen()
    {
        RefuseUnlessDisposable();
        var sid = Session.UserSid();
        RegistryValueName[] values =
        [
            LockScreenTests.Rotating, LockScreenTests.Slideshow, LockScreenTests.Overlay, LockScreenTests.OverlayContent,
            LockScreenTests.Copy(sid, "RotatingLockScreenEnabled"), LockScreenTests.Copy(sid, "RotatingLockScreenOverlayEnabled"),
            LockScreenTests.AutoLock, LockScreenTests.LockDelay, LockScreenTests.FoldersSet,
        ];
        var stock = values.Select(registry.Read).ToList();
        output.WriteLine($"Stock: {string.Join("; ", values.Zip(stock, (n, d) => $"{n.Name} {d?.ToString() ?? "absent"}"))}");
        try
        {
            registry.Write(LockScreenTests.FoldersSet, new DwordData(1));
            (string Name, uint Rotating, uint Slideshow)[] backgrounds = [("spotlight", 1, 0), ("picture", 0, 0), ("slideshow", 0, 1)];
            foreach (var from in backgrounds)
            {
                foreach (var to in backgrounds.Where(b => b != from))
                {
                    registry.Write(LockScreenTests.Rotating, new DwordData(from.Rotating));
                    registry.Write(LockScreenTests.Slideshow, new DwordData(from.Slideshow));
                    RoundTrip(WriteFile($"\"lockScreen\": {{ \"background\": \"{to.Name}\" }}"));
                    Assert.Equal(new DwordData(from.Rotating), registry.Read(LockScreenTests.Rotating));
                    Assert.Equal(new DwordData(from.Slideshow), registry.Read(LockScreenTests.Slideshow));
                    Assert.Equal(new DwordData(from.Rotating), registry.Read(values[4]));
                }
            }
            foreach (var on in (uint[])[1, 0])
            {
                registry.Write(LockScreenTests.Overlay, new DwordData(on));
                registry.Write(LockScreenTests.OverlayContent, new DwordData(on));
                RoundTrip(WriteFile($"\"ads\": {{ \"lockScreen\": {(on == 1 ? "false" : "true")} }}"));
                Assert.Equal(new DwordData(on), registry.Read(LockScreenTests.Overlay));
                Assert.Equal(new DwordData(on), registry.Read(values[5]));
            }
        }
        finally
        {
            foreach (var (name, d) in values.Zip(stock))
            {
                if (d is null)
                    registry.Delete(name);
                else
                    registry.Write(name, d);
            }
        }
    }

    /// <summary>
    /// Each desktop background from every other one. The picture is the user's last one, so it survives Windows spotlight and a
    /// color. Where Windows does not have Windows spotlight for the desktop, the test leaves it out.
    /// </summary>
    [DisposableFact]
    public void Desktop_background()
    {
        RefuseUnlessDisposable();
        const string Mine = @"C:\Windows\Web\Wallpaper\Windows\img0.jpg";
        var desktop = AppEnvironment.Real().Desktop;
        RegistryValueName[] values = [DesktopTests.Enabled, DesktopTests.Type, DesktopTests.WallPaper, DesktopTests.History(0)];
        output.WriteLine($"Stock: {desktop.Shown()}; {string.Join("; ", values.Select(n => $"{n.Name} {registry.Read(n)?.ToString() ?? "absent"}"))}");
        var wasSpotlight = registry.Read(DesktopTests.Enabled) is DwordData { Value: 1 };
        string[] backgrounds = File.Exists(desktop.SpotlightPicture) ? ["spotlight", "picture", "solidColor"] : ["picture", "solidColor"];
        string FileFor(string background) => WriteFile($"\"desktop\": {{ \"background\": \"{background}\" }}");
        void Show(string background)
        {
            registry.Write(DesktopTests.Enabled, new DwordData(0));
            desktop.ShowPicture(Mine);
            if (background == "solidColor")
                desktop.ShowColor();
            if (background != "spotlight")
                return;
            registry.Write(DesktopTests.Enabled, new DwordData(1));
            desktop.ShowPicture(desktop.SpotlightPicture);
        }
        void AssertShows(string background)
        {
            Assert.Equal(background == "solidColor" ? ShownBackground.Color : ShownBackground.Picture, desktop.Shown());
            Assert.Equal(new DwordData(background == "spotlight" ? 1u : 0u), registry.Read(DesktopTests.Enabled));
            var file = background switch { "spotlight" => desktop.SpotlightPicture, "picture" => Mine, _ => "" };
            Assert.Equal(file, Assert.IsType<StringData>(registry.Read(DesktopTests.WallPaper)).Value, ignoreCase: true);
        }
        try
        {
            foreach (var from in backgrounds)
            {
                foreach (var to in backgrounds.Where(b => b != from))
                {
                    output.WriteLine($"{from} -> {to}");
                    Show(from);
                    AssertShows(from);
                    Assert.Equal(ExitCodes.Success, Run("check", FileFor(from)));
                    Assert.Equal(ExitCodes.Success, Run("apply", FileFor(to)));
                    AssertShows(to);
                    Assert.Equal(ExitCodes.Success, Run("restore"));
                    AssertShows(from);
                    RoundTrip(FileFor(to));
                }
            }
        }
        finally
        {
            Show(wasSpotlight ? "spotlight" : "picture");
        }
    }

    /// <summary>
    /// The switches that settle can only turn in Settings. Windows Sandbox greys the first out, because Windows there is not
    /// activated, and does not have the second's page, so there settle must say so and change nothing. Elsewhere, where Settings
    /// has the switch, it goes both ways. Windows Server's own choice for the second is off, which Settings stores when it first
    /// shows the switch; settle takes an absent value for on, as in Windows 11, so there the first try finds the switch off already.
    /// </summary>
    [DisposableTheory]
    [InlineData("lockScreen.backgroundOnSignInScreen", "greyed out")]
    [InlineData("appPermissions.unpairedDevices", "did not show the toggle")]
    public void Settings_toggle(string key, string sandboxSays)
    {
        RefuseUnlessDisposable();
        var location = key.StartsWith("lockScreen", StringComparison.Ordinal) ? SettingsToggleTests.Hidden(Session.UserSid()) : SettingsToggleTests.Consent;
        var stock = registry.Read(location);
        output.WriteLine($"Stock {location.Name}: {stock?.ToString() ?? "absent"}");
        if (IsServer && location == SettingsToggleTests.Consent && stock is null)
        {
            Assert.Equal(ExitCodes.Incomplete, Run("apply", "--allow-uia", File(false)));
            Assert.Contains("does not match the stored value", lastStderr, StringComparison.Ordinal);
            stock = registry.Read(location);
            Assert.Equal(new StringData("Deny"), stock);
            Assert.Equal(ExitCodes.Success, Run("forget", "--all")); // the original it saved, on
        }
        string File(bool value) => WriteFile(RegistrySettingTests.Json(key, value ? "true" : "false"));
        var on = Run("check", File(true)) == ExitCodes.Success;
        var exitCode = Run("apply", "--allow-uia", File(!on));
        output.WriteLine(lastStderr);
        if (Environment.UserName == "WDAGUtilityAccount" || exitCode != ExitCodes.Success)
        {
            Assert.Equal(ExitCodes.Incomplete, exitCode);
            Assert.Matches($"{(Environment.UserName == "WDAGUtilityAccount" ? sandboxSays : "greyed out|did not show the toggle")}", lastStderr);
            Assert.Contains("Do it by hand", lastStderr, StringComparison.Ordinal);
            Assert.Equal(stock, registry.Read(location));
            return;
        }
        Assert.Equal(ExitCodes.Success, Run("restore", "--allow-uia"));
        Assert.Equal(ExitCodes.Success, Run("check", File(on)));
    }

    [DisposableFact]
    public void System_accounts_regional_format_from_its_stock_values()
    {
        RefuseUnlessDisposable();
        SystemRegionalFormatRoundTrip();
    }

    [DisposableFact]
    public void System_accounts_regional_format_from_stored_values()
    {
        RefuseUnlessDisposable();
        FromSystemValues(("sShortDate", "d.M.yyyy"), ("iDate", "1"), ("sDate", "."), ("sLongDate", "dddd d"), ("sShortTime", "h:mm tt"),
            ("sTimeFormat", "tt h:mm:ss"), ("iTime", "0"), ("iTLZero", "0"), ("iTimePrefix", "1"), ("sTime", ":"));
    }

    [DisposableFact]
    public void System_accounts_regional_format_from_absent_values()
    {
        RefuseUnlessDisposable();
        FromSystemValues(("LocaleName", "de-DE"));
    }

    /// <summary>Round-trips with only these values in every system account, then puts back the stock ones.</summary>
    void FromSystemValues(params (string Name, string Value)[] values)
    {
        var stock = SystemHives.ToDictionary(h => h, h => InternationalValues(Microsoft.Win32.Registry.Users, h + @"\"));
        try
        {
            foreach (var hive in SystemHives)
                Replace(hive, values);
            SystemRegionalFormatRoundTrip();
        }
        finally
        {
            foreach (var hive in SystemHives)
                Replace(hive, stock[hive].Select(v => (v.Key, v.Value)));
        }

        static void Replace(string hive, IEnumerable<(string Name, string Value)> values)
        {
            using var key = Microsoft.Win32.Registry.Users.OpenSubKey($@"{hive}\{International}", writable: true)!;
            foreach (var name in key.GetValueNames())
                key.DeleteValue(name);
            foreach (var (name, value) in values)
                key.SetValue(name, value);
        }
    }

    void SystemRegionalFormatRoundTrip()
    {
        var own = InternationalValues();
        var before = SystemHives.Select(h => InternationalValues(Microsoft.Win32.Registry.Users, h + @"\")).ToList();
        foreach (var (hive, values) in SystemHives.Zip(before))
            output.WriteLine($"Before, {hive}: {string.Join("; ", values.Select(v => $"{v.Key}={v.Value}"))}");
        RoundTrip(WriteFile("\"systemAccounts\": { " + RegionalFormatJson + " }", "windows-machine"), "windows-machine.state.json");
        Assert.Equal(before, SystemHives.Select(h => InternationalValues(Microsoft.Win32.Registry.Users, h + @"\")));
        Assert.Equal(own, InternationalValues());
    }

    const string Toggle = @"Keyboard Layout\Toggle";
    static readonly string[] ToggleValues = ["Language Hotkey", "Hotkey", "Layout Hotkey"];
    const string BothHotkeysOff = "\"inputLanguageHotkeys\": { \"switchInputLanguage\": false, \"switchKeyboardLayout\": false }";

    /// <summary>The account's Toggle values, by name, with null for absent ones, or null if the key does not exist.</summary>
    static Dictionary<string, string?>? ToggleState(string key)
    {
        using var toggle = Microsoft.Win32.Registry.Users.OpenSubKey(key);
        return toggle is null ? null : ToggleValues.ToDictionary(n => n, n => (string?)toggle.GetValue(n));
    }

    /// <summary>Puts back what <see cref="ToggleState"/> read, removing a key that did not exist.</summary>
    static void PutToggleState(string key, Dictionary<string, string?>? state)
    {
        if (state is null)
        {
            Microsoft.Win32.Registry.Users.DeleteSubKey(key, throwOnMissingSubKey: false);
            return;
        }
        using var toggle = Microsoft.Win32.Registry.Users.CreateSubKey(key);
        foreach (var (name, value) in state)
        {
            if (value is null)
                toggle.DeleteValue(name, throwOnMissingValue: false);
            else
                toggle.SetValue(name, value);
        }
    }

    static string OwnToggle => $@"{System.Security.Principal.WindowsIdentity.GetCurrent().User}\{Toggle}";

    /// <summary>Both hotkeys off, from the stock values and from stored ones, ending exactly where each started.</summary>
    [DisposableFact]
    public void Input_language_hotkeys()
    {
        RefuseUnlessDisposable();
        var stock = ToggleState(OwnToggle);
        output.WriteLine($"Stock: {(stock is null ? "no key" : string.Join("; ", stock.Select(v => $"{v.Key}={v.Value ?? "absent"}")))}");
        try
        {
            foreach (var start in (Dictionary<string, string?>[])[
                new() { ["Language Hotkey"] = null, ["Hotkey"] = null, ["Layout Hotkey"] = null },
                new() { ["Language Hotkey"] = "2", ["Hotkey"] = "2", ["Layout Hotkey"] = "1" },
                new() { ["Language Hotkey"] = null, ["Hotkey"] = "4", ["Layout Hotkey"] = null }])
            {
                PutToggleState(OwnToggle, start);
                RoundTrip(WriteFile(BothHotkeysOff));
                Assert.Equal(start, ToggleState(OwnToggle));
            }
        }
        finally
        {
            PutToggleState(OwnToggle, stock);
        }
    }

    /// <summary>Changing the language's hotkey alone keeps the layout's, which Windows derives while it is absent.</summary>
    [DisposableFact]
    public void Input_language_hotkey_alone()
    {
        RefuseUnlessDisposable();
        var stock = ToggleState(OwnToggle);
        try
        {
            PutToggleState(OwnToggle, new() { ["Language Hotkey"] = null, ["Hotkey"] = null, ["Layout Hotkey"] = null });
            var layout = WriteFile("\"inputLanguageHotkeys\": { \"switchKeyboardLayout\": \"ctrlShift\" }");
            Assert.Equal(ExitCodes.Success, Run("check", layout));
            RoundTrip(WriteFile("\"inputLanguageHotkeys\": { \"switchInputLanguage\": \"graveAccent\" }"));
            Assert.Equal(ExitCodes.Success, Run("check", WriteFile("\"inputLanguageHotkeys\": { \"switchKeyboardLayout\": \"ctrlShift\" }")));
            Assert.Equal(new Dictionary<string, string?> { ["Language Hotkey"] = null, ["Hotkey"] = null, ["Layout Hotkey"] = "2" }, ToggleState(OwnToggle));
        }
        finally
        {
            PutToggleState(OwnToggle, stock);
        }
    }

    [DisposableFact]
    public void System_accounts_input_language_hotkeys()
    {
        RefuseUnlessDisposable();
        var stock = SystemHives.Select(h => ToggleState($@"{h}\{Toggle}")).ToList();
        foreach (var (hive, state) in SystemHives.Zip(stock))
            output.WriteLine($"Stock, {hive}: {(state is null ? "no key" : string.Join("; ", state.Select(v => $"{v.Key}={v.Value ?? "absent"}")))}");
        var own = ToggleState(OwnToggle);
        try
        {
            RoundTrip(WriteFile($"\"systemAccounts\": {{ {BothHotkeysOff} }}", "windows-machine"), "windows-machine.state.json");
            // Restore leaves a key it created, which holds what a missing one does.
            foreach (var (hive, state) in SystemHives.Zip(stock))
                Assert.Equal(state ?? ToggleValues.ToDictionary(n => n, _ => (string?)null), ToggleState($@"{hive}\{Toggle}"));
            Assert.Equal(own, ToggleState(OwnToggle));
        }
        finally
        {
            foreach (var (hive, state) in SystemHives.Zip(stock))
                PutToggleState($@"{hive}\{Toggle}", state);
        }
    }

    [DisposableFact]
    public void New_user_accounts_regional_format()
    {
        RefuseUnlessDisposable();
        var hive = Path.Combine(Profiles.DefaultFolder(), "NTUSER.DAT");
        var before = DefaultProfileValues(hive);
        output.WriteLine($"Before, the Default profile: {string.Join("; ", before.Select(v => $"{v.Key}={v.Value}"))}");
        var file = WriteFile("\"newUserAccounts\": { " + RegionalFormatJson + " }", "windows-machine");
        RoundTrip(file, "windows-machine.state.json");
        Assert.Equal(before, DefaultProfileValues(hive));
        Assert.Null(Microsoft.Win32.Registry.Users.OpenSubKey(Features.WindowsMachine.DefaultProfileHive.Mount));

        // An account created after apply starts with the formats, and one created before keeps its own.
        using var existing = new LocalAccount("settle-before");
        Assert.Equal(ExitCodes.Success, Run("apply", file));
        try
        {
            using var created = new LocalAccount("settle-after");
            var formats = created.Run("[Globalization.CultureInfo]::CurrentCulture.DateTimeFormat | ForEach-Object { $_.ShortDatePattern; $_.LongDatePattern; $_.ShortTimePattern; $_.LongTimePattern }");
            output.WriteLine($"A new account's formats: {string.Join(", ", formats)}");
            Assert.Equal(["yyyy-MM-dd", "dddd, dd MMMM yyyy", "HH.mm", "HH.mm.ss"], formats);
            Assert.NotEqual("yyyy-MM-dd", existing.Run("[Globalization.CultureInfo]::CurrentCulture.DateTimeFormat.ShortDatePattern").Single());
        }
        finally
        {
            Assert.Equal(ExitCodes.Success, Run("restore"));
        }
        Assert.Equal(before, DefaultProfileValues(hive));
    }

    /// <summary>What an account's Toggle key holds, read by a program running as that account.</summary>
    const string PrintHotkeys = """
        'Language Hotkey', 'Layout Hotkey' | ForEach-Object { $_ + '=' + [Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\Keyboard Layout\Toggle', $_, $null) }
        """;

    [DisposableFact]
    public void New_user_accounts_input_language_hotkeys()
    {
        RefuseUnlessDisposable();
        var hive = Path.Combine(Profiles.DefaultFolder(), "NTUSER.DAT");
        var before = DefaultProfileValues(hive, Toggle);
        output.WriteLine($"Before, the Default profile: {string.Join("; ", before.Select(v => $"{v.Key}={v.Value}"))}");
        var own = ToggleState(OwnToggle);
        var file = WriteFile($"\"newUserAccounts\": {{ {BothHotkeysOff} }}", "windows-machine");
        RoundTrip(file, "windows-machine.state.json");
        Assert.Equal(before, DefaultProfileValues(hive, Toggle));

        // An account created after apply starts with the hotkeys, and one created before keeps its own.
        using var existing = new LocalAccount("settle-before");
        var kept = existing.Run(PrintHotkeys);
        Assert.Equal(ExitCodes.Success, Run("apply", file));
        try
        {
            using var created = new LocalAccount("settle-after");
            var hotkeys = created.Run(PrintHotkeys);
            output.WriteLine($"A new account's hotkeys: {string.Join(", ", hotkeys)}; an existing one's: {string.Join(", ", kept)}");
            Assert.Equal(["Language Hotkey=3", "Layout Hotkey=3"], hotkeys);
            Assert.NotEqual(hotkeys, kept);
            Assert.Equal(kept, existing.Run(PrintHotkeys));
        }
        finally
        {
            Assert.Equal(ExitCodes.Success, Run("restore"));
        }
        Assert.Equal(before, DefaultProfileValues(hive, Toggle));
        Assert.Equal(own, ToggleState(OwnToggle));
    }

    /// <summary>The values in one of the Default profile's keys, read from a copy of its hive, which settle must have unloaded.</summary>
    SortedDictionary<string, string> DefaultProfileValues(string hive, string path = International)
    {
        var copy = Path.Combine(folder, $"default-{Guid.NewGuid():N}.dat");
        File.Copy(hive, copy);
        using var loaded = registry.LoadHive(copy, "settle-fast-tier-copy");
        using var key = Microsoft.Win32.Registry.Users.OpenSubKey($@"settle-fast-tier-copy\{path}");
        return new(key?.GetValueNames().ToDictionary(n => n, n => $"{key.GetValue(n)}") ?? [], StringComparer.Ordinal);
    }

    /// <summary>A local account with a profile, which Windows creates from the Default profile when a program first runs as it.</summary>
    sealed class LocalAccount : IDisposable
    {
        readonly string name;
        readonly string password = $"Aa1!{Guid.NewGuid():N}"[..14]; // net user asks before taking a longer one

        public LocalAccount(string name)
        {
            this.name = name;
            Net($"user {name} {password} /add");
            Run("exit");
        }

        /// <summary>Runs a PowerShell command as the account, loading its profile, and returns its output lines.</summary>
        public string[] Run(string command)
        {
            var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", command])
            {
                UserName = name,
                PasswordInClearText = password,
                LoadUserProfile = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                WorkingDirectory = Path.GetPathRoot(Environment.SystemDirectory), // the account cannot open this one's folders
            };
            using var process = Process.Start(start)!;
            var lines = process.StandardOutput.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
            return lines;
        }

        public void Dispose()
        {
            Net($"user {name} /delete");
            using var profiles = Process.Start(new ProcessStartInfo("powershell.exe",
                ["-NoProfile", "-NonInteractive", "-Command", $"Get-CimInstance Win32_UserProfile | Where-Object LocalPath -like '*\\{name}*' | Remove-CimInstance"]))!;
            profiles.WaitForExit();
        }

        static void Net(string arguments)
        {
            using var net = Process.Start(new ProcessStartInfo("net.exe", arguments) { UseShellExecute = false })!;
            net.WaitForExit();
            Assert.Equal(0, net.ExitCode);
        }
    }

    static readonly string[] OptionalFeatureKeys =
        ["windowsPowerShellIse", "stepsRecorder", "mathRecognizer", "printManagement", "extendedThemeContent", "internetExplorerMode", "windowsMediaPlayerLegacy", "facialRecognition", "vbscript"];

    static readonly string[] WindowsFeatureKeys = ["workFoldersClient", "internetPrintingClient", "mediaFeatures", "netFramework4AdvancedServices"];

    string ComponentFile(string group, string key, bool on) =>
        WriteFile($"\"{group}\": {{ \"{key}\": {(on ? "true" : "false")} }}", "windows-machine");

    /// <summary>
    /// Every component key, against the real DISM. Windows Sandbox cannot service components at all, and Windows Server's
    /// components differ from a client's, so each gets its own explicit check; the round trips run on a client, which on CI
    /// is the Windows 11 runner.
    /// </summary>
    [DisposableFact]
    public void Components()
    {
        RefuseUnlessDisposable();
        var all = WriteFile(
            "\"optionalFeatures\": { " + string.Join(", ", OptionalFeatureKeys.Select(k => $"\"{k}\": false")) + " }, "
            + "\"windowsFeatures\": { " + string.Join(", ", WindowsFeatureKeys.Select(k => $"\"{k}\": false")) + " }",
            "windows-machine");
        if (Environment.UserName == "WDAGUtilityAccount")
        {
            Assert.Equal(ExitCodes.Error, Run("check", all));
            Assert.Contains("(0x800F0831)", lastStderr, StringComparison.Ordinal); // for what the registry does not say
            return;
        }
        var timer = Stopwatch.StartNew();
        Assert.NotEqual(ExitCodes.Error, Run("check", all)); // every key reads, on Windows Server too
        output.WriteLine($"Checking every component took {timer.Elapsed.TotalSeconds:F0} s.");

        var components = new WindowsComponents();
        try
        {
            Assert.Null(components.Feature("settle-No-Such-Feature"));
            output.WriteLine("Capabilities on this PC:");
            foreach (var (name, state) in components.Capabilities().OrderBy(c => c.Key, StringComparer.Ordinal))
                output.WriteLine($"  {name}: {state}");
            RecordsMatchDism(components);
        }
        finally
        {
            components.Close();
        }
        if (IsServer)
            return;

        // A feature: turning it off keeps its files, so restore turns it on again without a download.
        ComponentRoundTrip("windowsFeatures", "workFoldersClient");

        // Media Features and Windows Media Player Legacy are separate components: turning the first off leaves the second.
        Assert.True(IsOn("windowsFeatures", "mediaFeatures"), "windowsFeatures.mediaFeatures is not on here.");
        Assert.True(IsOn("optionalFeatures", "windowsMediaPlayerLegacy"), "optionalFeatures.windowsMediaPlayerLegacy is not on here.");
        Assert.Equal(ExitCodes.Success, Run("apply", ComponentFile("windowsFeatures", "mediaFeatures", false)));
        Assert.False(IsOn("windowsFeatures", "mediaFeatures"));
        Assert.False(ComponentRecords.IsOn(registry, ComponentKind.Feature, "MediaPlayback", parent: null));
        Assert.True(IsOn("optionalFeatures", "windowsMediaPlayerLegacy"));
        Assert.Equal(ExitCodes.Success, Run("restore"));
        Assert.True(IsOn("windowsFeatures", "mediaFeatures"));
        Assert.True(ComponentRecords.IsOn(registry, ComponentKind.Feature, "MediaPlayback", parent: null));

        // A capability: removing it deletes its files, so restore downloads it again.
        var capability = OptionalFeatureKeys.FirstOrDefault(k => IsOn("optionalFeatures", k));
        Assert.True(capability is not null, "None of the drafted capabilities is installed here, so none can be removed and added again.");
        ComponentRoundTrip("optionalFeatures", capability!);
        components = new WindowsComponents(); // the first one keeps what it read
        try
        {
            RecordsMatchDism(components);
        }
        finally
        {
            components.Close();
        }
    }

    /// <summary>
    /// Compares what the registry records about every component, not only settle's, with DISM's answer. The records are not
    /// documented, so this is what shows that a build changed them.
    /// </summary>
    void RecordsMatchDism(WindowsComponents components)
    {
        const string Features = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Notifications\OptionalFeatures";
        var compared = 0;
        var wrong = new List<string>();
        foreach (var feature in registry.SubKeyNames(RegistryRoot.LocalMachine, Features))
            Compare(ComponentKind.Feature, feature, components.Feature(feature));
        foreach (var (name, state) in components.Capabilities())
        {
            if (name.IndexOf("~~~~", StringComparison.Ordinal) is var end and > 0) // the others are for one language
                Compare(ComponentKind.Capability, name[..(end + 4)], state);
        }
        output.WriteLine($"Compared {compared} components' records with DISM.");
        Assert.Empty(wrong);
        Assert.NotEqual(0, compared);

        void Compare(ComponentKind kind, string name, ComponentState? state)
        {
            if (ComponentRecords.IsOn(registry, kind, name, parent: null) is not { } recorded)
                return;
            compared++;
            if (recorded != (state is ComponentState.Installed or ComponentState.InstallPending))
                wrong.Add($"{name} is recorded as {(recorded ? "on" : "off")}, but DISM says {state?.ToString() ?? "unknown"}");
        }
    }

    bool IsOn(string group, string key) => Run("check", ComponentFile(group, key, true)) == ExitCodes.Success;

    void ComponentRoundTrip(string group, string key)
    {
        Assert.True(IsOn(group, key), $"{group}.{key} is not on here.");
        var timer = Stopwatch.StartNew();
        RoundTrip(ComponentFile(group, key, false), "windows-machine.state.json");
        output.WriteLine($"{group}.{key} went off and back on in {timer.Elapsed.TotalSeconds:F0} s.");
        Assert.True(IsOn(group, key));
    }

    /// <summary>
    /// Defender's cloud settings, from each value a PC can start with. Windows Sandbox has Defender stopped, which shows what
    /// settle says then, and lets an administrator start it. CI's images change these values, so each start is set first. On a new
    /// CI machine Defender's service may restart to update itself, which fails or ignores writes for about a second, so this waits
    /// until it answers, and starts the round trips over if it restarts during them.
    /// </summary>
    [DisposableTheory]
    [SupportedOSPlatform("windows10.0.22000")]
    [InlineData("cloudDeliveredProtection", "MAPSReporting", "SpyNetReporting", 2, true)]
    [InlineData("automaticSampleSubmission", "SubmitSamplesConsent", "SubmitSamplesConsent", 1, false)]
    public void Defender_setting(string key, string preference, string name, int on, bool whenAbsent)
    {
        RefuseUnlessDisposable();
        var location = new RegistryValueName(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Spynet", name);
        var stock = registry.Read(location);
        output.WriteLine($"Stock {location}: {stock?.ToString() ?? "absent"}");
        var defender = new WindowsDefender();
        if (Environment.UserName == "WDAGUtilityAccount" && Process.GetProcessesByName("MsMpEng").Length == 0)
        {
            Assert.Equal(ExitCodes.Incomplete, Run("apply", Setting(!(stock is DwordData { Value: not 0 }))));
            Assert.Contains("because Microsoft Defender Antivirus did not make the change", lastStderr, StringComparison.Ordinal);
            Assert.Equal(ExitCodes.Success, Run("restore"));
            StartDefender(() =>
            {
                defender.Set(preference, 0);
                return registry.Read(location) == new DwordData(0);
            });
        }
        WaitUntil(Answers, "Defender answers");
        var service = Service();
        try
        {
            try
            {
                RoundTrips();
            }
            catch (Exception e)
            {
                WaitUntil(Answers, "Defender answers");
                if (Service() == service)
                    throw;
                output.WriteLine($"Defender's service restarted, so this starts over: {e.Message}");
                Assert.Equal(ExitCodes.Success, Run("forget", "--all"));
                RoundTrips();
            }
        }
        finally
        {
            defender.Set(preference, stock is DwordData { Value: var value } ? (byte)value : null);
        }

        string Setting(bool value) => WriteFile($"\"windowsSecurity\": {{ \"{key}\": {(value ? "true" : "false")} }}", "windows-machine");

        void RoundTrips()
        {
            foreach (var start in (byte?[])[null, (byte)on, 0])
            {
                defender.Set(preference, start);
                RegistryData? original = start is { } s ? new DwordData(s) : null;
                Assert.Equal(original, registry.Read(location));
                RoundTrip(Setting(!(start is null ? whenAbsent : start != 0)), "windows-machine.state.json");
                Assert.Equal(original, registry.Read(location));
            }
        }

        static int? Service() => Process.GetProcessesByName("MsMpEng").FirstOrDefault()?.Id;

        // Both values, because one may be there already.
        bool Answers()
        {
            try
            {
                foreach (var value in (byte[])[0, (byte)on])
                {
                    defender.Set(preference, value);
                    if (registry.Read(location) != new DwordData(value))
                        return false;
                }
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }

    /// <summary>The values of the switch, from the stock ones and from none. Windows Sandbox has no Windows Security app to show it.</summary>
    [DisposableFact]
    public void Informational_notifications()
    {
        RefuseUnlessDisposable();
        var values = InformationalNotificationsTests.Values;
        var stock = values.Select(registry.Read).ToList();
        output.WriteLine($"Stock: {string.Join("; ", values.Zip(stock, (n, d) => $"{n} {d?.ToString() ?? "absent"}"))}");
        try
        {
            foreach (var start in (uint?[])[null, 0, 1])
            {
                Put([.. values.Select(_ => start is { } s ? (RegistryData?)new DwordData(s) : null)]);
                var before = values.Select(registry.Read).ToList();
                RoundTrip(
                    WriteFile($"\"windowsSecurity\": {{ \"informationalNotifications\": {(start == 1 ? "true" : "false")} }}", "windows-machine"),
                    "windows-machine.state.json");
                Assert.Equal(before, values.Select(registry.Read));
            }
        }
        finally
        {
            Put(stock);
        }

        void Put(IReadOnlyList<RegistryData?> data)
        {
            foreach (var (name, d) in values.Zip(data))
            {
                if (d is null)
                    registry.Delete(name);
                else
                    registry.Write(name, d);
            }
        }
    }

    /// <summary>The switch's text, from the stock value and from each state the switch leaves.</summary>
    [DisposableFact]
    public void SmartScreen_for_apps_and_files()
    {
        RefuseUnlessDisposable();
        var name = CheckAppsAndFilesTests.Stored;
        var stock = registry.Read(name);
        output.WriteLine($"Stock {name}: {stock?.ToString() ?? "absent"}");
        try
        {
            foreach (var start in (string?[])[null, "Warn", "Off"])
            {
                RegistryData? original = start is null ? null : new StringData(start);
                Put(original);
                var file = WriteFile($"\"windowsSecurity\": {{ \"smartScreen\": {{ \"appsAndFiles\": {(start == "Off" ? "true" : "false")} }} }}", "windows-machine");
                RoundTrip(file, "windows-machine.state.json");
                Assert.Equal(original, registry.Read(name));

                Assert.Equal(ExitCodes.Success, Run("apply", file));
                Assert.Equal(new StringData(start == "Off" ? "Warn" : "Off"), registry.Read(name));
                Assert.Equal(ExitCodes.Success, Run("restore"));
            }
        }
        finally
        {
            Put(stock);
        }

        void Put(RegistryData? data)
        {
            if (data is null)
                registry.Delete(name);
            else
                registry.Write(name, data);
        }
    }

    /// <summary>Starts the Defender that Windows Sandbox has but leaves off, and waits until it makes a change.</summary>
    static void StartDefender(Func<bool> change)
    {
        foreach (var arguments in (string[])["config WdFilter start= boot", "config WinDefend start= auto", "start WdFilter", "start WinDefend"])
        {
            using var sc = Process.Start(new ProcessStartInfo("sc.exe", arguments) { RedirectStandardOutput = true })!;
            sc.StandardOutput.ReadToEnd();
            sc.WaitForExit();
        }
        var waited = Stopwatch.StartNew();
        while (!Changed())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(60), "Defender did not start.");
            Thread.Sleep(500);
        }

        bool Changed()
        {
            try
            {
                return change();
            }
            catch (IOException)
            {
                return false;
            }
        }
    }

    /// <summary>settle derives values from a format for the system accounts, as Windows does for the signed-in one.</summary>
    [DisposableFact]
    public void Derived_values_match_Windows()
    {
        RefuseUnlessDisposable();
        FromInternationalValues(key =>
        {
            var formats = new WindowsRegionalFormats();
            var locales = System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.SpecificCultures);
            var different = new List<string>();
            foreach (var (type, odd) in new[]
            {
                (RegionalFormatType.ShortDate, (string[])["yyyy-MM", "y/g/M/d", "dddd-g-yyyy/M/d", "d'o''c'M/y", "ddddd/M/d", "MM", "yyyy ddd/MM/d", "yyyy/dddd", "yyyy g", "d'a'-'b'M"]),
                (RegionalFormatType.LongTime, ["mm:ss tt", "h tt", "h tt:mm", "H'o''c'mm", "mm tt hh", "hhh:mm", "s tt", "t-h t:mm", "h'a' t 'b'mm", "mm:t:ss", "mm:h t"]),
            })
            {
                foreach (var format in locales.Select(l => formats.LocaleDefault(type, l.Name)).Concat(odd).Distinct())
                {
                    formats.Set(type, format);
                    foreach (var (name, value) in Settings.RegionalFormatStorage.Derive(type, format))
                    {
                        if (!Equals(key.GetValue(name), value))
                            different.Add($"{format}: {name} is '{key.GetValue(name)}', not '{value}'");
                    }
                }
            }
            Assert.True(different.Count == 0, string.Join(Environment.NewLine, different));
        }, roundTrip: false);
    }

    [DisposableFact]
    public void The_machine_state_folder_is_only_for_administrators()
    {
        RefuseUnlessDisposable();
        var path = Path.Combine(folder, "machine");
        ProtectedFolder.Ensure(path);
        ProtectedFolder.Ensure(path); // its own folder is fine

        var loose = Path.Combine(folder, "loose");
        Directory.CreateDirectory(loose);
        Assert.Throws<UnauthorizedAccessException>(() => ProtectedFolder.Ensure(loose));

        var link = Path.Combine(folder, "link");
        Process.Start("cmd.exe", $"/c mklink /J \"{link}\" \"{path}\"")!.WaitForExit();
        Assert.True(Directory.Exists(link));
        Assert.Throws<UnauthorizedAccessException>(() => ProtectedFolder.Ensure(link));
        Directory.Delete(link);
    }

    [DisposableFact]
    [Trait("Browser", "Edge")]
    public void Edge_doNotTrack() => DoNotTrackRoundTrip("edge", "msedge", @"Microsoft\Edge\User Data");

    [DisposableFact]
    [Trait("Browser", "Chrome")]
    public void Chrome_doNotTrack() => DoNotTrackRoundTrip("chrome", "chrome", @"Google\Chrome\User Data");

    /// <summary>
    /// Round-trips against the real browser: settle refuses while it runs, and the browser keeps settle's value when it
    /// starts, rather than resetting it as it does an integrity-protected preference.
    /// </summary>
    void DoNotTrackRoundTrip(string fileType, string process, string userDataPath)
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), userDataPath);
        var preferences = Path.Combine(userData, "Default", "Preferences");
        var file = WriteFile("\"profile\": { \"doNotTrack\": true }", fileType);
        var state = $"{fileType}.Default.state.json";

        StartBrowser(process, userData);
        Assert.Equal(ExitCodes.Incomplete, Run("apply", file));
        Assert.Contains("is running, so settle changed nothing", lastStderr, StringComparison.Ordinal);
        StopBrowser(process);
        Assert.Null(StoredDoNotTrack(preferences));

        var before = File.ReadAllText(preferences);
        RoundTrip(file, state);
        Assert.Equal(before, File.ReadAllText(preferences));

        Assert.Equal(ExitCodes.Success, Run("apply", file));
        StartBrowser(process, userData);
        StopBrowser(process);
        Assert.True(StoredDoNotTrack(preferences));
        Assert.NotEqual(before, File.ReadAllText(preferences));
        Assert.Equal(ExitCodes.Success, Run("restore"));
        Assert.Null(StoredDoNotTrack(preferences));
    }

    /// <summary>Chrome's preferences that settle edits directly, each from Chrome's stock value, in one round trip.</summary>
    [DisposableFact]
    [Trait("Browser", "Chrome")]
    public void Chrome_preferences() => PreferencesRoundTrip(
        "chrome", "chrome", @"Google\Chrome\User Data",
        new Stored("browser.backgroundApps", "false", "Local State", "background_mode.enabled"),
        new Stored("profile.signIn", "false", "Preferences", "signin.allowed_on_next_startup"),
        new Stored("profile.signIn", "false", "Preferences", "signin.allowed_on_next_startup_cache"),
        new Stored("profile.addressBar.improveSearchSuggestions", "false", "Preferences", "search.suggest_enabled"),
        new Stored("profile.passwords.offerToSave", "false", "Preferences", "credentials_enable_service"),
        new Stored("profile.passwords.signInAutomatically", "false", "Preferences", "credentials_enable_autosignin"),
        new Stored("profile.passwords.breachWarnings", "false", "Preferences", "profile.password_manager_leak_detection"),
        new Stored("profile.payments.saveAndFill", "false", "Preferences", "autofill.credit_card_enabled"),
        new Stored("profile.payments.allowSitesToCheck", "false", "Preferences", "payments.can_make_payment_enabled"),
        new Stored("profile.addresses.saveAndFill", "false", "Preferences", "autofill.profile_enabled"),
        new Stored("profile.siteSettings.location", "\"block\"", "Preferences", "profile.default_content_setting_values.geolocation", "2"),
        new Stored("profile.preloadPages", "false", "Preferences", "net.network_prediction_options", "2"));

    /// <summary>Edge's preferences that settle edits directly, each from Edge's stock value, in one round trip.</summary>
    [DisposableFact]
    [Trait("Browser", "Edge")]
    public void Edge_preferences() => PreferencesRoundTrip(
        "edge", "msedge", @"Microsoft\Edge\User Data",
        new Stored("browser.startupBoost", "false", "Local State", "startup_boost.enabled"),
        new Stored("browser.backgroundApps", "false", "Local State", "background_mode.enabled"),
        new Stored("profile.passwords.offerToSave", "false", "Preferences", "credentials_enable_service"),
        new Stored("profile.payments.saveAndFill", "false", "Preferences", "autofill.credit_card_enabled"),
        new Stored("profile.addresses.saveAndFill", "false", "Preferences", "autofill.profile_enabled"),
        new Stored("browser.smartScreen", "false", "Local State", "smartscreen.enabled", Stock: "true"),
        new Stored("browser.typoProtection", "false", "Local State", "typosquatting.enabled"),
        new Stored("profile.navigationErrors.useWebService", "false", "Preferences", "resolve_navigation_errors_use_web_service.enabled"),
        new Stored("profile.navigationErrors.suggestSimilarSites", "false", "Preferences", "alternate_error_pages.enabled"),
        new Stored("profile.ads.shopping", "false", "Preferences", "edge_shopping_assistant_enabled"),
        new Stored("profile.ads.rewards", "false", "Preferences", "edge_rewards.show"),
        new Stored("profile.ads.buyNowPayLater", "false", "Preferences", "edge_wallet_bnpl_enabled"),
        new Stored("profile.tabOrganization", "false", "Preferences", "edge_tab_services_enabled"),
        new Stored("profile.copilot.showButton", "false", "Preferences", "browser.show_discover_toolbar_button"),
        new Stored("profile.newTabPage.preload", "false", "Preferences", "ntp.enable_prerender"),
        new Stored("profile.siteSettings.protectedContentIds", "false", "Preferences", "profile.default_content_setting_values.protected_media_identifier", "0"),
        new Stored("browser.addressBar.searchAndSiteSuggestions", "false", "Local State", "user_experience_metrics.reporting_keystrokes_omnibox_telemetry_enabled"),
        new Stored("profile.windowsIntegration.shareBrowsingData", "false", "Preferences", "local_browser_data_share.enabled"),
        new Stored("profile.passwords.autofill", "false", "Preferences", "credentials_enable_autofill_passwords"),
        new Stored("profile.passwords.autofill", "false", "Preferences", "credentials_enable_autosignin"),
        new Stored("profile.addressBar.localSuggestions", "false", "Preferences", "localsuggest.enabled"),
        new Stored("profile.addressBar.searchFilters", "false", "Preferences", "omnibox.scope_search_enabled"),
        new Stored("profile.copilot.pageContentAccess", "true", "Preferences", "browser.underside_chat_consent", "1"),
        new Stored("profile.ads.newTabPage", "false", "Preferences", "ntp.hide_default_top_sites", "true"),
        new Stored("profile.newTabPage.quickLinks", "false", "Preferences", "ntp.quick_links_options", "0"),
        new Stored("profile.newTabPage.feed", "false", "Preferences", "ntp.news_feed_display", "\"off\""),
        new Stored("profile.newTabPage.feed", "false", "Preferences", "ntp.layout_mode", "3"));

    /// <summary>
    /// --allow-browser-close against real Edge: settle never ends it while it shows a window, and ends it when it runs only in
    /// the background, started as Startup boost starts it at sign-in. Windows Server has no Startup boost, and Edge exits at once
    /// when it is started that way there.
    /// </summary>
    [DisposableFact]
    [Trait("Browser", "Edge")]
    public void Edge_allow_browser_close()
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\User Data");
        var file = WriteFile("\"profile\": { \"doNotTrack\": true }", "edge");
        StartBrowser("msedge", userData);
        StopBrowser("msedge");

        StartBrowser("msedge", userData);
        Assert.Equal(ExitCodes.Incomplete, Run("apply", "--allow-browser-close", file));
        Assert.Contains("Edge is running, so settle changed nothing. Close it", lastStderr, StringComparison.Ordinal);
        Assert.NotEmpty(Process.GetProcessesByName("msedge"));
        StopBrowser("msedge");
        if (IsServer)
            return;

        using (Process.Start(BrowserPath("msedge"), "--no-startup-window --win-session-start"))
            WaitUntil(() => File.Exists(Path.Combine(userData, "lockfile")), "Edge takes its lockfile");
        Thread.Sleep(TimeSpan.FromSeconds(15));
        Assert.Equal(ExitCodes.Incomplete, Run("apply", file));
        Assert.Contains("Edge is running in the background, so settle changed nothing. Add --allow-browser-close", lastStderr, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, Run("apply", "--allow-browser-close", file));
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run("restore", "--allow-browser-close"));
        StopBrowser("msedge");
    }

    /// <param name="Key">The setting's key.</param>
    /// <param name="Value">The value to apply, as JSON, which must differ from the stock one.</param>
    /// <param name="File">The browser's file that holds it: Local State, or one in the profile's folder.</param>
    /// <param name="Name">The preference's dotted name in that file.</param>
    /// <param name="Written">What the file then holds, as JSON, where that is not <paramref name="Value"/>.</param>
    /// <param name="Stock">What the file holds before settle changes it, as JSON, or null for nothing.</param>
    internal sealed record Stored(string Key, string Value, string File, string Name, string? Written = null, string? Stock = null);

    /// <summary>
    /// Round-trips several preferences against the real browser: settle refuses while it runs, and the browser keeps settle's
    /// values when it starts, rather than resetting them as it does integrity-protected ones. Each starts at its stock value.
    /// </summary>
    void PreferencesRoundTrip(string fileType, string process, string userDataPath, params Stored[] preferences)
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), userDataPath);
        var settings = new System.Text.Json.Nodes.JsonObject();
        foreach (var p in preferences)
        {
            var owner = settings;
            var names = p.Key.Split('.');
            foreach (var name in names[..^1])
                owner = (System.Text.Json.Nodes.JsonObject)(owner[name] ??= new System.Text.Json.Nodes.JsonObject());
            owner[names[^1]] = System.Text.Json.Nodes.JsonNode.Parse(p.Value);
        }
        var file = WriteFile(settings.ToJsonString()[1..^1], fileType);
        string?[] Values() => [.. preferences.Select(p => StoredJson(Path.Combine(userData, p.File == "Local State" ? "" : "Default", p.File), p.Name))];

        StartBrowser(process, userData);
        Assert.Equal(ExitCodes.Incomplete, Run("apply", file));
        Assert.Contains("is running, so settle changed nothing", lastStderr, StringComparison.Ordinal);
        StopBrowser(process);
        Assert.Equal(preferences.Select(p => p.Stock), Values());

        var profileState = preferences.Any(p => p.Key.StartsWith("profile.", StringComparison.Ordinal));
        RoundTrip(file, profileState ? $"{fileType}.Default.state.json" : $"{fileType}.state.json");
        Assert.Equal(preferences.Select(p => p.Stock), Values());

        Assert.Equal(ExitCodes.Success, Run("apply", file));
        StartBrowser(process, userData);
        StopBrowser(process);
        Assert.Equal(preferences.Select(p => p.Written ?? p.Value), Values());
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run("restore"));
        Assert.Equal(preferences.Select(p => p.Stock), Values());
    }

    /// <summary>A preference's stored value as JSON, or null if it has none.</summary>
    static string? StoredJson(string file, string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var value = document.RootElement;
        foreach (var part in name.Split('.'))
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value))
                return null;
        }
        return value.GetRawText();
    }

    /// <summary>
    /// The switches on Edge's pages that set a profile preference, other than Do Not Track, with what each stores and shows in a new
    /// profile. The Copilot ones are in this order because Edge greys out the first while the second is off.
    /// </summary>
    static readonly (string Key, string Name, string On, string Off, bool Stock)[] Own =
    [
        ("profile.passwords.offerToSave", "credentials_enable_service", "true", "false", true),
        ("profile.navigationErrors.useWebService", "resolve_navigation_errors_use_web_service.enabled", "true", "false", true),
        ("profile.navigationErrors.suggestSimilarSites", "alternate_error_pages.enabled", "true", "false", true),
        ("profile.ads.shopping", "edge_shopping_assistant_enabled", "true", "false", true),
        ("profile.ads.rewards", "edge_rewards.show", "true", "false", true),
        ("profile.tabOrganization", "edge_tab_services_enabled", "true", "false", true),
        ("profile.newTabPage.preload", "ntp.enable_prerender", "true", "false", true),
        ("profile.siteSettings.protectedContentIds", "profile.default_content_setting_values.protected_media_identifier", "1", "0", true),
        ("profile.windowsIntegration.shareBrowsingData", "local_browser_data_share.enabled", "true", "false", true),
        ("profile.passwords.autofill", "credentials_enable_autofill_passwords", "true", "false", true),
        ("profile.addressBar.localSuggestions", "localsuggest.enabled", "true", "false", true),
        ("profile.addressBar.searchFilters", "omnibox.scope_search_enabled", "true", "false", true),
        ("profile.copilot.pageContentAccess", "browser.underside_chat_consent", "1", "2", false),
        ("profile.copilot.showButton", "browser.show_discover_toolbar_button", "true", "false", true),
    ];

    /// <summary>
    /// The changes settle makes on Edge's pages while a profile syncs its settings. Nobody is signed in here, so instead of sync, the
    /// test leaves the other value in the file. Edge is set to German, because settle finds the switch by its English label.
    /// </summary>
    [DisposableFact]
    [Trait("Browser", "Edge")]
    public void Edge_synced_switch()
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\User Data");
        var preferences = Path.Combine(userData, "Default", "Preferences");
        var localState = Path.Combine(userData, "Local State");
        StartBrowser("msedge", userData);
        StopBrowser("msedge");
        var before = File.ReadAllText(preferences);
        var stateBefore = File.ReadAllText(localState);
        File.WriteAllText(localState, JsonText.Set(stateBefore, ["intl"], "{\"app_locale\":\"de\"}"));
        try
        {
            // Each switch goes to the value a new profile does not have, then back in the opposite order (see Own).
            // Only turning Do Not Track on asks for confirmation. The switches are on several pages, all set in one launch.
            foreach (var on in new[] { true, false })
            {
                SyncedSwitch Switch(string key, bool value, string name, string stored)
                {
                    var steps = ManualSteps.For(Catalog.All.Single(s => s.QualifiedKey == key), value ? BoolValue.True : BoolValue.False);
                    return new(steps.Uri!, steps.Steps[^1], value, () => ChromiumBrowser.HasSaved(() => StoredJson(preferences, name) == stored));
                }
                SyncedSwitch[] switches =
                [
                    Switch("edge:profile.doNotTrack", on, "enable_do_not_track", on ? "true" : "false"),
                    .. (on ? Own : Enumerable.Reverse(Own)).Select(o => Switch($"edge:{o.Key}", on != o.Stock, o.Name, on != o.Stock ? o.On : o.Off)),
                ];
                Env.ChromiumUi.SetSynced(BrowserPath("msedge"), "Default", switches);
                StopBrowser("msedge"); // what Startup boost started
                Assert.All(switches, s => Assert.Null(s.Error));
                Assert.Equal(on, StoredDoNotTrack(preferences));
                Assert.All(Own, o => Assert.Equal(on != o.Stock ? o.On : o.Off, StoredJson(preferences, o.Name)));
            }
            using var state = JsonDocument.Parse(File.ReadAllText(localState));
            Assert.Equal("de", state.RootElement.GetProperty("intl").GetProperty("app_locale").GetString());
        }
        finally
        {
            StopBrowser("msedge");
            File.WriteAllText(preferences, before);
            File.WriteAllText(localState, stateBefore);
        }
    }

    /// <summary>
    /// Edge greys out its switch for reading pages while its Copilot button is hidden, so settle shows the button for a moment. It
    /// hides the button again also when Edge does not keep the switch's value.
    /// </summary>
    [DisposableTheory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Browser", "Edge")]
    public void Edge_synced_switch_greyed_out(bool kept)
    {
        RefuseUnlessDisposable();
        const string Button = "browser.show_discover_toolbar_button", Access = "browser.underside_chat_consent";
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\User Data");
        var preferences = Path.Combine(userData, "Default", "Preferences");
        StartBrowser("msedge", userData);
        StopBrowser("msedge");
        var before = File.ReadAllText(preferences);
        var hidden = JsonText.Set(before, Button.Split('.'), "false");
        File.WriteAllText(preferences, JsonText.Set(hidden, Access.Split('.'), "1"));
        try
        {
            SyncedSwitch Off(string key, Func<bool> saved, SyncedSwitch? greyedOutBy = null)
            {
                var steps = ManualSteps.For(Catalog.All.Single(s => s.QualifiedKey == key), BoolValue.False);
                return new(steps.Uri!, steps.Steps[^1], false, () => ChromiumBrowser.HasSaved(saved), greyedOutBy);
            }
            var button = Off("edge:profile.copilot.showButton", () => StoredJson(preferences, Button) == "false");
            var access = Off("edge:profile.copilot.pageContentAccess", () => kept && StoredJson(preferences, Access) == "2", button);
            Env.ChromiumUi.SetSynced(BrowserPath("msedge"), "Default", [access]);
            output.WriteLine($"Switch: {access.Error?.Message ?? "set"}. Button: {button.Error?.Message ?? "hidden again"}");
            Assert.Equal(kept ? null : "the browser did not keep the value", access.Error?.Message);
            Assert.Null(button.Error);
            Assert.Equal("2", StoredJson(preferences, Access));
            Assert.Equal("false", StoredJson(preferences, Button));
        }
        finally
        {
            StopBrowser("msedge");
            File.WriteAllText(preferences, before);
        }
    }

    /// <summary>
    /// Against what the real Chrome stores: it installs the extension in a new profile when it has a network, and not
    /// otherwise, so either value may be the current one. Without --allow-uia, settle lists the steps to the other and changes nothing. With it, settle removes an installed extension through Chrome's UI, for good.
    /// </summary>
    [DisposableFact]
    [Trait("Browser", "Chrome")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Chrome_googleDocsOffline()
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\User Data");
        var preferences = Path.Combine(userData, "Default", "Secure Preferences");
        const string Extension = "ghbmnnjooekpmoecnnnilnnbdlolhkhi";
        bool installed;
        for (var tries = 1; ; tries++)
        {
            StartBrowser("chrome", userData);
            StopBrowser("chrome");
            installed = Directory.Exists(Path.Combine(userData, "Default", "Extensions", Extension));
            var entry = StoredJson(preferences, $"extensions.settings.{Extension}");
            output.WriteLine($"Installed: {installed}, after {tries} launches");
            if (installed || entry is null || tries == 3)
                break; // otherwise Chrome was closed while it was installing the extension
        }
        var before = File.ReadAllText(preferences);

        Assert.Equal(ExitCodes.Success, Run("apply", Asking(installed)));
        Assert.Equal(ExitCodes.Incomplete, Run("check", Asking(!installed)));
        Assert.Equal(ExitCodes.Incomplete, Run("apply", Asking(!installed)));
        Assert.Contains(installed ? "Remove extension (chrome://extensions/?id=" : "Add to Chrome (https://", lastStderr, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(preferences));
        var state = Path.Combine(Env.UserStateFolder, "chrome.Default.state.json");
        Assert.False(File.Exists(state));
        if (!installed)
            return;

        // Chrome is set to German, because settle opens it in English to choose among the address bar's suggestions.
        var localState = Path.Combine(userData, "Local State");
        File.WriteAllText(localState, JsonText.Set(File.ReadAllText(localState), ["intl"], "{\"app_locale\":\"de\"}"));
        using (new WindowLog(output))
            Assert.Equal(ExitCodes.Success, Run("apply", "--allow-uia", Asking(false)));
        Assert.Equal(ExitCodes.Success, Run("check", Asking(false)));
        Assert.True(File.Exists(state));
        using (var closed = Env.HoldFile(Path.Combine(userData, "lockfile")))
            Assert.NotNull(closed); // so that settle can run again at once
        WaitUntil(() => Process.GetProcessesByName("chrome").Length == 0, "the rest of Chrome exits");
        using (var chromeState = JsonDocument.Parse(File.ReadAllText(localState)))
            Assert.Equal("de", chromeState.RootElement.GetProperty("intl").GetProperty("app_locale").GetString());
        Assert.Equal(ExitCodes.Incomplete, Run("restore", "--allow-uia"));
        Assert.Contains("Add to Chrome (https://", lastStderr, StringComparison.Ordinal);
        Assert.True(File.Exists(state));
        Assert.Equal(ExitCodes.Success, Run("forget", "--all"));

        StartBrowser("chrome", userData);
        StopBrowser("chrome");
        Assert.Equal(ExitCodes.Success, Run("check", Asking(false)));

        string Asking(bool value) =>
            WriteFile($"\"profile\": {{ \"extensions\": {{ \"googleDocsOffline\": {(value ? "true" : "false")} }} }}", "chrome");
    }

    [DisposableFact]
    [Trait("Browser", "Chrome")]
    public void Chrome_defaultEngine() => DefaultEngine("chrome", "chrome", @"Google\Chrome\User Data", "google", "bing");

    [DisposableFact]
    [Trait("Browser", "Edge")]
    public void Edge_defaultEngine() => DefaultEngine("edge", "msedge", @"Microsoft\Edge\User Data", "bing", "google");

    /// <summary>Against the real browser's choice, which settle reads from a file the browser protects, and changes only by listing the steps.</summary>
    /// <param name="fallback">The engine the browser uses before the user has chosen one.</param>
    void DefaultEngine(string fileType, string process, string userDataPath, string fallback, string other)
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), userDataPath);
        var secure = Path.Combine(userData, "Default", "Secure Preferences");
        StartBrowser(process, userData);
        StopBrowser(process);
        var before = File.ReadAllText(secure);

        Assert.Equal(ExitCodes.Success, Run("check", Asking(fallback)));
        Assert.Equal(ExitCodes.Incomplete, Run("check", Asking(other)));
        Assert.Contains($"is \"{fallback}\"; the file wants \"{other}\"", lastStderr, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Incomplete, Run("apply", "--allow-uia", Asking(other)));
        Assert.Contains($"settle cannot change this to \"{other}\", so do it by hand", lastStderr, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(secure));

        string Asking(string engine) => WriteFile($"\"profile\": {{ \"search\": {{ \"defaultEngine\": \"{engine}\" }} }}", fileType);
    }

    [DisposableFact]
    [Trait("Browser", "Chrome")]
    public void Chrome_search_engines() => SearchEnginesRoundTrip("chrome", "chrome", @"Google\Chrome\User Data", "google", ("yahoo", 2), ("bing", 3), ("duckDuckGo", 92));

    [DisposableFact]
    [Trait("Browser", "Edge")]
    public void Edge_search_engines() => SearchEnginesRoundTrip("edge", "msedge", @"Microsoft\Edge\User Data", "bing", ("yahoo", 2), ("google", 3), ("duckDuckGo", 92));

    /// <summary>
    /// Against the real browser's Web Data: check reads it while the browser runs; a deleted engine stays deleted through a launch;
    /// restore has the browser add it again at its next launch; and settle never deletes the default engine.
    /// </summary>
    /// <param name="others">Engines to try, by key and ID. Which ones the browser lists varies between PCs.</param>
    void SearchEnginesRoundTrip(string fileType, string process, string userDataPath, string defaultEngine, params (string Key, int PrepopulateId)[] others)
    {
        RefuseUnlessDisposable();
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), userDataPath);
        var webData = Path.Combine(userData, "Default", "Web Data");
        var engines = new WebDataSearchEngines();
        int[] Ids() => [.. engines.BuiltIns(webData).Order()];
        StartBrowser(process, userData);
        StopBrowser(process);
        var stock = Ids();
        output.WriteLine($"Stock built-in engines: {string.Join(", ", stock)}");
        var engine = others.First(e => stock.Contains(e.PrepopulateId));
        bool Listed() => Ids().Contains(engine.PrepopulateId);

        var file = WriteFile($"\"profile\": {{ \"search\": {{ \"engines\": {{ \"{engine.Key}\": false }} }} }}", fileType);
        StartBrowser(process, userData);
        Assert.Equal(ExitCodes.Incomplete, Run("check", file));
        Assert.Contains("is true; the file wants false", lastStderr, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Incomplete, Run("apply", file));
        Assert.Contains("is running, so settle changed nothing", lastStderr, StringComparison.Ordinal);
        StopBrowser(process);

        RoundTrip(file, $"{fileType}.Default.state.json");
        Assert.False(Listed()); // until the browser starts
        StartBrowser(process, userData);
        StopBrowser(process);
        Assert.Equal(stock, Ids());

        Assert.Equal(ExitCodes.Success, Run("apply", file));
        StartBrowser(process, userData);
        StopBrowser(process);
        Assert.False(Listed());
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run("restore"));
        StartBrowser(process, userData);
        StopBrowser(process);
        Assert.Equal(stock, Ids());

        Assert.Equal(ExitCodes.Incomplete, Run("apply", WriteFile($"\"profile\": {{ \"search\": {{ \"engines\": {{ \"{defaultEngine}\": false }} }} }}", fileType)));
        Assert.Contains($"\"{defaultEngine}\" is the default search engine, so false cannot take effect", lastStderr, StringComparison.Ordinal);
        Assert.Equal(stock, Ids());
    }

    [DisposableFact]
    [Trait("Browser", "Chrome")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Chrome_offered_search_engines() =>
        OfferedSearchEngines(ChromiumBrowser.Chrome, "chrome", @"Google\Chrome\User Data", ("ecosia", 101), ("yahoo", 2), ("yandex", 15));

    [DisposableFact]
    [Trait("Browser", "Edge")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Edge_offered_search_engines() =>
        OfferedSearchEngines(ChromiumBrowser.Edge, "msedge", @"Microsoft\Edge\User Data", ("yandex", 15), ("duckDuckGo", 92));

    /// <summary>
    /// The real browser, hidden, lists for the profile's country the engines it gave the profile, and others for another country. It
    /// leaves no process, no folder, and nothing in the registry, where the user's profiles keep hashes.
    /// </summary>
    /// <param name="others">Engines that the browser does not offer everywhere, by key and ID.</param>
    [SupportedOSPlatform("windows10.0.22000")]
    void OfferedSearchEngines(ChromiumBrowser browser, string process, string userDataPath, params (string Key, int PrepopulateId)[] others)
    {
        RefuseUnlessDisposable();
        const int france = ('F' << 8) | 'R', russia = ('R' << 8) | 'U';
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), userDataPath);
        var webData = Path.Combine(userData, "Default", "Web Data");
        var engines = new WebDataSearchEngines();
        var hashes = $@"{browser.UserKey}\PreferenceMACs";
        StartBrowser(process, userData);
        StopBrowser(process);
        var stock = engines.BuiltIns(webData).Order().ToList();
        var country = Assert.NotNull(engines.Country(webData));
        var (hashesBefore, foldersBefore) = (Hashes(), Folders());

        var hidden = new WindowsHiddenBrowser(new WindowsRegistry());
        IReadOnlySet<int> Offered(long country) => Assert.IsAssignableFrom<IReadOnlySet<int>>(hidden.BuiltInEngines(browser, BrowserPath(process), country));
        Assert.Equal(stock, Offered(country).Order());
        Assert.NotEqual(Offered(france).Order(), Offered(russia).Order());

        foreach (var (key, _) in others.Where(e => !stock.Contains(e.PrepopulateId)))
        {
            var file = WriteFile($"\"profile\": {{ \"search\": {{ \"engines\": {{ \"{key}\": true }} }} }}", browser.FileType.Name);
            Assert.Equal(ExitCodes.Incomplete, Run("apply", file));
            Assert.Contains($"{key}: {browser.Name} does not offer this engine in your country", lastStderr, StringComparison.Ordinal);
            output.WriteLine($"Not offered: {key}");
        }
        Assert.Equal(stock, engines.BuiltIns(webData).Order());
        // Edge's Startup boost can have started the user's Edge again in the background, which is not one settle started.
        var running = CommandLines(process);
        output.WriteLine($"Running: {string.Join(Environment.NewLine, running)}");
        Assert.DoesNotContain(running, line => line.Contains(@"\settle-", StringComparison.OrdinalIgnoreCase) || line.Contains("--headless", StringComparison.Ordinal));
        Assert.Equal(foldersBefore, Folders());
        Assert.Equal(hashesBefore, Hashes());

        static List<string> CommandLines(string process)
        {
            using var query = Process.Start(new ProcessStartInfo(
                "powershell.exe", $"-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='{process}.exe'\\\" | ForEach-Object {{ '> ' + $_.CommandLine }}\"")
            {
                RedirectStandardOutput = true,
            })!;
            var lines = query.StandardOutput.ReadToEnd();
            query.WaitForExit();
            Assert.Equal(0, query.ExitCode);
            return [.. lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        }

        List<string> Folders() => [.. Directory.GetDirectories(Path.GetTempPath(), "settle-*").Order()];

        List<string> Hashes()
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(hashes);
            List<string> found = [];
            foreach (var profile in key?.GetSubKeyNames() ?? [])
            {
                using var values = key!.OpenSubKey(profile)!;
                found.AddRange(values.GetValueNames().Select(name => $"{profile} {name} {values.GetValue(name)}"));
            }
            return [.. found.Order(StringComparer.Ordinal)];
        }
    }

    static bool? StoredDoNotTrack(string preferences)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(preferences));
        return document.RootElement.TryGetProperty("enable_do_not_track", out var value) ? value.GetBoolean() : null;
    }

    /// <summary>
    /// Chrome 159 gives some profiles, chosen at random, a toolbar that is a web page. settle opens pages through its address bar too.
    /// </summary>
    [DisposableTheory]
    [InlineData("--enable-features=InitialWebUI,WebUIToolbar")]
    [InlineData("--disable-features=WebUIToolbar")]
    [SupportedOSPlatform("windows10.0.22000")]
    public void Chrome_toolbars(string flags)
    {
        RefuseUnlessDisposable();
        using var windows = new WindowLog(output);
        // This page opens, but is not an extension's, so nothing is removed.
        var error = Assert.Throws<UiException>(() => new WindowsChromiumUi(flags).RemoveExtension(
            BrowserPath("chrome"), "Default", "chrome://settings/search", "none", () => false));
        Assert.Equal("the browser did not show the extension's name", error.Message);
    }

    /// <summary>
    /// Opens the browser and gives it time to write its profile, which it does within about 10 seconds, or longer on a slow PC. A new
    /// profile's search engines are among the last it saves.
    /// </summary>
    static void StartBrowser(string process, string userData)
    {
        using var started = Process.Start(BrowserPath(process), "--no-first-run --no-default-browser-check about:blank");
        WaitUntil(() => File.Exists(Path.Combine(userData, "lockfile")), "the browser takes its lockfile");
        Thread.Sleep(TimeSpan.FromSeconds(15));
        WaitUntil(() => WebDataSearchEngines.Saved(Path.Combine(userData, "Default", "Web Data")) is not null, "the browser saves its search engines");
    }

    static string BrowserPath(string process)
    {
        var path = (string?)Microsoft.Win32.Registry.GetValue(
            $@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{process}.exe", null, null);
        Assert.True(File.Exists(path), $"{process}.exe is not installed.");
        return path!;
    }

    /// <summary>
    /// Closes the browser's windows, waits until the processes that showed them have saved the profile and exited, then ends what runs in
    /// the background. Ending one that is still saving can lose its search engines for good: Edge 159 saves the version of its list about 5
    /// seconds before the engines, and a launch that finds the version but no engines adds only the default one.
    /// </summary>
    static void StopBrowser(string process)
    {
        var closing = Process.GetProcessesByName(process).Where(p => p.CloseMainWindow()).ToList();
        WaitUntil(() => closing.All(p => p.HasExited), "the browser saves its profile and exits");
        Thread.Sleep(TimeSpan.FromSeconds(5)); // Edge's Startup boost starts it again in the background
        WaitUntil(
            () =>
            {
                var running = Process.GetProcessesByName(process);
                foreach (var p in running)
                {
                    try
                    {
                        p.Kill();
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        // It is already exiting.
                    }
                }
                return running.Length == 0;
            },
            "the browser exits");
    }

    /// <param name="state">What to add to the message when the time runs out.</param>
    static void WaitUntil(Func<bool> condition, string what, Func<string>? state = null)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            if (waited.Elapsed >= TimeSpan.FromSeconds(60))
                Assert.Fail($"Timed out waiting until {what}.{(state is null ? "" : $"{Environment.NewLine}{state()}")}");
            Thread.Sleep(500);
        }
    }

    /// <summary>A part of a failure's message, or why it could not be read, so that reading it never hides the failure itself.</summary>
    static string Describe(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"unknown ({e.Message})";
        }
    }

    string WriteFile(string settings, string fileType = "windows-user")
    {
        var file = Path.Combine(folder, "u.json");
        File.WriteAllText(file, $$"""{ "$schema": "https://settle-tool.github.io/schemas/{{fileType}}/v1.json", {{settings}} }""");
        return file;
    }

    /// <summary>The steps every setting goes through, from a state that differs from the file.</summary>
    /// <param name="flag">A flag that changing the setting needs.</param>
    void RoundTrip(string file, string stateFile = "windows-user.state.json", string? flag = null)
    {
        string[] flags = flag is null ? [] : [flag];
        var env = Env;
        var statePath = Path.Combine(stateFile.StartsWith("windows-machine", StringComparison.Ordinal) ? env.MachineStateFolder : env.UserStateFolder, stateFile);
        Assert.Equal(ExitCodes.Incomplete, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run(["apply", .. flags, file]));
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.True(File.Exists(statePath));
        Assert.Equal(ExitCodes.Success, Run(["apply", "-v", .. flags, file]));
        Assert.Equal("", lastStdout);
        Assert.Equal(ExitCodes.Success, Run(["restore", .. flags]));
        Assert.False(File.Exists(statePath));
    }

    /// <summary>A second guard, in case the attribute's skip were ever misconfigured.</summary>
    static void RefuseUnlessDisposable()
    {
        if (!DisposableEnvironment.IsMarked)
            throw new InvalidOperationException($"Refusing to change real settings without {DisposableEnvironment.Marker}=1.");
    }

    string lastStdout = "";
    string lastStderr = "";

    /// <summary>Runs settle with the real environment.</summary>
    /// <summary>Whether this test ran settle, which it does only in a disposable environment.</summary>
    bool ran;

    int Run(params string[] args)
    {
        ran = true;
        int exitCode;
        if (Binary is null)
        {
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            exitCode = App.Run(args, Env with { Stdout = stdout, Stderr = stderr });
            lastStdout = stdout.ToString();
            lastStderr = stderr.ToString();
        }
        else
        {
            using var process = Process.Start(new ProcessStartInfo(Binary, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            lastStderr = process.StandardError.ReadToEnd();
            lastStdout = stdout.Result;
            process.WaitForExit();
            exitCode = process.ExitCode;
        }
        output.WriteLine($"settle {string.Join(' ', args)} -> {exitCode}{Environment.NewLine}{lastStdout}{lastStderr}");
        return exitCode;
    }
}
