using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Settle.Windows;

namespace Settle.Chromium;

/// <summary>A browser built on Chromium, run without a window and with a profile of its own, to ask it what it would do.</summary>
internal interface IHiddenBrowser
{
    /// <summary>
    /// The IDs of the built-in search engines the browser gives a new profile in a country, or null if it could not be asked. It does
    /// not touch the user's profiles, which may be in use. It takes several seconds.
    /// </summary>
    /// <param name="program">The path of the browser's program.</param>
    /// <param name="country">The country, as the browser encodes it.</param>
    IReadOnlySet<int>? BuiltInEngines(ChromiumBrowser browser, string program, long country);
}

/// <summary>Runs the installed browser headless, which shows no window, with its profiles in a temporary folder.</summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed class WindowsHiddenBrowser(IRegistry registry) : IHiddenBrowser
{
    /// <summary>
    /// The profile's folder name. The browser keeps hashes of some of a profile's preferences in the registry, under the name of the
    /// profile's folder alone, so a name that the user's profiles have, such as Default, would overwrite theirs.
    /// </summary>
    const string Profile = "settle";

    /// <summary>The browser took 6 to 7 seconds on a PC that was not busy.</summary>
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    static readonly WebDataSearchEngines Engines = new();

    public IReadOnlySet<int>? BuiltInEngines(ChromiumBrowser browser, string program, long country)
    {
        string? folder = null;
        try
        {
            folder = Directory.CreateTempSubdirectory("settle-").FullName;
            var profile = Directory.CreateDirectory(Path.Combine(folder, Profile)).FullName;
            File.WriteAllText(
                Path.Combine(profile, "Preferences"), $$"""{"countryid_at_install":{{country.ToString(CultureInfo.InvariantCulture)}}}""");
            var database = Path.Combine(profile, "Web Data");
            using (var job = ShellProcess.StartInJob(
                program,
                $"--headless=new --user-data-dir=\"{folder}\" --profile-directory={Profile} --no-first-run --no-default-browser-check --disable-background-networking about:blank"))
            {
                var waited = Stopwatch.StartNew();
                while (!IsFilled(database))
                {
                    if (!job.IsRunning || waited.Elapsed > Timeout)
                        return null;
                    Thread.Sleep(100);
                }
            }
            // A list for another country would not tell what the browser does in the user's profile.
            return Engines.Country(database) == country ? Engines.BuiltIns(database) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or UiException)
        {
            return null;
        }
        finally
        {
            CleanUp(browser, folder);
        }
    }

    /// <summary>Whether the browser has saved its list. It creates the database first, and then fills it.</summary>
    static bool IsFilled(string database)
    {
        try
        {
            return File.Exists(database) && Engines.Country(database) is not null && Engines.BuiltIns(database).Count > 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Best effort: what is left behind does no harm, and must not hide the answer.</summary>
    void CleanUp(ChromiumBrowser browser, string? folder)
    {
        // The ended processes hold their files for a moment longer than the job counts them.
        var waited = Stopwatch.StartNew();
        while (!TryCleanUp(browser, folder) && waited.Elapsed < TimeSpan.FromSeconds(10))
            Thread.Sleep(100);
    }

    bool TryCleanUp(ChromiumBrowser browser, string? folder)
    {
        try
        {
            registry.DeleteKey(RegistryRoot.CurrentUser, $@"{browser.UserKey}\PreferenceMACs\{Profile}");
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
