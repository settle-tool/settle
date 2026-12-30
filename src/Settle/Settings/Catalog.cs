using Settle.Chromium;
using Settle.Features.Chrome;
using Settle.Features.Chromium;
using Settle.Features.Edge;
using Settle.Features.WindowsMachine;
using Settle.Features.WindowsUser;

namespace Settle.Settings;

/// <summary>
/// Every setting settle knows. A test fails if a setting class is missing, because Native AOT
/// makes finding them by reflection unreliable.
/// </summary>
internal static class Catalog
{
    public static IReadOnlyList<Setting> All { get; } =
    [
        new WindowsSecurityNotificationIcon(),
        .. SystemRegionalFormat.Settings,
        .. SystemInputLanguageHotkeys.All,
        .. NewUserRegionalFormat.Settings,
        .. OptionalFeatures.Settings,
        .. WindowsFeatures.Settings,
        new CloudDeliveredProtection(),
        new AutomaticSampleSubmission(),
        InformationalNotifications.Setting,
        .. SharedDesktopShortcuts.Settings,
        new AutoPlay(),
        .. RegionalFormat.Settings,
        .. InputLanguageHotkeys.All,
        new Widgets(),
        .. Taskbar.Settings,
        .. TaskbarPins.Settings,
        .. Notifications.Settings,
        .. Start.Settings,
        .. StartPins.Settings,
        .. Ads.Settings,
        .. WindowsApps.Settings,
        new DesktopBackground(),
        .. DesktopShortcuts.Settings,
        new LockScreenBackground(),
        new BackgroundOnSignInScreen(),
        new LockScreenAds(),
        new OpenGameBarWithController(),
        new GameMode(),
        .. Resume.Settings,
        new UnpairedDevices(),
        AccountProtectionNotifications.Setting,
        .. Search.Settings,
        new ShareAcrossDevices(),
        new FeedbackFrequency(),
        .. FileExplorer.Settings,
        new EdgeStartup(),
        new OneDriveStartup(),
        .. StartupTasks.Settings,
        new DoNotTrack(ChromiumBrowser.Edge),
        new BackgroundApps(ChromiumBrowser.Edge),
        new StartupBoost(),
        new OfferToSavePasswords(ChromiumBrowser.Edge),
        new SaveAndFillPayments(ChromiumBrowser.Edge),
        new SaveAndFillAddresses(ChromiumBrowser.Edge),
        new SmartScreen(),
        new TypoProtection(),
        new UseWebServiceForNavigationErrors(),
        new SuggestSimilarSites(),
        new Shopping(),
        new Rewards(),
        new BuyNowPayLater(),
        new TabOrganization(),
        new CopilotButton(),
        new PreloadNewTabPage(),
        new ProtectedContentIds(),
        new SearchAndSiteSuggestions(),
        new LocalSuggestions(),
        new SearchFilters(),
        new ShareBrowsingData(),
        new AutofillPasswords(),
        new PageContentAccess(),
        new NewTabPageAds(),
        new QuickLinks(),
        new Feed(),
        .. SearchEngines.For(ChromiumBrowser.Edge),
        new DoNotTrack(ChromiumBrowser.Chrome),
        new BackgroundApps(ChromiumBrowser.Chrome),
        new ImproveSearchSuggestions(),
        new OfferToSavePasswords(ChromiumBrowser.Chrome),
        new SignInAutomatically(),
        new BreachWarnings(),
        new SaveAndFillPayments(ChromiumBrowser.Chrome),
        new AllowSitesToCheckPayments(ChromiumBrowser.Chrome),
        new SaveAndFillAddresses(ChromiumBrowser.Chrome),
        new Location(),
        new PreloadPages(),
        new SignIn(),
        new DefaultEngine(),
        .. SearchEngines.For(ChromiumBrowser.Chrome),
        new GoogleDocsOffline(),
    ];
}
