using System.Runtime.Versioning;
using Settle.Results;
using Settle.Windows;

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

    public void Dispose() => Directory.Delete(folder, recursive: true);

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
    void FromInternationalValues(Action<Microsoft.Win32.RegistryKey> prepare)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(International, writable: true)!;
        var stock = InternationalValues();
        try
        {
            prepare(key);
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

    string RegionalFormatFile() => WriteFile("""
        "regionalFormat": { "shortDate": "yyyy-MM-dd", "longDate": "dddd, dd MMMM yyyy", "shortTime": "HH.mm", "longTime": "HH.mm.ss" }
        """);

    const string International = @"Control Panel\International";

    static SortedDictionary<string, string> InternationalValues()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(International)!;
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

    string WriteFile(string settings)
    {
        var file = Path.Combine(folder, "u.json");
        File.WriteAllText(file, $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", {{settings}} }""");
        return file;
    }

    /// <summary>The steps every setting goes through, from a state that differs from the file.</summary>
    void RoundTrip(string file)
    {
        Assert.Equal(ExitCodes.Incomplete, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run("apply", file));
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.True(File.Exists(StatePath));
        Assert.Equal(ExitCodes.Success, Run("apply", "-v", file));
        Assert.Equal("", lastStdout);
        Assert.Equal(ExitCodes.Success, Run("restore"));
        Assert.False(File.Exists(StatePath));
    }

    /// <summary>A second guard, in case the attribute's skip were ever misconfigured.</summary>
    static void RefuseUnlessDisposable()
    {
        if (!DisposableEnvironment.IsMarked)
            throw new InvalidOperationException($"Refusing to change real settings without {DisposableEnvironment.Marker}=1.");
    }

    string StatePath => Path.Combine(folder, "state", "windows-user.state.json");

    string lastStdout = "";

    /// <summary>Runs settle with the real environment, keeping its state in this test's folder.</summary>
    int Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var env = AppEnvironment.Real() with { Stdout = stdout, Stderr = stderr, UserStateFolder = Path.Combine(folder, "state") };
        var exitCode = App.Run(args, env);
        lastStdout = stdout.ToString();
        output.WriteLine($"settle {string.Join(' ', args)} -> {exitCode}{Environment.NewLine}{stdout}{stderr}");
        return exitCode;
    }
}
