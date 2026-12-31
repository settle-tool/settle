using System.Runtime.Versioning;
using Settle.Chromium;
using Settle.Windows;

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

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)] // the suggestions close, but no page opens
    public void A_choice_that_the_browser_drops_is_made_again(int dropped, int typed)
    {
        var (types, choices, offered) = (0, 0, false);
        Open(
            type: () => (types, offered) = (types + 1, true),
            isOffered: () => offered,
            choose: () =>
            {
                if (!offered)
                    return false;
                (choices, offered) = (choices + 1, false);
                return true;
            },
            isOpen: () => choices > dropped);
        Assert.Equal(typed, types);
    }

    [Fact]
    public void A_page_that_never_opens_is_an_error() =>
        Assert.Equal(
            "the browser did not open the page",
            Assert.Throws<UiException>(() => Open(type: () => { }, isOffered: () => true, choose: () => true, isOpen: () => false)).Message);

    /// <summary>Only another launch helps then, so it is told apart from other errors.</summary>
    [Fact]
    public void A_page_that_is_never_offered_is_an_error_of_this_launch() =>
        Assert.Equal(
            "the browser did not offer to open the page",
            Assert.Throws<BrowserLaunchException>(
                () => Open(type: () => { }, isOffered: () => false, choose: () => false, isOpen: () => false)).Message);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public void A_launch_whose_address_bar_does_not_work_is_followed_by_another(int bad, int launches)
    {
        var steps = new List<string>();
        WindowsChromiumUi.LaunchUpToTwice(
            use: () =>
            {
                steps.Add("use");
                if (steps.Count(s => s == "use") <= bad)
                    throw new BrowserLaunchException("bad");
            },
            close: () =>
            {
                steps.Add("close");
                return true;
            });
        Assert.Equal(Enumerable.Repeat<string[]>(["use", "close"], launches).SelectMany(s => s), steps);
    }

    [Fact]
    public void A_second_bad_launch_is_an_error()
    {
        var launches = 0;
        Assert.Equal("bad 2", Assert.Throws<BrowserLaunchException>(() => WindowsChromiumUi.LaunchUpToTwice(
            use: () => throw new BrowserLaunchException($"bad {++launches}"),
            close: () => true)).Message);
    }

    /// <summary>A browser that is still open would take the second launch as a request for another window, and ignore its flags.</summary>
    [Fact]
    public void A_browser_that_stays_open_is_not_launched_again()
    {
        var launches = 0;
        Assert.Throws<BrowserLaunchException>(() => WindowsChromiumUi.LaunchUpToTwice(
            use: () => throw new BrowserLaunchException($"bad {++launches}"),
            close: () => false));
        Assert.Equal(1, launches);
    }

    /// <summary>By then settle may have changed something, so only a launch that did not get that far is repeated.</summary>
    [Fact]
    public void Another_error_does_not_launch_the_browser_again()
    {
        var (launches, closes) = (0, 0);
        Assert.Throws<UiException>(() => WindowsChromiumUi.LaunchUpToTwice(
            use: () => throw new UiException($"failed {++launches}"),
            close: () => ++closes > 0));
        Assert.Equal((1, 1), (launches, closes));
    }

    static void Open(Action type, Func<bool> isOffered, Func<bool> choose, Func<bool> isOpen) =>
        WindowsChromiumUi.OpenPage(type, isOffered, choose, isOpen, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(500));
}
