using System.Runtime.Versioning;
using Settle.Chromium;

namespace Settle.Tests;

/// <summary>
/// Which of the address bar's suggestions settle opens, by their names as Edge 159 and Chrome 159 showed them in English. A page in
/// history can come first, and a web search for the address is always among them.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
public class AddressBarTests
{
    const string EdgePage = "edge://settings/privacy/services";
    const string ChromePage = "chrome://extensions/?id=ghbmnnjooekpmoecnnnilnnbdlolhkhi";

    [Theory]
    [InlineData(EdgePage, EdgePage)]
    [InlineData(EdgePage, EdgePage + ", press Tab then Enter to Remove Suggestion.")]
    [InlineData(ChromePage, ChromePage + ", 1 of 2")]
    [InlineData(ChromePage, ChromePage + ", press Tab then Enter to Remove Suggestion., 1 of 2")]
    public void A_suggestion_for_the_address_opens_it(string uri, string name) =>
        Assert.True(WindowsChromiumUi.OpensAddress(name, uri));

    [Theory]
    [InlineData(EdgePage, EdgePage + ", Bing search")]
    [InlineData(EdgePage, " edge://settings/privacy/services/search/searchEngines location from history, press Tab then Enter to Remove Suggestion.")]
    [InlineData(EdgePage, "edge://settings/privacy/services/search/searchEngines, press Tab then Enter to Remove Suggestion.")]
    [InlineData(ChromePage, ChromePage + " search, 2 of 2")]
    [InlineData("chrome://settings/search", "chrome://settings/searchEngines, press Tab then Enter to Remove Suggestion., 1 of 3")]
    [InlineData("chrome://settings", "chrome://settings/autofill, 4 of 5")]
    [InlineData("chrome://settings", "chrome://settings, 3 of 5 more")]
    public void A_search_or_another_page_is_not_opened(string uri, string name) =>
        Assert.False(WindowsChromiumUi.OpensAddress(name, uri));

    /// <summary>settle opens Chrome in English too, so a name in another language means something unexpected.</summary>
    [Theory]
    [InlineData(ChromePage + ", 1 von 2")]
    [InlineData("\"" + ChromePage + "\" suchen, 2 von 2")]
    public void A_suggestion_in_another_language_is_not_opened(string name) =>
        Assert.False(WindowsChromiumUi.OpensAddress(name, ChromePage));
}
