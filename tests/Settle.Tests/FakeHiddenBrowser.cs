using Settle.Chromium;

namespace Settle.Tests;

/// <summary>A hidden browser that lists the given engines, and records each time it is asked.</summary>
internal sealed class FakeHiddenBrowser : IHiddenBrowser
{
    /// <summary>The IDs of the engines it offers, or null if it cannot be asked.</summary>
    public int[]? Offers { get; set; }

    /// <summary>The programs it was asked through, and the countries it was asked about, in order.</summary>
    public List<(string Program, long Country)> Asked { get; } = [];

    public IReadOnlySet<int>? BuiltInEngines(ChromiumBrowser browser, string program, long country)
    {
        Asked.Add((program, country));
        return Offers?.ToHashSet();
    }
}
