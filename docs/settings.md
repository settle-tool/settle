<!-- Generated from the schemas by the tests. Do not edit it; see "Schema assembly" in DESIGN.md. -->
# Settings

Every key that a settings file can have, by file type. This is a reference, not a list of recommendations: some of these settings turn off security protections, and `false` under `apps` uninstalls an app along with its data. Name only the settings you want to change.

A dot separates the levels of a key: `taskbar.search` is written as `"taskbar": { "search": "iconOnly" }`. The [README](../README.md) explains how to write and apply a file, and [DESIGN.md](../DESIGN.md#unsupported-settings) lists settings that settle cannot support.

## windows-machine

| Key | Values | What it sets |
|---|---|---|
| `locationServices` | `true`, `false` | Whether Windows, and the apps that its users allow, can use this PC's location. settle checks this but cannot change it, so it lists the steps. |

### desktopShortcuts

Which browsers have their shortcut on the shared desktop, which every account sees together with its own. `desktopShortcuts` in a windows-user file covers the account's own desktop. settle deletes a shortcut directly, and copies the one that Start has for every account to bring it back; the copy has its original name and may be in another place on the desktop.

| Key | Values | What it sets |
|---|---|---|
| `desktopShortcuts.googleChrome` | `true`, `false` | Whether Google Chrome has its shortcut on the shared desktop. A Chrome that one account installed only for itself does not count, nor does a shortcut that Chrome made for one of its profiles. |
| `desktopShortcuts.microsoftEdge` | `true`, `false` | Whether Microsoft Edge has its shortcut on the shared desktop. |

### diagnosticData

What this PC tells Microsoft about how it is used.

| Key | Values | What it sets |
|---|---|---|
| `diagnosticData.optional` | `true`, `false` | Whether Windows sends Microsoft optional diagnostic data, about the websites you browse, how you use apps and features, and errors. Windows always sends the data it requires. |

### newUserAccounts

What accounts created on this PC from now on start with. Accounts that exist already keep their own settings.

### newUserAccounts.inputLanguageHotkeys

The key combinations that switch between input languages, and between the keyboard layouts of one language, in new accounts until they choose their own. Each existing account has its own in `inputLanguageHotkeys` in a `windows-user` file, and the welcome screen in `systemAccounts.inputLanguageHotkeys`. One combination can switch only one of them.

| Key | Values | What it sets |
|---|---|---|
| `newUserAccounts.inputLanguageHotkeys.switchInputLanguage` | `false`, `"leftAltShift"`, `"ctrlShift"`, `"graveAccent"` | The key combination that switches between input languages in new accounts: none (`false`), Left Alt + Shift (`"leftAltShift"`), Ctrl + Shift (`"ctrlShift"`), or the grave accent key (`"graveAccent"`). |
| `newUserAccounts.inputLanguageHotkeys.switchKeyboardLayout` | `false`, `"leftAltShift"`, `"ctrlShift"`, `"graveAccent"` | The key combination that switches between the keyboard layouts of the current input language in new accounts: none (`false`), Left Alt + Shift (`"leftAltShift"`), Ctrl + Shift (`"ctrlShift"`), or the grave accent key (`"graveAccent"`). |

### newUserAccounts.regionalFormat

How new accounts write dates and times until they choose their own formats. Each existing account has its formats in `regionalFormat` in a `windows-user` file, and the welcome screen and Windows services in `systemAccounts.regionalFormat`.

| Key | Values | What it sets |
|---|---|---|
| `newUserAccounts.regionalFormat.longDate` | Text, such as `"dddd, dd MMMM yyyy"` | The long date format, for example `dddd, dd MMMM yyyy`. `d` and `dd` are the day, `ddd` and `dddd` the day of the week, `M` to `MMMM` the month, and `yy` and `yyyy` the year. Put other text in 'single quotes'. |
| `newUserAccounts.regionalFormat.longTime` | Text, such as `"HH:mm:ss"` | The long time format, for example `HH:mm:ss`. `h` is the hour on a 12-hour clock and `H` on a 24-hour clock, `m` is minutes, `s` is seconds, and `tt` is AM or PM. Doubled letters add a leading zero. Put other text in 'single quotes'. |
| `newUserAccounts.regionalFormat.shortDate` | Text, such as `"yyyy-MM-dd"` | The short date format, for example `yyyy-MM-dd`. `d` and `dd` are the day, `ddd` and `dddd` the day of the week, `M` to `MMMM` the month, and `yy` and `yyyy` the year. Put other text in 'single quotes'. |
| `newUserAccounts.regionalFormat.shortTime` | Text, such as `"HH:mm"` | The short time format, for example `HH:mm`. `h` is the hour on a 12-hour clock and `H` on a 24-hour clock, `m` is minutes, and `tt` is AM or PM. Doubled letters add a leading zero. Put other text in 'single quotes'. |

### optionalFeatures

Which optional features (features on demand) this PC has, from Settings, System, Optional features. settle removes one directly, and adds one by downloading it from Windows Update or from the source a policy sets. If the download fails, settle lists the steps instead. Windows may need a restart to finish; settle never restarts it, but says so on every run until it has restarted.

| Key | Values | What it sets |
|---|---|---|
| `optionalFeatures.extendedThemeContent` | `true`, `false` | Whether this PC has Extended Theme Content: the extra desktop backgrounds that some themes use. |
| `optionalFeatures.facialRecognition` | `true`, `false` | Whether this PC has Facial Recognition (Windows Hello): signing in with your face through Windows Hello. |
| `optionalFeatures.internetExplorerMode` | `true`, `false` | Whether this PC has Internet Explorer mode: Internet Explorer mode in Microsoft Edge. |
| `optionalFeatures.mathRecognizer` | `true`, `false` | Whether this PC has Math Recognizer: recognizing handwritten math, as in the Math Input Panel. |
| `optionalFeatures.printManagement` | `true`, `false` | Whether this PC has Print Management: the Print Management console. |
| `optionalFeatures.stepsRecorder` | `true`, `false` | Whether this PC has Steps Recorder: Steps Recorder, which Microsoft has deprecated. |
| `optionalFeatures.vbscript` | `true`, `false` | Whether this PC has VBSCRIPT: the engine that runs .vbs files, which Microsoft has deprecated. Some old installers and scripts need it. |
| `optionalFeatures.windowsMediaPlayerLegacy` | `true`, `false` | Whether this PC has Windows Media Player Legacy: the old Windows Media Player, not the Media Player app. |
| `optionalFeatures.windowsPowerShellIse` | `true`, `false` | Whether this PC has Windows PowerShell ISE: the Windows PowerShell Integrated Scripting Environment. |

### startupApps

Which apps start when someone signs in to this PC.

| Key | Values | What it sets |
|---|---|---|
| `startupApps.windowsSecurityNotificationIcon` | `true`, `false` | Whether the Windows Security icon starts with Windows and appears near the taskbar clock. An icon that is already there stays until you sign out. |

### systemAccounts

Settings of the welcome screen and of the accounts that Windows services run as.

### systemAccounts.inputLanguageHotkeys

The key combinations that switch between input languages, and between the keyboard layouts of one language, on the welcome screen. Each of your own accounts has its own, in `inputLanguageHotkeys` in a `windows-user` file. One combination can switch only one of them.

| Key | Values | What it sets |
|---|---|---|
| `systemAccounts.inputLanguageHotkeys.switchInputLanguage` | `false`, `"leftAltShift"`, `"ctrlShift"`, `"graveAccent"` | The key combination that switches between input languages on the welcome screen: none (`false`), Left Alt + Shift (`"leftAltShift"`), Ctrl + Shift (`"ctrlShift"`), or the grave accent key (`"graveAccent"`). |
| `systemAccounts.inputLanguageHotkeys.switchKeyboardLayout` | `false`, `"leftAltShift"`, `"ctrlShift"`, `"graveAccent"` | The key combination that switches between the keyboard layouts of the current input language on the welcome screen: none (`false`), Left Alt + Shift (`"leftAltShift"`), Ctrl + Shift (`"ctrlShift"`), or the grave accent key (`"graveAccent"`). |

### systemAccounts.regionalFormat

How the welcome screen and Windows services write dates and times. Each of your own accounts has its formats in `regionalFormat` in a `windows-user` file. A service that is already running may keep the old formats until it restarts.

| Key | Values | What it sets |
|---|---|---|
| `systemAccounts.regionalFormat.longDate` | Text, such as `"dddd, dd MMMM yyyy"` | The long date format, for example `dddd, dd MMMM yyyy`. `d` and `dd` are the day, `ddd` and `dddd` the day of the week, `M` to `MMMM` the month, and `yy` and `yyyy` the year. Put other text in 'single quotes'. |
| `systemAccounts.regionalFormat.longTime` | Text, such as `"HH:mm:ss"` | The long time format, for example `HH:mm:ss`. `h` is the hour on a 12-hour clock and `H` on a 24-hour clock, `m` is minutes, `s` is seconds, and `tt` is AM or PM. Doubled letters add a leading zero. Put other text in 'single quotes'. |
| `systemAccounts.regionalFormat.shortDate` | Text, such as `"yyyy-MM-dd"` | The short date format, for example `yyyy-MM-dd`. `d` and `dd` are the day, `ddd` and `dddd` the day of the week, `M` to `MMMM` the month, and `yy` and `yyyy` the year. Put other text in 'single quotes'. |
| `systemAccounts.regionalFormat.shortTime` | Text, such as `"HH:mm"` | The short time format, for example `HH:mm`. `h` is the hour on a 12-hour clock and `H` on a 24-hour clock, `m` is minutes, and `tt` is AM or PM. Doubled letters add a leading zero. Put other text in 'single quotes'. |

### windowsFeatures

Which Windows features are turned on, from Control Panel, Programs, Turn Windows features on or off. settle keeps a feature's files when it turns the feature off, so turning it on again needs no download. Windows may need a restart to finish; settle never restarts it, but says so on every run until it has restarted.

| Key | Values | What it sets |
|---|---|---|
| `windowsFeatures.internetPrintingClient` | `true`, `false` | Whether Internet Printing Client is turned on. It is part of Print and Document Services, which settle never turns on; while that is off, settle lists the steps for `true`. |
| `windowsFeatures.mediaFeatures` | `true`, `false` | Whether Media Features is turned on. |
| `windowsFeatures.netFramework4AdvancedServices` | `true`, `false` | Whether .NET Framework 4.8 Advanced Services is turned on. |
| `windowsFeatures.workFoldersClient` | `true`, `false` | Whether Work Folders Client is turned on. |

### windowsSecurity

Settings of the Windows Security app that apply to every account.

| Key | Values | What it sets |
|---|---|---|
| `windowsSecurity.automaticSampleSubmission` | `true`, `false` | Whether Microsoft Defender Antivirus sends samples of suspicious files to Microsoft without asking, unless they are likely to hold personal information. When it is off, Defender asks first.<br><br>PowerShell can also make Defender never send samples or send all of them. Windows Security has no choice for these, so if one is set, settle reports an error and leaves it alone. |
| `windowsSecurity.cloudDeliveredProtection` | `true`, `false` | Whether Microsoft Defender Antivirus checks suspicious files with Microsoft's cloud service, which finds new threats faster and sends Microsoft information about them. |
| `windowsSecurity.informationalNotifications` | `true`, `false` | Whether Windows Security shows notifications that need no action, such as scan results and blocked files. Critical ones always show.<br><br>If only some of the boxes under this switch are checked, settle reports an error and leaves them alone. |

### windowsSecurity.smartScreen

Microsoft Defender SmartScreen, for every account.

| Key | Values | What it sets |
|---|---|---|
| `windowsSecurity.smartScreen.appsAndFiles` | `true`, `false` | Whether Microsoft Defender SmartScreen checks programs and files from the web with Microsoft before they open, and warns about ones that are malicious or that it does not recognize. When it is off, nothing warns that a downloaded program is known to be malicious or is unknown, except antivirus.<br><br>Windows can also be set to block such programs without a way to run them anyway. Windows Security has no choice for this, so if it is set, settle reports an error and leaves it alone. |

### windowsSecurity.warnings

Warnings in the Windows Security app that you can dismiss for every account. `false` means dismissed. Dismissing a warning changes nothing about the protection it is about.

settle checks these but cannot dismiss them, so it lists the steps. Windows Security offers Dismiss only while it shows the warning, and shows one warning under a heading at a time, so dismissing one can reveal the next. Windows stores a dismissal only when it shuts down, so settle notices it after a restart.

| Key | Values | What it sets |
|---|---|---|
| `windowsSecurity.warnings.appsAndFilesSmartScreen` | `true`, `false` | Whether Windows Security warns you while "Check apps and files", which is Microsoft Defender SmartScreen for apps and files, is off. |
| `windowsSecurity.warnings.automaticSampleSubmission` | `true`, `false` | Whether Windows Security warns you while automatic sample submission is off. Once the warning is dismissed, no way to bring it back is known. |
| `windowsSecurity.warnings.cloudDeliveredProtection` | `true`, `false` | Whether Windows Security warns you while cloud-delivered protection is off. Once the warning is dismissed, no way to bring it back is known. |

## windows-user

| Key | Values | What it sets |
|---|---|---|
| `advertisingId` | `true`, `false` | Whether apps get an advertising ID for your account, with which ads can be based on what you do across apps. `false` also deletes the ID you have; if you turn it on again, or restore it, Windows makes a new one. |
| `autoPlay` | `true`, `false` | Whether AutoPlay runs when you insert media or connect a device. |
| `gameMode` | `true`, `false` | Whether Game Mode is on: while you play a game, Windows favors it over what runs in the background. |
| `personalizedOffers` | `true`, `false` | Whether Microsoft may use this PC's diagnostic data to personalize the tips, ads, and recommendations you see. Whether you see any is up to the keys under `ads`. |
| `shareAcrossDevices` | `false`, `"myDevicesOnly"`, `"everyoneNearby"` | Which devices apps on this PC may share with and open apps on: none (`false`), devices signed in to your account (`"myDevicesOnly"`), or any device nearby (`"everyoneNearby"`). |
| `xboxMode` | `true`, `false` | Whether you can switch Windows to XBOX mode, which fills the screen with the Xbox app for playing with a controller. |

### ads

Promotions of products, services, and content from Microsoft and its partners, by where they appear.

| Key | Values | What it sets |
|---|---|---|
| `ads.finishSetup` | `true`, `false` | Whether Windows suggests ways to get the most out of it and to finish setting up this device, such as signing in with a Microsoft account. |
| `ads.lockScreen` | `true`, `false` | Whether the lock screen shows fun facts, tips, tricks, and more over your picture or slideshow. Windows spotlight always shows them, so a file cannot turn them off and choose `"spotlight"` as `lockScreen.background`. |
| `ads.mobileDevices` | `true`, `false` | Whether Windows shows suggestions for using your mobile device with it, which promote Phone Link. |
| `ads.settingsApp` | `true`, `false` | Whether the Settings app shows recommendations and offers. |
| `ads.settingsNotifications` | `true`, `false` | Whether the Settings app shows notifications about your account, such as suggestions to back up this PC or to sign in with a Microsoft account. |
| `ads.share` | `true`, `false` | Whether Windows suggests apps to install where you share a file, photo, or link. |
| `ads.start` | `true`, `false` | Whether Start recommends tips, shortcuts, and new apps. |
| `ads.startPins` | `true`, `false` | Whether Start shows the pins Windows adds during setup for promoted apps that are not installed, such as WhatsApp or LinkedIn, which install when you select them. They change over time, so this covers them all. `false` hides them: settle deletes the list Windows downloads them from and restarts Start's host, which closes Start if it is open. Pins for apps that are installed stay. The pins come back if Windows downloads the list again, which `settle check` reveals. Only Windows can bring them back, so restoring `true` waits until it does; `settle forget windows-user:ads.startPins` stops waiting. |
| `ads.tips` | `true`, `false` | Whether Windows shows notifications with tips and suggestions as you use it. |
| `ads.windowsSecurity` | `true`, `false` | Whether the Windows Security app asks you to set up OneDrive, under "Ransomware protection". `false` means dismissed.<br><br>settle checks this but cannot dismiss it, so it lists the steps. Windows Security offers Dismiss only while it asks. Windows stores the dismissal only when it shuts down, so settle notices it after a restart. Once it is dismissed, no way to bring it back is known. |

### appActions

The apps whose actions Windows recommends for what is on your screen, such as removing a picture's background in Paint.

| Key | Values | What it sets |
|---|---|---|
| `appActions.copilot` | `true`, `false` | Whether Windows recommends actions from Copilot. |
| `appActions.paint` | `true`, `false` | Whether Windows recommends actions from Paint. |
| `appActions.photoViewer` | `true`, `false` | Whether Windows recommends actions from Photo Viewer. |

### appPermissions

What apps may use.

| Key | Values | What it sets |
|---|---|---|
| `appPermissions.unpairedDevices` | `true`, `false` | Whether apps may communicate with wireless devices that are not paired with your PC. settle changes this in the Settings app, so it needs `--allow-uia`. |

### apps

Which of these apps, all of which come with Windows, are installed for your account. `false` uninstalls the app and deletes its data, which restore cannot bring back. settle never installs an app: `true`, and restoring one, lists the steps instead. Other accounts keep the app. Windows, the Store, or another app may install one again later, which check reveals.

| Key | Values | What it sets |
|---|---|---|
| `apps.bing` | `true`, `false` | Whether Microsoft Bing is installed, a package without a window that provides web results to Windows Search. |
| `apps.camera` | `true`, `false` | Whether Camera is installed. |
| `apps.clipchamp` | `true`, `false` | Whether Clipchamp, the video editor, is installed. |
| `apps.clock` | `true`, `false` | Whether Clock is installed, with its alarms, timers, and focus sessions. |
| `apps.copilot` | `true`, `false` | Whether Copilot is installed, the package `Microsoft.MicrosoftOfficeHub`, which has also been called Office and Microsoft 365. The older Copilot app, `Microsoft.Copilot`, does not count. |
| `apps.edgeForGameBar` | `true`, `false` | Whether Edge's widget for Game Bar is installed. Edge itself is not affected. |
| `apps.feedbackHub` | `true`, `false` | Whether Feedback Hub is installed. |
| `apps.gameBar` | `true`, `false` | Whether Game Bar is installed. Without it, Windows may offer to find an app for `ms-gamingoverlay` links when a game or a controller calls for Game Bar; `gameBar.openWithController` turns the controller's button off. |
| `apps.getHelp` | `true`, `false` | Whether Get Help is installed. |
| `apps.mailAndCalendar` | `true`, `false` | Whether Mail and Calendar, which Outlook replaces, is installed. |
| `apps.maps` | `true`, `false` | Whether Maps is installed. Microsoft no longer offers it in the Store. |
| `apps.mediaPlayer` | `true`, `false` | Whether Media Player is installed, the newer app. Windows Media Player Legacy is `optionalFeatures.windowsMediaPlayerLegacy` in `windows-machine`. |
| `apps.news` | `true`, `false` | Whether News is installed. The Widgets board has its own news. |
| `apps.outlook` | `true`, `false` | Whether the new Outlook, which comes with Windows, is installed. Classic Outlook, from Microsoft Office, does not count. |
| `apps.people` | `true`, `false` | Whether People is installed. Microsoft no longer offers it in the Store. |
| `apps.phoneLink` | `true`, `false` | Whether Phone Link is installed. |
| `apps.photos` | `true`, `false` | Whether Photos is installed, the package `Microsoft.OneDrive.Photos`, which OneDrive may install. Photo Viewer, `Microsoft.Windows.Photos`, stays, unlike with `start.pins.photos`, which covers both. |
| `apps.powerAutomate` | `true`, `false` | Whether Power Automate is installed. |
| `apps.quickAssist` | `true`, `false` | Whether Quick Assist is installed. |
| `apps.solitaireAndCasualGames` | `true`, `false` | Whether Solitaire & Casual Games is installed. |
| `apps.soundRecorder` | `true`, `false` | Whether Sound Recorder is installed. |
| `apps.stickyNotes` | `true`, `false` | Whether Sticky Notes is installed. Notes that are not synced are lost with it. |
| `apps.teams` | `true`, `false` | Whether Microsoft Teams is installed. |
| `apps.toDo` | `true`, `false` | Whether Microsoft To Do is installed. |
| `apps.weather` | `true`, `false` | Whether Weather is installed. The Widgets board has its own weather. |
| `apps.xbox` | `true`, `false` | Whether the Xbox app is installed. Xbox Identity Provider, which games use to sign in, stays. |
| `apps.xboxLive` | `true`, `false` | Whether Xbox Live is installed, the package `Microsoft.Xbox.TCUI`, which shows Xbox profiles and invitations inside games. It has no window of its own. |

### desktop

What the desktop shows.

| Key | Values | What it sets |
|---|---|---|
| `desktop.background` | `"spotlight"`, `"picture"`, `"solidColor"` | What the desktop shows behind its icons: pictures from Windows spotlight (`"spotlight"`), your picture (`"picture"`), or only a color (`"solidColor"`). settle does not choose the picture or the color. As in Settings, `"picture"` brings back the last picture you had, or Windows' own if you never chose one.<br><br>settle leaves a slideshow alone, because it could not bring it back; choose another background in Settings first. |

### desktopShortcuts

Which browsers have their shortcut on your own desktop, the one the browser's installer puts there. One on the shared desktop, which every account sees, does not count; `desktopShortcuts` in a windows-machine file covers those. settle deletes a shortcut directly, and copies the browser's shortcut from Start to bring it back; the copy has its original name and may be in another place on the desktop. If OneDrive backs up your desktop, the change reaches your other PCs, so it needs `--allow-sync`.

| Key | Values | What it sets |
|---|---|---|
| `desktopShortcuts.googleChrome` | `true`, `false` | Whether Google Chrome has its shortcut on your own desktop. A shortcut that Chrome made for one of its profiles does not count. |
| `desktopShortcuts.microsoftEdge` | `true`, `false` | Whether Microsoft Edge has its shortcut on your own desktop. |

### diagnosticData

What Windows tells Microsoft about how you use it. `diagnosticData.optional`, for the whole PC, is in the `windows-machine` file type.

| Key | Values | What it sets |
|---|---|---|
| `diagnosticData.inkingAndTyping` | `true`, `false` | Whether Windows sends Microsoft diagnostic data about your inking and typing, to improve how apps recognize and suggest text. `true` takes effect only while the PC sends optional diagnostic data. |

### feedback

When Windows asks for your feedback.

| Key | Values | What it sets |
|---|---|---|
| `feedback.frequency` | `"automatically"`, `"always"`, `"onceADay"`, `"onceAWeek"`, `"never"` | How often Windows asks for your feedback. |

### fileExplorer

Where File Explorer opens, and what its Home page shows.

| Key | Values | What it sets |
|---|---|---|
| `fileExplorer.accountFiles` | `true`, `false` | Whether File Explorer's Home includes files from your Microsoft or work account, such as recent, favorite, and recommended files from Office.com. |
| `fileExplorer.frequentFolders` | `true`, `false` | Whether File Explorer's Home shows folders you use often. |
| `fileExplorer.openTo` | `"home"`, `"thisPc"` | Where a new File Explorer window opens: Home (`"home"`) or This PC (`"thisPc"`). |
| `fileExplorer.recentFiles` | `true`, `false` | Whether File Explorer's Home shows files you used recently. |

### gameBar

Game Bar, the overlay for capturing and playing games.

| Key | Values | What it sets |
|---|---|---|
| `gameBar.openWithController` | `true`, `false` | Whether the Xbox button on a controller opens Game Bar. |

### inputLanguageHotkeys

The key combinations that switch between input languages, and between the keyboard layouts of one language. One combination can switch only one of them. The welcome screen and system accounts have their own, in `systemAccounts.inputLanguageHotkeys` in a `windows-machine` file, and new accounts start with the ones in `newUserAccounts.inputLanguageHotkeys` there.

| Key | Values | What it sets |
|---|---|---|
| `inputLanguageHotkeys.switchInputLanguage` | `false`, `"leftAltShift"`, `"ctrlShift"`, `"graveAccent"` | The key combination that switches between input languages: none (`false`), Left Alt + Shift (`"leftAltShift"`), Ctrl + Shift (`"ctrlShift"`), or the grave accent key (`"graveAccent"`). |
| `inputLanguageHotkeys.switchKeyboardLayout` | `false`, `"leftAltShift"`, `"ctrlShift"`, `"graveAccent"` | The key combination that switches between the keyboard layouts of the current input language: none (`false`), Left Alt + Shift (`"leftAltShift"`), Ctrl + Shift (`"ctrlShift"`), or the grave accent key (`"graveAccent"`). |

### lockScreen

What the lock screen shows.

| Key | Values | What it sets |
|---|---|---|
| `lockScreen.background` | `"spotlight"`, `"picture"`, `"slideshow"` | What the lock screen shows behind the time: pictures from Windows spotlight (`"spotlight"`), your picture (`"picture"`), or a slideshow (`"slideshow"`). settle does not choose the picture or the slideshow's folders; the ones chosen in Settings stay, and a slideshow needs them chosen there once.<br><br>As in Settings, choosing a slideshow also makes the PC lock when it is idle, and leaving it turns that off. |
| `lockScreen.backgroundOnSignInScreen` | `true`, `false` | Whether the sign-in screen shows the lock screen's background too. settle changes this in the Settings app, so it needs `--allow-uia`. |

### lockScreen.widgets

Widgets on the lock screen.

| Key | Values | What it sets |
|---|---|---|
| `lockScreen.widgets.enabled` | `true`, `false` | Whether the lock screen shows widgets. |
| `lockScreen.widgets.weather` | `true`, `false` | Whether the lock screen has the Weather widget. settle can remove it, with `--allow-uia`, but not add it. |

### mobileDevices

Using your phone or tablet with this PC.

| Key | Values | What it sets |
|---|---|---|
| `mobileDevices.access` | `true`, `false` | Whether this PC may use content and features of your mobile devices, such as their photos and camera. `true` does not add a device; you do that in Settings. |

### notifications

Notifications from apps and other senders.

| Key | Values | What it sets |
|---|---|---|
| `notifications.onLockScreen` | `true`, `false` | Whether notifications appear on the lock screen. |
| `notifications.remindersAndVoipCallsOnLockScreen` | `true`, `false` | Whether reminders and incoming calls from calling apps appear on the lock screen. |

### notifications.apps

Which apps and other senders may show notifications. settle can turn a sender off, but only Settings can turn it on again, so for `true`, and to restore it, settle lists the steps.

| Key | Values | What it sets |
|---|---|---|
| `notifications.apps.oneDrive` | `true`, `false` | Whether OneDrive may show notifications. These include its warnings about sync problems. |
| `notifications.apps.phoneLinkSetup` | `true`, `false` | Whether Setup, the part of Phone Link that suggests connecting your phone, may show notifications. Phone Link's other notifications are not affected. |

### regionalFormat

How Windows and apps write dates and times for this account. Changing the account's regional format (its locale) in Settings resets these.

| Key | Values | What it sets |
|---|---|---|
| `regionalFormat.longDate` | Text, such as `"dddd, dd MMMM yyyy"` | The long date format, for example `dddd, dd MMMM yyyy`. `d` and `dd` are the day, `ddd` and `dddd` the day of the week, `M` to `MMMM` the month, and `yy` and `yyyy` the year. Put other text in 'single quotes'. |
| `regionalFormat.longTime` | Text, such as `"HH:mm:ss"` | The long time format, for example `HH:mm:ss`. `h` is the hour on a 12-hour clock and `H` on a 24-hour clock, `m` is minutes, `s` is seconds, and `tt` is AM or PM. Doubled letters add a leading zero. Put other text in 'single quotes'. |
| `regionalFormat.shortDate` | Text, such as `"yyyy-MM-dd"` | The short date format, which the taskbar clock also uses, for example `yyyy-MM-dd`. `d` and `dd` are the day, `ddd` and `dddd` the day of the week, `M` to `MMMM` the month, and `yy` and `yyyy` the year. Put other text in 'single quotes'. |
| `regionalFormat.shortTime` | Text, such as `"HH:mm"` | The short time format, which the taskbar clock also uses, for example `HH:mm`. `h` is the hour on a 12-hour clock and `H` on a 24-hour clock, `m` is minutes, and `tt` is AM or PM. Doubled letters add a leading zero. Put other text in 'single quotes'. |

### resume

Continuing on this PC what you were doing in an app on another device. `taskbar.resume` controls only whether the taskbar shows it.

| Key | Values | What it sets |
|---|---|---|
| `resume.enabled` | `true`, `false` | Whether Resume is on. |

### resume.apps

Which apps can use Resume while it is on.

| Key | Values | What it sets |
|---|---|---|
| `resume.apps.oneDrive` | `true`, `false` | Whether Resume offers files you had open from OneDrive. |

### search

What Windows Search includes in its results.

| Key | Values | What it sets |
|---|---|---|
| `search.deviceHistory` | `true`, `false` | Whether Search keeps your search history on this device to improve its results. |
| `search.microsoftAccountContent` | `true`, `false` | Whether Search includes content from your Microsoft account, such as OneDrive and Outlook. |
| `search.microsoftStore` | `true`, `false` | Whether Search includes results from the Microsoft Store, such as apps that are not installed. |
| `search.web` | `true`, `false` | Whether Search includes results from the web. |
| `search.workOrSchoolContent` | `true`, `false` | Whether Search includes content from your work or school account, such as OneDrive for Business, Outlook, and SharePoint. |

### start

What Start shows.

| Key | Values | What it sets |
|---|---|---|
| `start.accountNotifications` | `true`, `false` | Whether Start shows notifications about your Microsoft account. Some ask you to back up or sign in; others may be about real problems with the account. |
| `start.allAppsView` | `"category"`, `"grid"`, `"list"` | How Start lists all apps: in groups by category (`"category"`), or by name in a grid (`"grid"`) or a list (`"list"`). Start reads the choice only when it starts, so settle restarts Start's host, which closes Start if it is open. |
| `start.recent` | `true`, `false` | Whether Start shows the Recent section, which holds recently added apps (`start.recentlyAddedApps`), recent files, and recommendations (`ads.start`). |
| `start.recentlyAddedApps` | `true`, `false` | Whether Start shows apps you recently installed. |

### start.pins

Which apps are pinned to Start, anywhere in it; settle never moves a pin. List only the pins you want removed. Only Explorer may unpin an app, so settle does it through the app's context menu in an Explorer window it opens, which needs `--allow-uia`. It pins an app from the Microsoft Store directly, and Microsoft Edge through Explorer too, so restoring Edge's pin needs `--allow-uia` as well. An app that is not installed counts as not pinned.

| Key | Values | What it sets |
|---|---|---|
| `start.pins.calculator` | `true`, `false` | Whether Calculator is pinned to Start. |
| `start.pins.clock` | `true`, `false` | Whether Clock is pinned to Start. |
| `start.pins.microsoftEdge` | `true`, `false` | Whether Microsoft Edge is pinned to Start. |
| `start.pins.microsoftStore` | `true`, `false` | Whether Microsoft Store is pinned to Start. |
| `start.pins.outlook` | `true`, `false` | Whether Outlook, the new one that Windows pins, is pinned to Start. Classic Outlook, from Microsoft Office, does not count. |
| `start.pins.paint` | `true`, `false` | Whether Paint is pinned to Start. |
| `start.pins.photos` | `true`, `false` | Whether Photos is pinned to Start: the OneDrive Photos app, or the Photos app of earlier builds, which build 26300 calls Photo Viewer. `false` unpins both, and `true` pins OneDrive Photos where it is installed. |
| `start.pins.snippingTool` | `true`, `false` | Whether Snipping Tool is pinned to Start. |
| `start.pins.solitaireAndCasualGames` | `true`, `false` | Whether Solitaire & Casual Games, formerly Microsoft Solitaire Collection, is pinned to Start. |
| `start.pins.xbox` | `true`, `false` | Whether Xbox is pinned to Start. |

### startupApps

Which apps start when you sign in.

| Key | Values | What it sets |
|---|---|---|
| `startupApps.copilot` | `true`, `false` | Whether Copilot starts when you sign in. Without the app, only `false` is satisfied. |
| `startupApps.microsoftEdge` | `true`, `false` | Whether Microsoft Edge starts in the background when you sign in. Edge's own startup boost switch adds and removes this startup entry; without the entry, only `false` is satisfied. |
| `startupApps.mobileDevices` | `true`, `false` | Whether Mobile devices, the part of Windows that connects to your phone, starts when you sign in. Without it, only `false` is satisfied. |
| `startupApps.oneDrive` | `true`, `false` | Whether OneDrive starts when you sign in. While it is not running, it syncs nothing. OneDrive's own switch, "Start OneDrive when I sign in to Windows", adds and removes this startup entry; without the entry, only `false` is satisfied. |

### taskbar

What the taskbar shows.

| Key | Values | What it sets |
|---|---|---|
| `taskbar.resume` | `true`, `false` | Whether the taskbar offers to continue here what you were doing in an app on another device. `resume.enabled` turns off the feature itself. |
| `taskbar.search` | `false`, `"iconOnly"`, `"iconAndLabel"`, `"box"` | How the taskbar shows Search: not at all (`false`), as an icon (`"iconOnly"`), as an icon and a label (`"iconAndLabel"`), or as a search box (`"box"`). |
| `taskbar.taskView` | `true`, `false` | Whether the taskbar shows the Task view button. |
| `taskbar.widgets` | `true`, `false` | Whether the taskbar shows Widgets. Windows lets only its Settings app change this, so settle needs `--allow-uia`, which lets it open Settings and flip the toggle there. |

### taskbar.pins

Which apps are pinned to the taskbar, anywhere on it; settle never moves a pin. List only the pins you want removed. settle unpins an app directly. Only Explorer may pin one, so settle does that through the app's context menu in an Explorer window it opens, and restoring a pin needs `--allow-uia`. An app that is not installed counts as not pinned.

| Key | Values | What it sets |
|---|---|---|
| `taskbar.pins.copilot` | `true`, `false` | Whether Copilot is pinned to the taskbar: the current app, or the Microsoft Copilot app of earlier builds. `false` unpins both, and `true` pins the current one where it is installed. |
| `taskbar.pins.microsoftEdge` | `true`, `false` | Whether Microsoft Edge is pinned to the taskbar. |
| `taskbar.pins.microsoftStore` | `true`, `false` | Whether Microsoft Store is pinned to the taskbar. |
| `taskbar.pins.outlook` | `true`, `false` | Whether Outlook, the new one that Windows pins, is pinned to the taskbar. Classic Outlook, from Microsoft Office, does not count. |

### windowsSecurity

Settings of the Windows Security app that apply to your account.

| Key | Values | What it sets |
|---|---|---|
| `windowsSecurity.accountProtectionNotifications` | `true`, `false` | Whether Windows Security shows notifications about protecting your account, such as problems with Windows Hello or Dynamic lock.<br><br>If only some of the boxes under this switch are checked, settle reports an error and leaves them alone. |

### windowsSecurity.smartScreen

Microsoft Defender SmartScreen, for your account.

| Key | Values | What it sets |
|---|---|---|
| `windowsSecurity.smartScreen.storeApps` | `true`, `false` | Whether Microsoft Defender SmartScreen checks the web content that Microsoft Store apps use with Microsoft. When it is off, nothing warns you when such an app opens a site reported as phishing or malware. |

### windowsSecurity.warnings

Warnings in the Windows Security app that you can dismiss. `false` means dismissed. Dismissing a warning changes nothing about the protection it is about.

If Windows Security is open, close it and open it again to see the change.

| Key | Values | What it sets |
|---|---|---|
| `windowsSecurity.warnings.edgeSmartScreen` | `true`, `false` | Whether Windows Security warns you while Microsoft Defender SmartScreen for Microsoft Edge is off. |
| `windowsSecurity.warnings.microsoftAccount` | `true`, `false` | Whether Windows Security asks you to sign in with a Microsoft account. |
| `windowsSecurity.warnings.storeAppsSmartScreen` | `true`, `false` | Whether Windows Security warns you while Microsoft Defender SmartScreen for Microsoft Store apps is off. |

## edge

| Key | Values | What it sets |
|---|---|---|
| `browser.backgroundApps` | `true`, `false` | Whether Edge keeps running in the background after its last window closes, so that apps and extensions can keep working. |
| `browser.smartScreen` | `true`, `false` | Whether Microsoft Defender SmartScreen protects you in Edge from sites and downloads reported as phishing or malware, by checking them with Microsoft. It applies to every profile. |
| `browser.startupBoost` | `true`, `false` | Whether Edge starts in the background when you sign in to Windows, and keeps running in the background after you close it, so that it opens faster. While it runs, settle cannot change Edge's other settings. |
| `browser.typoProtection` | `true`, `false` | Whether Edge warns you when you go to a site whose address looks like a mistyped popular one. It applies to every profile. |
| `profile.addresses.saveAndFill` | `true`, `false` | Whether Edge saves addresses and fills them in on forms. |
| `profile.doNotTrack` | `true`, `false` | Whether Edge asks websites not to track you, by sending "Do Not Track" requests. Websites decide whether to honor them. |
| `profile.passwords.autofill` | `true`, `false` | Whether Edge fills in your saved passwords and passkeys. It also sets whether Edge signs in to sites automatically with them, which has no switch of its own. |
| `profile.passwords.offerToSave` | `true`, `false` | Whether Edge offers to save the passwords and passkeys you enter on websites. |
| `profile.payments.saveAndFill` | `true`, `false` | Whether Edge saves payment methods and fills them in on forms. |
| `profile.tabOrganization` | `true`, `false` | Whether Edge suggests how to group your tabs, which sends their titles and addresses to Microsoft. |

### browser.addressBar

The address bar, in every profile.

| Key | Values | What it sets |
|---|---|---|
| `browser.addressBar.searchAndSiteSuggestions` | `true`, `false` | Whether the address bar sends what you type to your search engine to suggest searches and sites. It applies to every profile. |

### profile.addressBar

What the address bar suggests as you type.

| Key | Values | What it sets |
|---|---|---|
| `profile.addressBar.localSuggestions` | `true`, `false` | Whether the address bar suggests pages from your history, favorites, and other data in this profile as you type. |
| `profile.addressBar.searchFilters` | `true`, `false` | Whether the address bar offers filters, such as history or favorites, that limit its suggestions to one kind. |

### profile.ads

Promotions of products, services, and content from Microsoft and its partners, by where they appear.

| Key | Values | What it sets |
|---|---|---|
| `profile.ads.buyNowPayLater` | `true`, `false` | Whether Edge offers to pay later, in installments, when you check out on shopping sites. While Edge syncs settings, settle cannot change it, because sync puts back the account's value and Edge greys out the switch; turning off "Settings" in Edge's sync settings lets settle change it. |
| `profile.ads.newTabPage` | `true`, `false` | Whether the new tab page shows sponsored links, and the other sites Edge suggests, among its quick links. |
| `profile.ads.rewards` | `true`, `false` | Whether Edge shows Microsoft Rewards and earns points for searching and shopping. |
| `profile.ads.shopping` | `true`, `false` | Whether Edge finds coupons, compares prices, and offers cashback on shopping sites. |

### profile.copilot

Copilot, Microsoft's AI assistant, in Edge.

| Key | Values | What it sets |
|---|---|---|
| `profile.copilot.pageContentAccess` | `true`, `false` | Whether Copilot in Edge may read the pages you visit to answer about them. While `showButton` is `false`, Edge greys out the switch for this, so if Edge also syncs its settings, settle may show the button for a moment to change it. |
| `profile.copilot.showButton` | `true`, `false` | Whether Edge shows the Copilot button in its toolbar. |

### profile.navigationErrors

What Edge does when a page cannot be loaded or found.

| Key | Values | What it sets |
|---|---|---|
| `profile.navigationErrors.suggestSimilarSites` | `true`, `false` | Whether Edge suggests similar sites when it cannot find the one you asked for, which sends the address to Microsoft. |
| `profile.navigationErrors.useWebService` | `true`, `false` | Whether Edge uses a web service to help when a page fails to load, which sends the page's address to Microsoft. |

### profile.newTabPage

The page Edge shows when you open a new tab.

| Key | Values | What it sets |
|---|---|---|
| `profile.newTabPage.feed` | `false`, `"compact"`, `"expanded"` | Whether the new tab page shows its feed of news and ads: `false` for no feed, or a `compact` or `expanded` one. |
| `profile.newTabPage.preload` | `true`, `false` | Whether Edge loads the new tab page in the background, so that a new tab opens faster. |
| `profile.newTabPage.quickLinks` | `false`, `"oneRow"`, `"twoRows"` | Whether the new tab page shows quick links to sites under its search box: `false` for none, or `oneRow` or `twoRows` of them. |

### profile.search

Edge's search engines.

| Key | Values | What it sets |
|---|---|---|
| `profile.search.defaultEngine` | `"google"`, `"yahoo"`, `"bing"`, `"yandex"`, `"duckDuckGo"` | The search engine Edge uses when you search from the address bar. Edge protects this choice from other programs, so settle only checks it, and lists the steps to change it. An engine you added yourself cannot be named here. |

### profile.search.engines

The search engines that come with Edge, which you can search from the address bar by their keywords. `false` removes one, which settle does directly. Edge adds the default engine back at once, so settle never removes it; choose another default first. `true` has Edge add back, at its next start, every one of its own engines that is missing, including any a file sets to `false`, which the next run removes again. Until Edge starts, check reports the engine as missing. Which engines Edge offers depends on your country, and one it does not offer cannot become `true`; to find out, settle runs Edge for some seconds without a window and with an empty profile of its own, only when an engine you set to `true` is missing.

| Key | Values | What it sets |
|---|---|---|
| `profile.search.engines.bing` | `true`, `false` | Whether Edge lists Bing among its search engines. |
| `profile.search.engines.duckDuckGo` | `true`, `false` | Whether Edge lists DuckDuckGo among its search engines. |
| `profile.search.engines.google` | `true`, `false` | Whether Edge lists Google among its search engines. |
| `profile.search.engines.yahoo` | `true`, `false` | Whether Edge lists Yahoo! among its search engines. |
| `profile.search.engines.yandex` | `true`, `false` | Whether Edge lists Yandex among its search engines. |

### profile.siteSettings

What websites may do by default, unless you allow or block one of them.

| Key | Values | What it sets |
|---|---|---|
| `profile.siteSettings.protectedContentIds` | `true`, `false` | Whether websites may use identifiers for your device to play protected content, such as streamed films. Windows may need a restart before a change takes effect. |

### profile.windowsIntegration

What Edge shares with Windows.

| Key | Values | What it sets |
|---|---|---|
| `profile.windowsIntegration.shareBrowsingData` | `true`, `false` | Whether Edge shares your browsing data, such as favorites and history, with other Windows features, such as Search. |

## chrome

| Key | Values | What it sets |
|---|---|---|
| `browser.backgroundApps` | `true`, `false` | Whether Chrome keeps running in the background after its last window closes, so that apps and extensions can keep working. |
| `profile.addressBar.improveSearchSuggestions` | `true`, `false` | Whether Chrome sends what you type in the address bar to your search engine, to suggest searches and sites. |
| `profile.addresses.saveAndFill` | `true`, `false` | Whether Chrome saves addresses and fills them in on forms. |
| `profile.doNotTrack` | `true`, `false` | Whether Chrome asks websites not to track you, by sending a "Do Not Track" request with your browsing traffic. Websites decide whether to honor it. |
| `profile.passwords.breachWarnings` | `true`, `false` | Whether Chrome warns you when a password you use has been exposed in a data breach. |
| `profile.passwords.offerToSave` | `true`, `false` | Whether Chrome offers to save the passwords you enter on websites. |
| `profile.passwords.signInAutomatically` | `true`, `false` | Whether Chrome signs you in to websites automatically with the passwords it saved. When off, it asks first. |
| `profile.payments.allowSitesToCheck` | `true`, `false` | Whether websites may check whether you have payment methods saved. |
| `profile.payments.saveAndFill` | `true`, `false` | Whether Chrome saves payment methods and fills them in on forms. |
| `profile.preloadPages` | `false`, `"standard"`, `"extended"` | Whether Chrome loads pages it thinks you will open before you open them: `false` for never, `standard` for some of the pages you visit, or `extended` for more of them, which sends more to Google. |
| `profile.signIn` | `true`, `false` | Whether you can sign in to Chrome with a Google account. Takes effect when Chrome next starts. While someone is signed in, settle leaves turning it off to you, because that signs them out. |

### profile.extensions

Which extensions Chrome has.

| Key | Values | What it sets |
|---|---|---|
| `profile.extensions.googleDocsOffline` | `true`, `false` | Whether Chrome has the Google Docs Offline extension, which it installs in every new profile. An extension that is turned off but not removed counts as `true`. settle removes it through Chrome's own page, which needs `--allow-uia`, and, where you are signed in to Chrome, `--allow-sync`, because extensions sync to your other devices. settle cannot add it, so for `true`, and to restore it after a removal, it lists the steps instead. |

### profile.search

Chrome's search engines.

| Key | Values | What it sets |
|---|---|---|
| `profile.search.defaultEngine` | `"google"`, `"yahoo"`, `"bing"`, `"yandex"`, `"duckDuckGo"`, `"ecosia"`, `"brave"` | The search engine Chrome uses when you search from the address bar. Chrome protects this choice from other programs, so settle only checks it, and lists the steps to change it. |

### profile.search.engines

The search engines that come with Chrome, which you can search from the address bar by their keywords. `false` removes one, which settle does directly. Chrome adds the default engine back at once, so settle never removes it; choose another default first. `true` has Chrome add back, at its next start, every one of its own engines that is missing, including any a file sets to `false`, which the next run removes again. Until Chrome starts, check reports the engine as missing. Which engines Chrome offers depends on your country, and one it does not offer cannot become `true`; to find out, settle runs Chrome for some seconds without a window and with an empty profile of its own, only when an engine you set to `true` is missing.

| Key | Values | What it sets |
|---|---|---|
| `profile.search.engines.bing` | `true`, `false` | Whether Chrome lists Microsoft Bing among its search engines. |
| `profile.search.engines.brave` | `true`, `false` | Whether Chrome lists Brave among its search engines. |
| `profile.search.engines.duckDuckGo` | `true`, `false` | Whether Chrome lists DuckDuckGo among its search engines. |
| `profile.search.engines.ecosia` | `true`, `false` | Whether Chrome lists Ecosia among its search engines. |
| `profile.search.engines.google` | `true`, `false` | Whether Chrome lists Google among its search engines. |
| `profile.search.engines.yahoo` | `true`, `false` | Whether Chrome lists Yahoo! among its search engines. |
| `profile.search.engines.yandex` | `true`, `false` | Whether Chrome lists Yandex among its search engines. |

### profile.siteSettings

What websites may do by default, unless you allow or block one of them.

| Key | Values | What it sets |
|---|---|---|
| `profile.siteSettings.location` | `"ask"`, `"block"` | Whether websites may ask to see your location (`ask`), or are never allowed to (`block`). Sites you allowed or blocked one by one keep their own setting. |
