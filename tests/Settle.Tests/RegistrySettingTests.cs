using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The windows-user settings that are registry values, against an in-memory registry. A state is written as
/// "key name=data, ...", where the key is under HKCU\Software\Microsoft\Windows\CurrentVersion unless it starts with a
/// root, the data is a DWORD, "q" and a QWORD, or "-" for absent.
/// </summary>
public class RegistrySettingTests
{
    const string Toasts = @"Notifications\Settings NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK";
    const string CriticalToasts = @"Notifications\Settings NOC_GLOBAL_SETTING_ALLOW_CRITICAL_TOASTS_ABOVE_LOCK";
    const string LockScreenToasts = "PushNotifications LockScreenToastEnabled";
    const string Siuf = @"HKCU\Software\Microsoft\Siuf\Rules ";
    const string Cdm = "ContentDeliveryManager SubscribedContent-";
    const string Scoobe = "UserProfileEngagement ScoobeSystemSettingEnabled";
    const string Nexus = @"HKCU\Software\Microsoft\GameBar UseNexusForGameBarEnabled";
    const string GameMode = @"HKCU\Software\Microsoft\GameBar AutoGameModeEnabled";
    const string Account = @"HKCU\Software\Microsoft\Windows Defender Security Center\Account protection ";
    const string Dismissed = @"HKCU\Software\Microsoft\Windows Security Health\State ";

    /// <summary>Game Bar's package family.</summary>
    internal const string GameBar = "Microsoft.XboxGamingOverlay_8wekyb3d8bbwe";

    /// <summary>The package family of the platform that draws widgets on the lock screen.</summary>
    internal const string WidgetsPlatform = "Microsoft.WidgetsPlatformRuntime_8wekyb3d8bbwe";

    /// <summary>The Cross Device app's package family.</summary>
    internal const string CrossDevice = "MicrosoftWindows.CrossDevice_cw5n1h2txyewy";

    const string WidgetsRegistration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Personalize_LockScreenWidgetsEnabled";
    const string OneDriveEntry = @"CrossDeviceResume\Configuration\DynamicAppListing\onedrive";
    const string EarlierOneDriveSwitch = @"CrossDeviceResume\Configuration IsOneDriveResumeAllowed";
    const string LockScreenWidgets = "Lock Screen LockScreenWidgetsEnabled";
    const string Dsh = @"SOFTWARE\Policies\Microsoft\Dsh";

    /// <summary>Names OneDrive on Settings' Resume page. Windows Sandbox lacks it.</summary>
    internal static readonly RegistryValueName OneDriveName = new(
        RegistryRoot.CurrentUser, $@"Software\Microsoft\Windows\CurrentVersion\{OneDriveEntry}", "AppName");

    /// <summary>The settings only some builds have, and the HKLM key where those register the setting for the Settings app.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Registrations = new Dictionary<string, string>
    {
        ["search.web"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Search_WebSuggestions",
        ["search.microsoftStore"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Search_StoreSuggestions",
        ["start.recent"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_LayoutOptions_Recent",
        ["start.accountNotifications"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_AccountNotifications",
        ["taskbar.resume"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_DesktopTaskbar_XdrNotification",
        ["resume.enabled"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Toggle_Resume",
        ["ads.share"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_SharedExperiences_SharePromotionalApps",
        ["ads.settingsNotifications"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Privacy_EnableAccountNotificationsInSettings",
        ["ads.mobileDevices"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Device_Phone_MobileOptInToggle",
        ["mobileDevices.access"] = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Device_Phone_CrossDeviceEnabled_NonDialogToggle",
    };

    /// <summary>Each value, and what Windows stores for it, which is what settle writes.</summary>
    public static TheoryData<string, string, string> Written => new()
    {
        { "taskbar.taskView", "true", @"Explorer\Advanced ShowTaskViewButton=1" },
        { "taskbar.taskView", "false", @"Explorer\Advanced ShowTaskViewButton=0" },
        { "taskbar.search", "false", "Search SearchboxTaskbarMode=0" },
        { "taskbar.search", "\"iconOnly\"", "Search SearchboxTaskbarMode=1" },
        { "taskbar.search", "\"box\"", "Search SearchboxTaskbarMode=2" },
        { "taskbar.search", "\"iconAndLabel\"", "Search SearchboxTaskbarMode=3" },
        { "notifications.onLockScreen", "true", $"{Toasts}=-, {LockScreenToasts}=1" },
        { "notifications.onLockScreen", "false", $"{Toasts}=0, {LockScreenToasts}=0" },
        { "notifications.remindersAndVoipCallsOnLockScreen", "true", $"{CriticalToasts}=-" },
        { "notifications.remindersAndVoipCallsOnLockScreen", "false", $"{CriticalToasts}=0" },
        { "start.recentlyAddedApps", "true", "Start ShowRecentList=1" },
        { "start.recentlyAddedApps", "false", "Start ShowRecentList=0" },
        { "ads.start", "true", @"Explorer\Advanced Start_IrisRecommendations=1" },
        { "ads.start", "false", @"Explorer\Advanced Start_IrisRecommendations=0" },
        { "ads.settingsApp", "true", $"{Cdm}338393Enabled=1, {Cdm}353694Enabled=1, {Cdm}353696Enabled=1" },
        { "ads.settingsApp", "false", $"{Cdm}338393Enabled=0, {Cdm}353694Enabled=0, {Cdm}353696Enabled=0" },
        { "ads.tips", "true", $"{Cdm}338389Enabled=1" },
        { "ads.tips", "false", $"{Cdm}338389Enabled=0" },
        { "ads.finishSetup", "true", $"{Scoobe}=1" },
        { "ads.finishSetup", "false", $"{Scoobe}=0" },
        { "gameBar.openWithController", "true", $"{Nexus}=1" },
        { "gameBar.openWithController", "false", $"{Nexus}=0" },
        { "start.recent", "true", "Start ShowRecentSection=1" },
        { "start.recent", "false", "Start ShowRecentSection=0" },
        { "start.accountNotifications", "true", @"Explorer\Advanced Start_AccountNotifications=1" },
        { "start.accountNotifications", "false", @"Explorer\Advanced Start_AccountNotifications=0" },
        { "taskbar.resume", "true", @"Explorer\Advanced IsEnabled=1" },
        { "taskbar.resume", "false", @"Explorer\Advanced IsEnabled=0" },
        { "resume.enabled", "true", @"CrossDeviceResume\Configuration IsResumeAllowed=1" },
        { "resume.enabled", "false", @"CrossDeviceResume\Configuration IsResumeAllowed=0" },
        { "ads.share", "true", "CDP EnablePromotionalAppsForShare=1" },
        { "ads.share", "false", "CDP EnablePromotionalAppsForShare=0" },
        { "gameMode", "true", $"{GameMode}=1" },
        { "gameMode", "false", $"{GameMode}=0" },
        { "personalizedOffers", "true", "Privacy TailoredExperiencesWithDiagnosticDataEnabled=1" },
        { "personalizedOffers", "false", "Privacy TailoredExperiencesWithDiagnosticDataEnabled=0" },
        { "ads.settingsNotifications", "true", @"SystemSettings\AccountNotifications EnableAccountNotifications=1" },
        { "ads.settingsNotifications", "false", @"SystemSettings\AccountNotifications EnableAccountNotifications=0" },
        { "ads.mobileDevices", "true", "Mobility OptedIn=1" },
        { "ads.mobileDevices", "false", "Mobility OptedIn=0" },
        { "mobileDevices.access", "true", "Mobility CrossDeviceEnabled=1" },
        { "mobileDevices.access", "false", "Mobility CrossDeviceEnabled=0" },
        { "resume.apps.oneDrive", "true", $"{OneDriveEntry} IsEnabled=1, {EarlierOneDriveSwitch}=1" },
        { "resume.apps.oneDrive", "false", $"{OneDriveEntry} IsEnabled=0, {EarlierOneDriveSwitch}=0" },
        { "lockScreen.widgets.enabled", "true", $"{LockScreenWidgets}=1" },
        { "lockScreen.widgets.enabled", "false", $"{LockScreenWidgets}=0" },
        { "windowsSecurity.accountProtectionNotifications", "true", $"{Account}DisableNotifications=0, {Account}DisableWindowsHelloNotifications=0, {Account}DisableDynamiclockNotifications=0" },
        { "windowsSecurity.accountProtectionNotifications", "false", $"{Account}DisableNotifications=1, {Account}DisableWindowsHelloNotifications=1, {Account}DisableDynamiclockNotifications=1" },
        { "windowsSecurity.smartScreen.storeApps", "true", "AppHost EnableWebContentEvaluation=1" },
        { "windowsSecurity.smartScreen.storeApps", "false", "AppHost EnableWebContentEvaluation=0" },
        { "windowsSecurity.warnings.microsoftAccount", "true", $"{Dismissed}AccountProtection_MicrosoftAccount_Disconnected=-" },
        { "windowsSecurity.warnings.microsoftAccount", "false", $"{Dismissed}AccountProtection_MicrosoftAccount_Disconnected=0" },
        { "windowsSecurity.warnings.edgeSmartScreen", "true", $"{Dismissed}AppAndBrowser_EdgeSmartScreenOff=-" },
        { "windowsSecurity.warnings.edgeSmartScreen", "false", $"{Dismissed}AppAndBrowser_EdgeSmartScreenOff=0" },
        { "windowsSecurity.warnings.storeAppsSmartScreen", "true", $"{Dismissed}AppAndBrowser_StoreAppsSmartScreenOff=-" },
        { "windowsSecurity.warnings.storeAppsSmartScreen", "false", $"{Dismissed}AppAndBrowser_StoreAppsSmartScreenOff=0" },
        { "search.microsoftAccountContent", "true", "SearchSettings IsMSACloudSearchEnabled=1" },
        { "search.microsoftAccountContent", "false", "SearchSettings IsMSACloudSearchEnabled=0" },
        { "search.workOrSchoolContent", "true", "SearchSettings IsAADCloudSearchEnabled=1" },
        { "search.workOrSchoolContent", "false", "SearchSettings IsAADCloudSearchEnabled=0" },
        { "search.deviceHistory", "true", "SearchSettings IsDeviceSearchHistoryEnabled=1" },
        { "search.deviceHistory", "false", "SearchSettings IsDeviceSearchHistoryEnabled=0" },
        { "search.web", "true", "SearchSettings IsWebSuggestionsEnabled=1" },
        { "search.web", "false", "SearchSettings IsWebSuggestionsEnabled=0" },
        { "search.microsoftStore", "true", "SearchSettings IsStoreSuggestionsEnabled=1" },
        { "search.microsoftStore", "false", "SearchSettings IsStoreSuggestionsEnabled=0" },
        { "fileExplorer.recentFiles", "true", "Explorer ShowRecent=1" },
        { "fileExplorer.recentFiles", "false", "Explorer ShowRecent=0" },
        { "fileExplorer.frequentFolders", "true", "Explorer ShowFrequent=1" },
        { "fileExplorer.frequentFolders", "false", "Explorer ShowFrequent=0" },
        { "fileExplorer.accountFiles", "true", "Explorer ShowCloudFilesInQuickAccess=1" },
        { "fileExplorer.accountFiles", "false", "Explorer ShowCloudFilesInQuickAccess=0" },
        { "fileExplorer.openTo", "\"thisPc\"", @"Explorer\Advanced LaunchTo=1" },
        { "fileExplorer.openTo", "\"home\"", @"Explorer\Advanced LaunchTo=2" },
        { "shareAcrossDevices", "false", "CDP RomeSdkChannelUserAuthzPolicy=0, CDP CdpSessionUserAuthzPolicy=0" },
        { "shareAcrossDevices", "\"myDevicesOnly\"", "CDP RomeSdkChannelUserAuthzPolicy=1, CDP CdpSessionUserAuthzPolicy=1" },
        { "shareAcrossDevices", "\"everyoneNearby\"", "CDP RomeSdkChannelUserAuthzPolicy=2, CDP CdpSessionUserAuthzPolicy=2" },
        { "feedback.frequency", "\"automatically\"", $"{Siuf}NumberOfSIUFInPeriod=-, {Siuf}PeriodInNanoSeconds=-" },
        { "feedback.frequency", "\"always\"", $"{Siuf}NumberOfSIUFInPeriod=-, {Siuf}PeriodInNanoSeconds=q100000000" },
        { "feedback.frequency", "\"onceADay\"", $"{Siuf}NumberOfSIUFInPeriod=1, {Siuf}PeriodInNanoSeconds=q864000000000" },
        { "feedback.frequency", "\"onceAWeek\"", $"{Siuf}NumberOfSIUFInPeriod=1, {Siuf}PeriodInNanoSeconds=q6048000000000" },
        { "feedback.frequency", "\"never\"", $"{Siuf}NumberOfSIUFInPeriod=0, {Siuf}PeriodInNanoSeconds=-" },
    };

    /// <summary>What applies where Windows stores nothing, as on a new account.</summary>
    public static TheoryData<string, string> WhenAbsent => new()
    {
        { "taskbar.taskView", "true" },
        { "notifications.onLockScreen", "true" },
        { "notifications.remindersAndVoipCallsOnLockScreen", "true" },
        { "start.recentlyAddedApps", "true" },
        { "ads.start", "true" },
        { "ads.settingsApp", "true" },
        { "ads.tips", "true" },
        { "ads.finishSetup", "true" },
        { "gameBar.openWithController", "true" },
        { "start.recent", "true" },
        { "start.accountNotifications", "true" },
        { "taskbar.resume", "true" },
        { "resume.enabled", "true" },
        { "ads.share", "true" },
        { "gameMode", "true" },
        { "personalizedOffers", "false" },
        { "ads.settingsNotifications", "true" },
        { "ads.mobileDevices", "false" },
        { "mobileDevices.access", "false" },
        { "resume.apps.oneDrive", "true" },
        { "lockScreen.widgets.enabled", "true" },
        { "windowsSecurity.accountProtectionNotifications", "true" },
        { "windowsSecurity.smartScreen.storeApps", "true" },
        { "windowsSecurity.warnings.microsoftAccount", "true" },
        { "windowsSecurity.warnings.edgeSmartScreen", "true" },
        { "windowsSecurity.warnings.storeAppsSmartScreen", "true" },
        { "search.microsoftAccountContent", "true" },
        { "search.workOrSchoolContent", "true" },
        { "search.deviceHistory", "true" },
        { "search.web", "true" },
        { "search.microsoftStore", "true" },
        { "fileExplorer.recentFiles", "true" },
        { "fileExplorer.frequentFolders", "true" },
        { "fileExplorer.accountFiles", "true" },
        { "fileExplorer.openTo", "\"home\"" },
        { "shareAcrossDevices", "false" },
        { "feedback.frequency", "\"automatically\"" },
    };

    /// <summary>Other states Windows leaves, and the value Settings shows for them.</summary>
    public static TheoryData<string, string, string> AlsoRead => new()
    {
        { "shareAcrossDevices", "false", "CDP RomeSdkChannelUserAuthzPolicy=0" },
        { "resume.apps.oneDrive", "true", $"{OneDriveEntry} IsEnabled=1, {EarlierOneDriveSwitch}=0" },
        { "resume.apps.oneDrive", "false", $"{OneDriveEntry} IsEnabled=0, {EarlierOneDriveSwitch}=1" },
        { "personalizedOffers", "false", "Privacy TailoredExperiencesWithDiagnosticDataEnabled=2" },
        { "ads.settingsApp", "true", $"{Cdm}338393Enabled=0" },
        { "ads.settingsApp", "true", $"{Cdm}338393Enabled=0, {Cdm}353694Enabled=0" },
        { "ads.settingsApp", "true", $"{Cdm}338393Enabled=0, {Cdm}353694Enabled=0, {Cdm}353696Enabled=1" },
        { "ads.settingsApp", "true", $"{Cdm}338393Enabled=1, {Cdm}353694Enabled=0, {Cdm}353696Enabled=0" },
        { "windowsSecurity.accountProtectionNotifications", "true", $"{Account}DisableNotifications=0" },
        { "shareAcrossDevices", "\"myDevicesOnly\"", "CDP RomeSdkChannelUserAuthzPolicy=1" },
        { "shareAcrossDevices", "\"everyoneNearby\"", "CDP RomeSdkChannelUserAuthzPolicy=2" },
    };

    /// <summary>States settle cannot tell the value of.</summary>
    public static TheoryData<string, string> Unreadable => new()
    {
        { "taskbar.taskView", @"Explorer\Advanced ShowTaskViewButton=2" },
        { "taskbar.taskView", @"Explorer\Advanced ShowTaskViewButton=q1" },
        { "taskbar.search", "Search SearchboxTaskbarMode=4" },
        { "notifications.onLockScreen", $"{Toasts}=0" },
        { "notifications.onLockScreen", $"{LockScreenToasts}=0" },
        { "notifications.onLockScreen", $"{Toasts}=0, {LockScreenToasts}=1" },
        { "notifications.onLockScreen", $"{Toasts}=1, {LockScreenToasts}=1" },
        { "notifications.remindersAndVoipCallsOnLockScreen", $"{CriticalToasts}=1" },
        { "fileExplorer.openTo", @"Explorer\Advanced LaunchTo=3" },
        { "search.web", "SearchSettings IsWebSuggestionsEnabled=2" },
        { "search.microsoftStore", "SearchSettings IsStoreSuggestionsEnabled=2" },
        { "ads.settingsApp", $"{Cdm}338393Enabled=0, {Cdm}353694Enabled=0, {Cdm}353696Enabled=2" },
        { "ads.tips", $"{Cdm}338389Enabled=2" },
        { "ads.finishSetup", $"{Scoobe}=2" },
        { "gameBar.openWithController", $"{Nexus}=2" },
        { "start.recent", "Start ShowRecentSection=2" },
        { "start.accountNotifications", @"Explorer\Advanced Start_AccountNotifications=2" },
        { "taskbar.resume", @"Explorer\Advanced IsEnabled=2" },
        { "resume.enabled", @"CrossDeviceResume\Configuration IsResumeAllowed=2" },
        { "ads.share", "CDP EnablePromotionalAppsForShare=2" },
        { "gameMode", $"{GameMode}=2" },
        { "personalizedOffers", "Privacy TailoredExperiencesWithDiagnosticDataEnabled=3" },
        { "ads.settingsNotifications", @"SystemSettings\AccountNotifications EnableAccountNotifications=2" },
        { "ads.mobileDevices", "Mobility OptedIn=2" },
        { "mobileDevices.access", "Mobility CrossDeviceEnabled=2" },
        { "resume.apps.oneDrive", $"{OneDriveEntry} IsEnabled=2" },
        { "lockScreen.widgets.enabled", $"{LockScreenWidgets}=2" },
        { "windowsSecurity.accountProtectionNotifications", $"{Account}DisableNotifications=1" },
        { "windowsSecurity.accountProtectionNotifications", $"{Account}DisableNotifications=0, {Account}DisableWindowsHelloNotifications=1, {Account}DisableDynamiclockNotifications=0" },
        { "windowsSecurity.smartScreen.storeApps", "AppHost EnableWebContentEvaluation=2" },
        { "windowsSecurity.warnings.microsoftAccount", $"{Dismissed}AccountProtection_MicrosoftAccount_Disconnected=1" },
        { "windowsSecurity.warnings.edgeSmartScreen", $"{Dismissed}AppAndBrowser_EdgeSmartScreenOff=1" },
        { "windowsSecurity.warnings.storeAppsSmartScreen", $"{Dismissed}AppAndBrowser_StoreAppsSmartScreenOff=1" },
        { "shareAcrossDevices", "CDP RomeSdkChannelUserAuthzPolicy=0, CDP CdpSessionUserAuthzPolicy=2" },
        { "shareAcrossDevices", "CDP CdpSessionUserAuthzPolicy=0" },
        { "shareAcrossDevices", "CDP RomeSdkChannelUserAuthzPolicy=3" },
        { "feedback.frequency", $"{Siuf}NumberOfSIUFInPeriod=1" },
        { "feedback.frequency", $"{Siuf}PeriodInNanoSeconds=q864000000000" },
        { "feedback.frequency", $"{Siuf}NumberOfSIUFInPeriod=2, {Siuf}PeriodInNanoSeconds=q864000000000" },
        { "feedback.frequency", $"{Siuf}NumberOfSIUFInPeriod=1, {Siuf}PeriodInNanoSeconds=q100000000" },
        { "feedback.frequency", $"{Siuf}PeriodInNanoSeconds=1" },
    };

    const string ExplorerPolicy = @"Software\Policies\Microsoft\Windows\Explorer ";
    const string PushPolicy = @"Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications ";
    const string SearchPolicy = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Search ";
    const string CloudContent = @"Software\Policies\Microsoft\Windows\CloudContent ";

    /// <summary>Policies, and the value each forces.</summary>
    public static TheoryData<string, string, string> Policies => new()
    {
        { "taskbar.taskView", $"HKLM\\{ExplorerPolicy}HideTaskViewButton=1", "false" },
        { "taskbar.taskView", $"HKCU\\{ExplorerPolicy}HideTaskViewButton=1", "false" },
        { "taskbar.search", $"{SearchPolicy}SearchOnTaskbarMode=0", "false" },
        { "taskbar.search", $"{SearchPolicy}SearchOnTaskbarMode=1", "\"iconOnly\"" },
        { "taskbar.search", $"{SearchPolicy}SearchOnTaskbarMode=2", "\"iconAndLabel\"" },
        { "taskbar.search", $"{SearchPolicy}SearchOnTaskbarMode=3", "\"box\"" },
        { "taskbar.search", $"{SearchPolicy}DisableSearch=1", "false" },
        { "start.recentlyAddedApps", $"HKLM\\{ExplorerPolicy}HideRecentlyAddedApps=1", "false" },
        { "start.recentlyAddedApps", $"HKCU\\{ExplorerPolicy}HideRecentlyAddedApps=1", "false" },
        { "shareAcrossDevices", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\System EnableCdp=0", "false" },
        { "feedback.frequency", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection DoNotShowFeedbackNotifications=1", "\"never\"" },
        { "search.microsoftAccountContent", $"{SearchPolicy}AllowCloudSearch=0", "false" },
        { "search.workOrSchoolContent", $"{SearchPolicy}AllowCloudSearch=0", "false" },
        { "search.workOrSchoolContent", $"{SearchPolicy}AllowCloudSearch=1", "true" },
        { "search.web", $"{SearchPolicy}ConnectedSearchUseWeb=0", "false" },
        { "ads.settingsApp", $"HKCU\\{CloudContent}DisableWindowsSpotlightFeatures=1", "false" },
        { "ads.settingsApp", $"HKCU\\{CloudContent}DisableWindowsSpotlightOnSettings=1", "false" },
        { "ads.tips", $"HKCU\\{CloudContent}DisableWindowsSpotlightFeatures=1", "false" },
        { "ads.tips", $"HKLM\\{CloudContent}DisableSoftLanding=1", "false" },
        { "ads.share", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\ShareSheet DisableShareAppPromotions=1", "false" },
        { "start.accountNotifications", @"HKCU\Software\Policies\Microsoft\Windows\CurrentVersion\AccountNotifications DisableAccountNotifications=1", "false" },
        { "personalizedOffers", $"HKCU\\{CloudContent}DisableTailoredExperiencesWithDiagnosticData=1", "false" },
        { "mobileDevices.access", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\System EnableMmx=0", "false" },
        { "lockScreen.widgets.enabled", $@"HKLM\{Dsh} DisableWidgetsOnLockScreen=0", "false" },
        { "lockScreen.widgets.enabled", $@"HKLM\{Dsh} AllowNewsAndInterests=0", "false" },
        { "windowsSecurity.accountProtectionNotifications", @"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Notifications DisableNotifications=1", "false" },
        { "notifications.onLockScreen", $"HKLM\\{PushPolicy}NoToastApplicationNotificationOnLockScreen=1", "false" },
        { "notifications.onLockScreen", $"HKCU\\{PushPolicy}NoToastApplicationNotificationOnLockScreen=1", "false" },
        { "notifications.onLockScreen", $"HKCU\\{PushPolicy}NoToastApplicationNotification=1", "false" },
        { "notifications.remindersAndVoipCallsOnLockScreen", $"HKCU\\{PushPolicy}NoToastApplicationNotification=1", "false" },
        { "fileExplorer.accountFiles", $"HKLM\\{ExplorerPolicy}DisableGraphRecentItems=1", "false" },
    };

    /// <summary>Policy values that leave the setting alone.</summary>
    public static TheoryData<string, string> NoEffect => new()
    {
        { "taskbar.taskView", $"HKLM\\{ExplorerPolicy}HideTaskViewButton=0" },
        { "taskbar.search", $"HKCU\\Software\\Policies\\Microsoft\\Windows\\Windows Search SearchOnTaskbarMode=0" },
        { "taskbar.search", $"{SearchPolicy}DisableSearch=0" },
        { "start.recentlyAddedApps", $"HKLM\\{ExplorerPolicy}HideRecentlyAddedApps=0" },
        { "shareAcrossDevices", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\System EnableCdp=1" },
        { "feedback.frequency", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection DoNotShowFeedbackNotifications=0" },
        { "feedback.frequency", @"HKCU\Software\Policies\Microsoft\Windows\DataCollection DoNotShowFeedbackNotifications=1" },
        { "search.microsoftAccountContent", $"{SearchPolicy}AllowCloudSearch=1" },
        { "search.web", $"{SearchPolicy}ConnectedSearchUseWeb=1" },
        { "ads.settingsApp", $"HKCU\\{CloudContent}DisableWindowsSpotlightOnSettings=0" },
        { "ads.settingsApp", $"HKLM\\{CloudContent}DisableWindowsSpotlightFeatures=1" },
        { "ads.tips", $"HKLM\\{CloudContent}DisableSoftLanding=0" },
        { "ads.tips", $"HKCU\\{CloudContent}DisableSoftLanding=1" },
        { "windowsSecurity.accountProtectionNotifications", @"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Notifications DisableEnhancedNotifications=1" },
        { "windowsSecurity.smartScreen.storeApps", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppHost EnableWebContentEvaluation=0" },
        { "windowsSecurity.smartScreen.storeApps", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\System EnableSmartScreen=0" },
        { "windowsSecurity.warnings.edgeSmartScreen", @"HKLM\SOFTWARE\Microsoft\Windows Security Health\State AppAndBrowser_EdgeSmartScreenOff=0" },
        { "ads.finishSetup", $"HKCU\\{CloudContent}DisableWindowsSpotlightFeatures=1" },
        { "gameBar.openWithController", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR AllowGameDVR=0" },
        { "gameMode", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR AllowAutoGameMode=1" },
        { "gameMode", @"HKCU\Software\Policies\Microsoft\Windows\GameDVR AllowAutoGameMode=0" },
        { "ads.share", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\ShareSheet DisableShareAppPromotions=0" },
        { "start.accountNotifications", @"HKCU\Software\Policies\Microsoft\Windows\CurrentVersion\AccountNotifications DisableAccountNotifications=0" },
        { "personalizedOffers", $"HKCU\\{CloudContent}DisableTailoredExperiencesWithDiagnosticData=0" },
        { "personalizedOffers", $"HKLM\\{CloudContent}DisableTailoredExperiencesWithDiagnosticData=1" },
        { "mobileDevices.access", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\System EnableMmx=1" },
        { "lockScreen.widgets.enabled", $@"HKLM\{Dsh} DisableWidgetsOnLockScreen=1" },
        { "lockScreen.widgets.enabled", $@"HKLM\{Dsh} AllowNewsAndInterests=1" },
        { "lockScreen.widgets.enabled", $@"HKCU\{Dsh} DisableWidgetsOnLockScreen=0" },
        { "ads.share", @"HKCU\Software\Policies\Microsoft\Windows\ShareSheet DisableShareAppPromotions=1" },
        { "start.recent", $"HKLM\\{ExplorerPolicy}HideRecommendedSection=1" },
        { "search.microsoftStore", $"{SearchPolicy}ConnectedSearchUseWeb=0" },
        { "notifications.onLockScreen", $"HKLM\\{PushPolicy}NoToastApplicationNotificationOnLockScreen=0" },
        { "notifications.remindersAndVoipCallsOnLockScreen", $"HKLM\\{PushPolicy}NoToastApplicationNotificationOnLockScreen=1" },
        { "fileExplorer.accountFiles", $"HKLM\\{ExplorerPolicy}DisableGraphRecentItems=0" },
        { "fileExplorer.accountFiles", $"HKCU\\{ExplorerPolicy}DisableGraphRecentItems=1" },
    };

    [Theory]
    [MemberData(nameof(Policies))]
    public void A_policy_forces_its_value(string key, string policy, string forced)
    {
        var satisfied = With(key, forced, policy);
        Assert.Equal(ExitCodes.Success, satisfied.Run("apply", "u.json"));
        Assert.Empty(satisfied.Registry.Changes);

        var other = Written.Select(r => r.Data).First(r => r.Item1 == key && r.Item2 != forced).Item2;
        var conflicting = With(key, other, policy);
        Assert.Equal(ExitCodes.Incomplete, conflicting.Run("apply", "u.json"));
        Assert.Contains($"windows-user:{key}: a policy keeps {other} from taking effect", conflicting.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(conflicting.Registry.Changes);
    }

    [Theory]
    [MemberData(nameof(NoEffect))]
    public void Some_policy_values_have_no_effect(string key, string policy)
    {
        foreach (var value in Written.Select(r => r.Data).Where(r => r.Item1 == key).Select(r => r.Item2).Distinct())
        {
            var env = With(key, value, policy);
            Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
            Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        }
    }

    [Fact]
    public void A_policy_value_settle_does_not_know_is_an_error()
    {
        var env = With("taskbar.taskView", "false", $"HKLM\\{ExplorerPolicy}HideTaskViewButton=2");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains("HideTaskViewButton holds 2; expected", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Policies_that_disagree_keep_either_value_from_taking_effect()
    {
        var env = With("taskbar.search", "false", $"{SearchPolicy}SearchOnTaskbarMode=3, {SearchPolicy}DisableSearch=1");

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Contains("a policy keeps false from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void Apply_stores_what_Windows_stores(string key, string value, string state)
    {
        var env = With(key, value, Other(key, value));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(Parse(state), Stored(env, state));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [MemberData(nameof(AlsoRead))]
    public void Other_states_Windows_leaves_read_as_their_value(string key, string value, string state)
    {
        Assert.Equal(ExitCodes.Success, With(key, value, state).Run("check", "u.json"));
    }

    [Theory]
    [MemberData(nameof(WhenAbsent))]
    public void Absent_storage_reads_as_what_applies(string key, string value)
    {
        var env = With(key, value, "");

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [MemberData(nameof(WhenAbsent))]
    public void Restore_removes_what_settle_wrote_where_nothing_was_stored(string key, string value)
    {
        var other = Written.Select(r => r.Data).First(r => r.Item1 == key && r.Item2 != value);
        var env = With(key, other.Item2, "");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.All(Stored(env, other.Item3), s => Assert.Null(s.Data));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void Restore_puts_back_the_stored_original(string key, string value, string state)
    {
        var original = Other(key, value);
        var env = With(key, value, original);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(Parse(original), Stored(env, original));
        Assert.NotEqual(Parse(original), Parse(state));
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public void Other_data_is_an_error_and_nothing_is_written(string key, string state)
    {
        var value = Written.Select(r => r.Data).First(r => r.Item1 == key).Item2;
        var env = With(key, value, state);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"windows-user:{key}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>A build before these switches may still show the results, so not even false holds there.</summary>
    [Theory]
    [InlineData("search.web", "true")]
    [InlineData("search.web", "false")]
    [InlineData("search.microsoftStore", "true")]
    [InlineData("search.microsoftStore", "false")]
    [InlineData("start.recent", "true")]
    [InlineData("start.recent", "false")]
    [InlineData("start.accountNotifications", "true")]
    [InlineData("start.accountNotifications", "false")]
    [InlineData("taskbar.resume", "true")]
    [InlineData("taskbar.resume", "false")]
    [InlineData("resume.enabled", "true")]
    [InlineData("resume.enabled", "false")]
    [InlineData("ads.share", "true")]
    [InlineData("ads.share", "false")]
    [InlineData("ads.settingsNotifications", "true")]
    [InlineData("ads.settingsNotifications", "false")]
    [InlineData("ads.mobileDevices", "true")]
    [InlineData("ads.mobileDevices", "false")]
    [InlineData("mobileDevices.access", "true")]
    [InlineData("mobileDevices.access", "false")]
    public void A_build_without_the_switch_cannot_take_a_value(string key, string value)
    {
        var env = With(key, value, "", registered: false);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains($"windows-user:{key}: this PC does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>Only the platform draws widgets there, and Settings greys the switch out, off, without it.</summary>
    [Fact]
    public void Without_the_widgets_platform_the_lock_screen_shows_none()
    {
        var off = With("lockScreen.widgets.enabled", "false", "", installed: false);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("lockScreen.widgets.enabled", "true", "", installed: false);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:lockScreen.widgets.enabled: this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(on.Registry.Changes);
    }

    /// <summary>The platform is there for the taskbar too, so an earlier build may show widgets with no switch to stop it.</summary>
    [Fact]
    public void A_build_without_the_switch_for_lock_screen_widgets_cannot_turn_them_off()
    {
        var env = With("lockScreen.widgets.enabled", "false", "", registered: false);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains("windows-user:lockScreen.widgets.enabled: this version of Windows has no switch", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>Windows adds the entry. Without it, an older switch may still decide, so not even false is certain.</summary>
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void Without_its_entry_OneDrive_cannot_take_a_value_for_Resume(string value)
    {
        var env = With("resume.apps.oneDrive", value, "", installed: false);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains("windows-user:resume.apps.oneDrive: this PC does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>Turning it on in Settings installs the app, which settle does not.</summary>
    [Fact]
    public void Without_the_Cross_Device_app_mobile_devices_can_only_lose_access()
    {
        var on = With("mobileDevices.access", "true", "", installed: false);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:mobileDevices.access: needs the Cross Device app", on.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(on.Registry.Changes);

        var off = With("mobileDevices.access", "false", "Mobility CrossDeviceEnabled=1", installed: false);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Equal(Parse("Mobility CrossDeviceEnabled=0"), Stored(off, "Mobility CrossDeviceEnabled=0"));
    }

    [Fact]
    public void Without_Game_Bar_the_controller_cannot_open_it()
    {
        var off = With("gameBar.openWithController", "false", "", installed: false);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Empty(off.Registry.Changes);

        var on = With("gameBar.openWithController", "true", "", installed: false);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:gameBar.openWithController: this PC does not have the feature", on.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(on.Registry.Changes);
    }

    /// <summary>
    /// The policy removes the switch from Settings but not the stored value. Whether it turns Game Mode off everywhere is
    /// unverified, so it only keeps true from taking effect.
    /// </summary>
    [Fact]
    public void A_policy_against_Game_Mode_keeps_only_true_from_taking_effect()
    {
        const string Policy = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR AllowAutoGameMode=0";
        var on = With("gameMode", "true", Policy);
        Assert.Equal(ExitCodes.Incomplete, on.Run("apply", "u.json"));
        Assert.Contains("windows-user:gameMode: a policy keeps true from taking effect", on.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(on.Registry.Changes);

        var off = With("gameMode", "false", Policy);
        Assert.Equal(ExitCodes.Success, off.Run("apply", "u.json"));
        Assert.Equal(Parse($"{GameMode}=0"), Stored(off, $"{GameMode}=0"));
    }

    /// <summary>A state of the same key that stores another value.</summary>
    static string Other(string key, string value) =>
        Written.Select(r => r.Data).First(r => r.Item1 == key && r.Item2 != value).Item3;

    internal static FakeEnvironment With(string key, string value, string state, bool registered = true, bool installed = true)
    {
        var env = new FakeEnvironment();
        if (registered && Registrations.TryGetValue(key, out var registration))
            env.Registry.AddKey(RegistryRoot.LocalMachine, registration);
        if (registered)
            env.Registry.AddKey(RegistryRoot.LocalMachine, WidgetsRegistration);
        if (installed)
        {
            env.Packages.UnionWith([GameBar, WidgetsPlatform, CrossDevice]);
            env.Registry.Set(OneDriveName, new StringData("ResumeOneDrive"));
        }
        foreach (var (name, data) in Parse(state))
        {
            if (data is not null)
                env.Registry.Set(name, data);
        }
        env.Files["u.json"] = $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", {{Json(key, value)}} }""";
        return env;
    }

    /// <summary>A settings file's members that give a dotted key a value.</summary>
    internal static string Json(string key, string value) =>
        key.Split('.').Reverse().Aggregate(value, (inner, part) => $"{{ \"{part}\": {inner} }}")[2..^2];

    static List<(RegistryValueName Name, RegistryData? Data)> Stored(FakeEnvironment env, string state) =>
        [.. Parse(state).Select(s => (s.Name, env.Registry.Read(s.Name)))];

    internal static List<(RegistryValueName Name, RegistryData? Data)> Parse(string state) =>
        [.. state.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(entry =>
        {
            var (path, data) = (entry[..entry.LastIndexOf('=')], entry[(entry.LastIndexOf('=') + 1)..]);
            var (key, name) = (path[..path.LastIndexOf(' ')], path[(path.LastIndexOf(' ') + 1)..]);
            var root = key.StartsWith(@"HKLM\", StringComparison.Ordinal) ? RegistryRoot.LocalMachine : RegistryRoot.CurrentUser;
            key = key.StartsWith(@"HKLM\", StringComparison.Ordinal) || key.StartsWith(@"HKCU\", StringComparison.Ordinal)
                ? key[5..]
                : $@"Software\Microsoft\Windows\CurrentVersion\{key}";
            RegistryData? parsed = data switch
            {
                "-" => null,
                ['q', .. var qword] => new QwordData(ulong.Parse(qword, System.Globalization.CultureInfo.InvariantCulture)),
                _ => new DwordData(uint.Parse(data, System.Globalization.CultureInfo.InvariantCulture)),
            };
            return (new RegistryValueName(root, key, name), parsed);
        })];
}
