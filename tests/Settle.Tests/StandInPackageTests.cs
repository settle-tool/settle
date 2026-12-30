using System.Runtime.Versioning;

namespace Settle.Tests;

public class StandInPackageTests
{
    /// <summary>Without a limit, a stalled step would hold up the whole run without saying where.</summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void A_step_that_stalls_fails_and_says_which_one()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows PowerShell exists only on Windows.");
        var failure = Assert.Throws<Xunit.Sdk.FailException>(
            () => StandInPackage.PowerShell("Start-Sleep -Seconds 8", TimeSpan.FromSeconds(1)));
        Assert.Contains("Start-Sleep -Seconds 8", failure.Message, StringComparison.Ordinal);
    }
}
