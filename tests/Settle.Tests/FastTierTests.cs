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
        RoundTrip(registry.Read(ApplyTests.DisableAutoplay));
    }

    [DisposableFact]
    public void AutoPlay_from_an_absent_value()
    {
        RefuseUnlessDisposable();
        var stock = registry.Read(ApplyTests.DisableAutoplay);
        registry.Delete(ApplyTests.DisableAutoplay);
        try
        {
            RoundTrip(null);
        }
        finally
        {
            if (stock is not null)
                registry.Write(ApplyTests.DisableAutoplay, stock);
        }
    }

    /// <summary>Applies the opposite of the current value, then restores, ending exactly where it started.</summary>
    void RoundTrip(RegistryData? original)
    {
        output.WriteLine($"Stock {ApplyTests.DisableAutoplay}: {original?.ToString() ?? "absent"}");
        var on = original is null or DwordData { Value: 0 };
        var file = Path.Combine(folder, "u.json");
        File.WriteAllText(file, $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": {{(on ? "false" : "true")}} }""");

        Assert.Equal(ExitCodes.Incomplete, Run("check", file));
        Assert.Equal(ExitCodes.Success, Run("apply", file));
        Assert.Equal(ExitCodes.Success, Run("check", file));
        Assert.True(File.Exists(StatePath));
        Assert.Equal(ExitCodes.Success, Run("apply", "-v", file));
        Assert.Equal("", lastStdout);
        Assert.Equal(ExitCodes.Success, Run("restore"));

        Assert.Equal(original, registry.Read(ApplyTests.DisableAutoplay));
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
