using System.Runtime.Versioning;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>How settle waits for a UI, without one.</summary>
[SupportedOSPlatform("windows10.0.22000")]
public class UiAutomationTests
{
    public static TheoryData<Exception> NotYet => [new TimeoutException(), new UiException("a control does not work as expected")];

    /// <summary>While a page loads, a control can be gone, or be there before it responds.</summary>
    [Theory]
    [MemberData(nameof(NotYet), DisableDiscoveryEnumeration = true)]
    public void Waiting_continues_past_a_control_that_is_not_ready(Exception notYet)
    {
        var tries = 0;
        Assert.Equal("ready", UiAutomation.WaitFor(() => ++tries < 3 ? throw notYet : "ready", TimeSpan.FromSeconds(10), "it never was ready"));
        Assert.Equal(3, tries);
    }

    [Fact]
    public void Waiting_ends_with_the_reason_it_was_given()
    {
        var e = Assert.Throws<UiException>(() => UiAutomation.WaitUntil(() => false, TimeSpan.Zero, "it never was ready"));
        Assert.Equal("it never was ready", e.Message);
    }
}
