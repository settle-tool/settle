# settle — Design

Status: draft from the initial design discussion (December 2026). Decisions below are settled unless listed under [Open questions](#open-questions).

## What settle is

settle applies a sparse, intentional set of settings to Windows and browsers from a JSON file. It replaces hand-maintained setup notes for repeatedly configuring PCs and accounts, for example a household with several PCs, each with several Windows accounts. `settle <file>...` makes the settings so.

The goals are files that are discoverable through JSON schema IntelliSense, a fast and idempotent check, touching only what the file asks for, being honest about what settle cannot do (every setting carries manual steps), and an open-source codebase that others can extend with settings they care about.

The non-goals are equally important. settle does not export full machine state, because files hold only deliberate choices. It does not enforce settings at every logon; it is a one-time configuration tool with no scheduled tasks. It does not use Group Policy or browser policies. It is not a general-purpose configuration engine, so there are no plugins, expressions, variables, or inter-resource dependencies. It is not a package manager: it can remove apps that come with Windows, each named in a fixed list (see [Wanted settings](#appendix-wanted-settings)), but it never installs apps and never removes ones the user or another program installed. Rationale: winget already does that well, and arbitrary apps would mean arbitrary IDs in files, which shape rule 6 excludes.

## Principles

**Absent means don't touch.** settle never writes a value the file did not ask for.

**settle owns its own writes, and nothing else.** While applying, it owns the keys in the file. For restore, it owns exactly the changes it made.

**Settings files are data, never code.** No scripts, hooks, or expressions. Applying someone else's file can only set settings settle already knows about.

**Check never uses UIA.** A setting is supported only if its current value can be read without the UI. This is a deliberate, hard-to-reverse commitment that keeps check fast.

**Explicit beats convenient for anything with user impact.** UIA, sync propagation, and Explorer restarts are opt-in. settle never reboots or signs out; it reports when either is needed.

**Silence on success.** Output appears only when the user needs to act or asks for it.

**Fail safe.** When settle cannot tell whether the desired state holds, that is an error.

**Never fight policy.** When a policy controls a setting, settle reports the conflict or skips it. It never works around a policy.

**Keep the engine dumb.** Signs of generality creep (dependsOn, variables, runtime plugin loading) mean stop and reconsider.

## Relationship to DSC

Microsoft DSC v3 was considered and not adopted. Its configuration document is a list of `{type, properties}` resources, which gives poor IntelliSense compared with a keyed object whose keys are the features. It adds an install dependency, and it is designed for fleet scenarios that settle does not have. settle borrows the get/test/set idea for each setting. Anything further from DSC is adopted only by explicit decision, not to keep migration cheap. Cross-feature coordination in the engine is allowed.

## Files and scopes

There are four file types, each with its own `$schema` URL. settle determines the file type from `$schema`, so no CLI flag is needed.

| File type | Scope | Elevation |
|---|---|---|
| `windows-machine` | Per machine | Must run elevated |
| `windows-user` | Per user | Must run as the account signed in to the session, elevated or not |
| `edge` | Per user: browser-wide settings and the last-used profile | Must run as the account signed in to the session, elevated or not |
| `chrome` | Per user: browser-wide settings and the last-used profile | Must run as the account signed in to the session, elevated or not |

The boundary is the product, not "ships with Windows". Edge and Chrome are separate file types that share one Chromium implementation underneath.

Machine and user scopes stay separate because the main use case is several Windows accounts per PC, each possibly with different user files. User-scope files must not be run as a different account, for example after a standard user enters an admin's credentials at a UAC prompt, because that writes to the admin's own registry hive instead of the target user's. settle compares the process's account with the account signed in to the session and errors when they differ ("This file configures the signed-in account, but settle is running as ADMIN. Run settle without 'Run as administrator'."). Elevation itself is allowed: an admin who approves a UAC prompt keeps the same account and hive, and with UAC disabled an admin cannot run unelevated at all. Processes settle launches in the user's session (an Explorer restart, a browser opened for UIA) start with the shell's unelevated token, because an elevated Explorer or browser is a real harm.

**Platform.** Windows 11 or later. settle refuses to run on earlier builds (below 22000), because no verification records will ever exist for them.

**Schema hosting.** The source lives in `settle-tool/settle`. Schemas are published to the organization's root GitHub Pages site (`https://settle-tool.github.io/schemas/windows-user/v1.json`), which GitHub serves only from a repository named `settle-tool/settle-tool.github.io`. When a release is tagged, a workflow in the source repository pushes the built schemas there with a deploy key, committing as a bot identity; published versions stay in place, so `v1.json` survives once `v2.json` exists. Rationale: release-tag publishing keeps editors from offering keys the released binary rejects; the organization keeps the maintainer's username out of every user's file; and the second repository buys a short URL that every user's file carries forever, for about 15 minutes of one-time setup and a deploy key that never expires. The alternative, Pages from the source repository itself, needs no secret but adds `/settle/` to every URL. The URL is only an identifier: settle embeds its schemas, matches `$schema` exactly against the URLs it knows, and never fetches them.

Schema URLs carry a version (for example `.../schemas/windows-user/v1.json`). Schemas live under `/schemas/` so the rest of the site stays free, for example for a documentation page per file type at `/windows-user/`. Versions are numbers, not dates: a version already guarantees a URL is never reused, and adding keys keeps `v1` current for years, so a year would read as stale. Adding keys is a non-breaking change. Renaming or removing keys is breaking. Because unknown keys are errors, an older settle will reject a file that uses a newer key, so that error message must say a newer version of settle may support the key.

Example user file (`docs/examples/` has a file of each type with every key settle implements, and [Unsupported settings](#unsupported-settings) lists the rest of the original notes):

```json
{
  "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json",
  "autoPlay": false,
  "taskbar": { "search": false, "taskView": false },
  "ads": { "lockScreen": false, "start": false }
}
```

## Settings file shape

Top-level keys are features. These rules keep files readable in IntelliSense and keys stable while Windows moves its UI around.

1. **Features, with an on/off shorthand.** A feature's on/off switch can be written as a scalar: `"autoPlay": false`. This applies only when the setting's UI label names the feature itself (AutoPlay, SmartScreen, Do Not Track), not one behaviour of it ("store my activity history on this device"). A feature with other settings is an object, and its switch, if it has one, is `enabled` in that form. A scalar-only feature can gain the object form later without breaking files. `false` changes only the switch, never the feature's other settings. The CLI, the state file, and output name the switch by the feature path (`autoPlay`) in either form. The shorthand is provisional: revisit it if settings keep straining it.
2. **Nesting follows the feature, not the UI.** Settings move between Control Panel and the Settings app across releases, so keys never name the UI that hosts a setting; manual steps in `x-settle` carry the UI path. At most three levels, not counting the browser files' `browser` and `profile` sections.
3. **No catch-all groups, except `ads`.** Groups like "privacy" are UI grab bags. `ads` is the one deliberate exception, because making promotional toggles easy to find and turn off is a core reason to use settle. Each ad setting lives only under `ads`, named after where the ads appear (`ads.lockScreen`, `ads.start`). A setting belongs there if it promotes a product, service, or content from Microsoft or a partner. There is no `"ads": false` for all of them: after an upgrade that adds an ad setting, the same file would change a setting it never named. The README offers a snippet instead.
4. **Booleans say what is on when true.** No `disable*` or `hide*` keys.
5. **Off is `false`.** If a setting has several "on" choices, its value is `false` or the choice's name (`"search": false`, `"search": "box"`); `true` is invalid there because it doesn't say which. Where no choice means off, values stay words (`"frequency": "never"`, `"location": "block"`).
6. **Known collections are objects of booleans.** Optional features, startup apps, search engines, and extensions are keyed by IDs that settle defines, never arrays or raw system identifiers. Files stay sparse, each item restores on its own, and a file can target only items settle knows.
7. **Same Chromium preference, same key** in the edge and chrome schemas. Each browser's UI wording goes in the description, so a shared key may not match one browser's label (Edge's "basic info" is `addresses`).
8. **camelCase, with acronyms as words** (`thisPc`, `voip`, `wmic`). Enum values are lowerCamel forms of the UI's option names.

Names avoid version numbers that change (`netFramework4AdvancedServices`, not 4.8) and prefer current branding over guessing at future names (`windowsSecurity`, not `defenderAntivirus`); renames go through schema versions.

**Special accounts** are named sections in the machine file, because users see them as machine settings and changing them needs elevation. `systemAccounts` holds the values that Control Panel's "Copy settings" writes for the welcome screen and system accounts: LocalSystem (whose hive is `HKU\.DEFAULT`), LocalService, and NetworkService. The file holds explicit values; settle never copies from the account running it, because the result would depend on who ran it and check would have nothing to compare against. One key covers all three accounts, as in Control Panel. If they hold different values, settle reports an error and leaves the setting alone, because state keeps one original and could not restore them; "Copy settings" makes them the same. The API that sets regional formats cannot reach these accounts, so settle writes their hives directly, as "Copy settings" does, with the values Windows derives from each format; the fast tier compares those with what Windows derives.

`newUserAccounts` holds the defaults that new accounts start with, the other half of "Copy settings". Windows creates an account's hive as a copy of the Default profile's, so settle loads that hive and writes only the keys the file names; like `systemAccounts`, it never copies from another account. Existing accounts do not change. It starts with `regionalFormat`. Windows rewrites some user settings at first sign-in, so each key is supported only once a new account is seen to keep it. `regionalFormat` is seen kept in a profile that Windows created for a program started with a new account's credentials; a first interactive sign-in is still to be checked in a VM. settle loads the hive under a name of its own in `HKU` only while it reads or writes it, and unloads one that a crashed run left behind; if another program has the hive loaded, that is an error. Rationale: the Default profile's values are state that check can read, so this is a setting, not a one-off action.

**No one-off actions.** Every setting has a state that check can read. Clearing activity history, search history, or File Explorer history is not a setting, so settle does not do it.

**Scope follows storage, not where the notes put it.** Every account, including the system accounts, has its own regional format and input language hotkeys. The user file sets the current user's; the machine file's `systemAccounts` section sets the system accounts', and its `newUserAccounts` section sets what new accounts start with. The original notes set them in the machine pass only because of the "Copy settings" step. Each setting's scope is confirmed with Process Monitor when it is implemented. Moving a setting between file types is free until v1 schemas are published, and breaking afterwards.

## Semantics

**Validation.** Every file in a run is validated before anything changes. Files are strict JSON: comments, trailing commas, and duplicate keys are errors, so every editor and tool reads a file the same way. Unknown keys are errors. The code validates at runtime: each setting declares its value type, and settle walks the document itself, with no JSON Schema library in the binary. The schema exists for editors, and tests keep the two in sync. Rationale: good error messages matter, generic schema errors ("does not match oneOf") are poor for the scalar-or-object shorthand, and rules that span keys need code anyway. Schemas use draft-07 for the widest editor support; revisit if it gets in the way. A text value declares its pattern and maximum length in the code and in the schema, and a test keeps them equal. settle checks the text itself because Windows may not: it accepts `banana` as a time format.

**Feature absence.** Each setting has an explicit presence probe; absence is never inferred from missing storage. Each setting declares which of its values absence satisfies, usually only the "off" value. The default is that absence satisfies nothing. A satisfied value on a machine without the feature is a silent success (for example `widgets: off` where there are no widgets). An unsatisfiable value is reported and exits 1, like a policy conflict: the file is valid, but this PC cannot take the value. A value can also be unsatisfiable on a PC that has the feature, such as removing a browser's default search engine; settle then says what the user must change first. If the feature exists but its storage moved, that is an "unsupported on this build" error, not absence. A feature that moves elsewhere in a future build gets a new setting at its new location.

**No `default` value.** Files use explicit values only. Defaults vary by edition, build, OEM image, region, and upgrade path, and cannot be verified comprehensively. Instead, the docs show the stock values recorded from verification runs on clean installs, so users who want stock behavior can copy the value.

**Child settings.** When a parent toggle is off and the UI greys out its children, check reports and apply writes each child's stored value, which is what takes effect when the parent is turned back on. Policy is different: there the effective value counts, as described next.

**Effective state and policy.** Getters report the effective state, including whether a policy controls the setting. If the effective value matches the file, the setting is satisfied regardless of why, and settle writes nothing. If a policy forces a different value, that is an error, because writing the preference would succeed without taking effect. With `--skip-policy-controlled`, such settings are skipped instead (listed with `-v`, exit 0). This lets one file work both on personal machines and on managed ones such as a work PC. When a policy later stops controlling a setting, the next run applies it. If a policy that happened to match is removed, the underlying preference may differ; check reports that drift, and re-running fixes it.

A policy may only partly control a setting, as AutoPlay's per-drive-type policy does. Then it conflicts with the value it keeps from fully taking effect (`autoPlay: true` when any drive type is blocked), but it satisfies the other value only if it certainly forces it everywhere. When a policy can be set in two places and which one wins is unverified, it counts as forcing a value only if every place that sets it agrees. Rationale: fail safe, since the alternatives either claim a setting works when it may not, or skip writing a preference that matters once the policy goes away.

A policy may also freeze a setting at its current value, as the policy against user overrides does for regional formats. Then the current value counts as the one the policy forces.

A policy value whose effect settle does not know (a 2 where the policy documents 0 and 1) is an error, like an unreadable stored value. Rationale: guessing could report a setting as satisfied, or as blocked, when it is neither.

## CLI

| Command | Meaning |
|---|---|
| `settle <file>...` | Same as `settle apply <file>...` |
| `settle apply <file>...` | Make the files' settings so |
| `settle check <file>...` | Report drift; change nothing; never uses UIA |
| `settle restore` | Return settle-changed settings in this scope to their pre-settle values |
| `settle restore --force <key>` | Restore one key even if it changed since settle wrote it |
| `settle forget <key>` | Keep the current value and stop tracking the key's original |
| `settle forget --all` | Stop tracking all originals in this scope (changes no settings; `--all` must be explicit) |

**Several files.** apply and check take one or more files, because settings are split across file types and a PC is usually set up with several at once. The files form one run: one read pass, one write pass, one exit code, and each precondition evaluated at most once. Files run in argument order. Two files may share a file type (a household's `base-user.json` and `alice-user.json`), but setting the same key in two files is an error even when the values agree, so every key has exactly one source; this can be relaxed later without breaking files. Every file's execution context must hold, so a machine file and a user file run together only when the signed-in account is an admin running elevated; otherwise they run separately.

Flags: `--allow-uia`, `--allow-sync`, `--allow-browser-close`, `--skip-policy-controlled`, `-v`, and `--json` (later). Opt-in flags for actions with user impact all use the `--allow-*` pattern. A flag arrives with the first setting that needs it: none has needed an Explorer restart so far, so `--allow-explorer-restart` does not exist yet. A flag that does not apply to the command is an error (`settle check --allow-uia`). `--help` and `--version` work as usual.

**Key qualification.** A key is written `<fileType>:<path>`, where the path follows the file's own nesting, including a browser file's `browser` or `profile` section:

```powershell
settle forget windows-user:autoPlay
settle restore --force chrome:profile.doNotTrack
settle forget autoPlay        # accepted: only one file type in this scope has it
```

An unqualified key is accepted when exactly one file type in the scope has it; an ambiguous one is an error listing the candidates. The state file and output always use the qualified form, so a key can be pasted from output into a command. Windows file names cannot contain colons, so qualified keys never collide with file arguments.

**Argument parsing.** Subcommand names always win; `settle ./check` forces a file named `check`. When the first argument is not a subcommand, every argument is a file to apply. A file that does not exist is reported, and when the word is close to a subcommand, suggests it ("did you mean `settle check`?"). Extensionless files work, which matters for a possible future Linux version.

**Exit codes.**

| Code | Meaning |
|---|---|
| 0 | Everything is in the desired state |
| 1 | Drift found by check, or apply or restore did not fully complete (UIA needed, browser running, sync not allowed, policy conflict without `--skip-policy-controlled`, a value that needs a feature this PC lacks, restore conflict) |
| 2 | Invalid file or unexpected failure |

**Output.** Silent on success. Actionable items go to stderr even without `-v`: a restart of Windows, a sign-out, or an Explorer restart is needed, settings that need UIA (with their manual steps), unsatisfiable settings, policy conflicts, sync blocks, and restore conflicts. A needed restart, sign-out, or Explorer restart alone leaves the exit code at 0, and every run says it again until it has happened: a change that waits for it counts as made. Rationale: exit 1 means "fix something and run again", and running again first would change nothing. `-v` lists each change with its old and new values. Results are a structured internal model from day one, so `-v` and `--json` are serializers over it.

## Apply flow

1. Parse and validate every file.
2. Verify the execution context (elevation and session) for every file's type.
3. Read pass: read each setting's effective state and skip the ones already satisfied. Each unsatisfied setting requests its preconditions on demand (browser running, sync on, UIA needed, policy control). Each precondition is evaluated at most once and cached. All preconditions are therefore known before the first write, but a fully satisfied file never pays for them; for example, it never checks whether the browser is running.
4. Write, recording original values (see [Restore](#original-values-and-restore)). Direct writes come first, while settle holds the browsers closed; then it lets go, so that a browser can start for the UIA writes.
5. Aggregate side effects and report them. settle does not restart Explorer; the first setting that needs that adds an opt-in `--allow-explorer-restart`.

Partial apply after a runtime failure is accepted. Applying is idempotent, so fixing the cause and re-running is the recovery. There is no generic re-read after writing; the effective-state getters and the UI verification tier cover the real failure modes.

## Write paths and manual steps

Each setting's write path is `direct`, `uia`, or `manual`. Prefer `direct` wherever possible, then `uia`; `manual` is the last resort, and the setting's `x-settle` says why. Automating settings is the point of settle. When Windows has an API for a setting, the direct path uses it rather than writing the registry value behind it. For regional formats, a registry write would leave the values Windows derives from a format stale, and would take effect despite a policy that makes the API refuse. The write path can differ by direction or value: removing Google Docs Offline from Chrome needs UIA while adding it again is manual.

A setting whose current value cannot be read without the UI is not a settle setting. The docs keep a list of known unsupported settings with the reasons, so nobody re-investigates them.

Without `--allow-uia`, apply performs everything else, then exits 1 listing the UIA settings with their manual steps. The message names the flag. Manual-only settings are always listed with their steps. Examples include settings behind OS re-authentication (secure-desktop prompts cannot be automated).

A `uia` change runs like this: settle opens the page, finds the control by its `automationId`, waits until it is enabled and shows the state settle read, operates it through a UI Automation pattern, and waits until the stored value has changed. It then closes the app, unless it was already open. It never sends keystrokes or mouse clicks, which could land in whatever the user is doing. If any of this fails, apply says why, lists the manual steps, and exits 1; the other settings are still applied. Rationale: a moved control or a changed page is something the user can work around now, and the stored value is the only proof that the control did its job.

An elevated settle starts these programs with a copy of the shell's token; otherwise settle's own token is already unelevated. Making the shell the parent process gives a program the same token, but Chrome then cannot start its sandboxed processes and exits (observed in version 159).

The path depends on the value where that avoids the UI. `taskbar.widgets` shows why: Windows blocks writing its registry value but allows deleting it, so restoring an original "absent" is direct, while `true` and `false` are `uia`.

Restoring can therefore need more than applying did. After settle removes an extension, restore lists the steps to add it again, exits 1, and keeps the entry until the extension is back. Rationale: the original is still what the user would want, and `settle forget` is there if not.

**Windows components.** `optionalFeatures` (capabilities, which Settings adds and removes) and `windowsFeatures` (optional features, which "Turn Windows features on or off" turns on and off) share one implementation over the DISM API, the one dism.exe and Settings use. A key names one component: a feature by its name, a capability by the part of its name before the version (`~~~~0.0.1.0`), and facial recognition by `Hello.Face.`, because its name carries a build number; more than one match is an error. settle reads features one by one, because listing them all took 9 seconds on a build 26300 PC and reading one took 0.2; capabilities are listed, because their full names are not known beforehand. A run keeps one DISM session open, because each new one took about 2.5 seconds to load the servicing data. Both directions are `direct`. Turning a feature off keeps its files, so turning it on again, restore included, never downloads. Removing a capability deletes its files, so adding it, or restoring it, downloads it from Windows Update or from the source the "optional component installation and component repair" policy sets, with no flag: the file or the state asks for it explicitly, and a download is not a side effect like UIA or sync. If the download fails, settle lists the manual steps and exits 1, and restore keeps the entry until the capability is back. settle never turns on a parent feature the file does not name: while Print and Document Services is off, `internetPrintingClient: true` lists its steps. When a parent is turned off, Windows turns off its children too, which check reveals. A component in a pending state counts as the value it is heading to, and settle reports the needed restart (see [Output](#cli)). On build 26300, DISM reported a feature that waited only because its files were in use as off, with nothing pending, so for features settle also looks for the name under `PackagesPending` in the `Component Based Servicing` key, in packages that DISM changed. That key lists every feature of a waiting package, so settle can also name one that did not change, which the same restart clears. The component-source policy and WSUS decide where a download comes from, not the state, so they are not policy conflicts. Windows Sandbox cannot service components at all (DISM, `Get-WindowsOptionalFeature`, and `Win32_OptionalFeature` fail there with 0x800F0831), so their fast tier runs on CI's Windows 11 runner.

Apply lists a manual setting only when its value differs, names the browser profile the steps are for, and writes no state, because settle changed nothing that restore could put back. The steps come from the schemas in the binary, so they have one source. A boolean may have steps for each value instead of one set: removing a browser extension and adding it again are done in different places.

Manual steps hold the UI path and the `ms-settings:` URI when one exists, are tagged with the builds they were verified on, and are English-only in v1. They enable a possible future walkthrough mode that opens each page and tells the user what to change.

Beside the steps, `automationId` records the UI Automation ID of the control they end at, when it has one that is unique on its page. Only an ID seen working is recorded, while the setting is being researched. Rationale: capturing it then costs about a minute, the UI test tier needs it to find the control and keeps it from going stale, and it lets a walkthrough point at the control in any display language. A `uia` setting finds its control by it, except on Edge's settings pages, whose controls have none (see [Browsers](#browsers)); recording one does not make a setting `uia`; the order of preference above stands.

Protected storage uses UIA or manual paths: keys that a driver protects, and the Defender settings that Tamper Protection actually blocks, such as real-time protection. Tamper Protection does not block every Defender setting, whatever the documentation says, so each setting is tried before it gets a path (see Microsoft Defender below). Automating the Windows Security UI may look like malware behavior to Defender, so this deserves caution per setting.

**Microsoft Defender.** `windowsSecurity.cloudDeliveredProtection` and `windowsSecurity.automaticSampleSubmission` are `direct`, through the `Set` and `Remove` methods of Defender's WMI class `MSFT_MpPreference`, which `Set-MpPreference` calls too. settle reads the values from the registry, which any account can, but only Defender's service can write them. Tamper Protection does not block either one, though Microsoft's documentation says it keeps cloud protection on: in Windows Sandbox (build 26100, Defender platform 4.18.26110.10), with Tamper Protection blocking the same call for real-time protection, both values changed. Defender reports success for a change it blocks, and even while its service is stopped, so settle reads the value back after each write and lists the manual steps if it did not change. Where Defender has no value stored, cloud-delivered protection is on and sample submission is off. Defender has two more choices for sample submission, never send and send all, which Windows Security does not offer. settle reports a stored one as an error, because a boolean could not restore it. A policy may set them: never sending counts as `false`, and sending all as `true`. Group Policy wins over device management, and `LocalSettingOverrideSpynetReporting` makes the PC's own value for cloud-delivered protection win over both. Windows Sandbox leaves Defender stopped, but an administrator can start its service without a restart, so the fast tier does that and runs there. Up-to-date signatures, and with them an enforced Tamper Protection, took a network and a restart, so the fast tier does not cover them. Rationale: the WMI class is Microsoft's documented way in, and calling it through COM adds no package.

**Windows Security's notifications.** `windowsSecurity.informationalNotifications` (machine) and `windowsSecurity.accountProtectionNotifications` (user) are the main switches under "Manage notifications" in the Windows Security app. Each sets several values together, one for each box under it as well, so a file has one key for them all. If the boxes were chosen one by one, settle reports an error and leaves them alone. Rationale: a boolean could not restore them, as for sample submission. Account protection is per user, because the switch writes only the account's own key.

**Start's pins.** `start.pins` is a known collection (shape rule 6). `true` means pinned anywhere in Start: settle never reads, sets, or checks a pin's position. Each ID names one app and maps to one or more app user model IDs, which settle matches; it never matches display names, which are localized and not unique (on build 26300, "Photos" is `Microsoft.OneDrive.Photos_8wekyb3d8bbwe!OneDrive.App`, and `Microsoft.Windows.Photos`, the Photos of earlier builds, is "Photo Viewer"). An app counts as pinned when any of its IDs is. `photos` maps to both, OneDrive Photos first, so that `false` removes the Photos pin on every build; on build 26300 it also unpins Photo Viewer. `outlook` maps to new Outlook only (`Microsoft.OutlookForWindows`), the one Windows pins: classic Outlook is another app, which the user installs and pins on purpose. An app that is not installed satisfies `false`, and `true` is unsatisfiable without it. A file lists only the pins it removes. A list of the pins to keep, with everything else unpinned, was rejected: Windows offers no way to list all pins, so check could not read it, and the same file would unpin whatever a later build or the user pins.

Start keeps its pins in `start2.bin`, which Windows encrypts, so settle asks the shell instead. An app's context menu in `shell:AppsFolder` offers the canonical verb `UnpinFromStartScreen` while the app is pinned and `PinToStartScreen` while it can be pinned; settle reads the verbs, not the menu's text. The menu offers neither while Start's host restarts, and also for an app Start will not pin from there, such as Edge once unpinned, so settle asks about Settings too: if Settings has neither verb, Start is not answering, which is an error. Only Explorer may invoke the verbs; from any other process they fail with `E_ACCESSDENIED`, at medium and high integrity alike. So `false` is `uia`: settle opens an Explorer window on `shell:AppsFolder`, selects the app's item through the shell's `IFolderView`, because display names are not unique, opens the item's context menu through `IUIAutomationElement3::ShowContextMenu`, and invokes the menu item whose name is the verb's own text in the display language. `true` is direct for a packaged app, through `StartScreenManager.RequestAddAppListEntryAsync`, which pins another package's app without a prompt, and `uia` for a desktop app such as Edge, through the context menu of whichever place offers to pin it: its item in `shell:AppsFolder`, then its shortcut in Start's Programs folders. There, Windows 11's new context menu opens inside Explorer's window, and its items' IDs are the verbs. Where several of an app's IDs are installed, `true` pins the first. Restore pins an app again the same way. Rationale: direct comes before `uia`, and calling WinRT through raw interface pointers costs about 150 lines and no package. Writing `start2.bin` would mean decrypting a format Windows protects, and the `ConfigureStartPins` policy is a policy, so neither is a write path. The schema's sources hold the evidence.

**The taskbar's pins.** `taskbar.pins` follows `start.pins`: one boolean per app, matched by app user model ID, with no position. It is not in the original notes; the maintainer asked for it. An app's context menu in `shell:AppsFolder` offers the verb `taskbarunpin` while the app is pinned, and nothing about the taskbar otherwise. The verb follows the list that Explorer keeps in the registry, not a running program, so settle need not ask whether Start answers. Unlike Start's verbs, any program may invoke it, so `false` is direct. `true`, and so restoring a pin, is `uia`: only Explorer's own menu for the app's item offers "Pin to taskbar". settle cannot read that command's text from its own copy of the menu, so it finds the command by the text that Windows stores for it (`shell32.dll`, string 5386), in the display language. The API for pinning, `TaskbarManager`, refuses programs without package identity. `copilot` maps to two apps, because Copilot has been both: `Microsoft.MicrosoftOfficeHub`, which build 26300 calls Copilot, and `Microsoft.Copilot`. File Explorer cannot be a key, because its menu never offers the verb, so check could not read it.

**Packaged apps at sign-in.** `startupApps.copilot` and `startupApps.mobileDevices` are startup tasks, which packages declare instead of an entry under `Run`. They are not in the original notes; the maintainer asked for them. Windows keeps each task's state per account, and settle writes what Settings writes: `State`, with `LastDisabledTime` when turning a task off and `UserEnabledStartupOnce` when turning it on. A task with no state yet is on, because both packages declare it so, and Windows keeps a state that settle writes first. Restoring an absent state deletes the task's key, which Windows makes again. An app that was never opened does not start until it is, though its state is on; settle calls that `true`, because it will start once the user opens it, and `false` prevents that. Windows' policies for startup tasks override the state without changing it, and so does `DisableCurrentUserRun`, although its name is about `Run`. `EnableFullTrustStartupTasks` = 1 even starts tasks that the user turned off. The policies for UWP startup tasks have no effect on either app.

**Notifications from single senders.** `notifications.apps` is a known collection (shape rule 6) of senders on Settings' Notifications page. The two keys are not in the original notes; the maintainer asked for them. `false` is direct: Windows follows the stored value at the sender's next notification, even if settle writes it before the sender's first one. `true`, and so restore, is `manual`. Rationale: once Windows has seen a sender off, it keeps it off, whatever another program writes, until Settings turns it on, so a direct write would make check report a change that never happened. It is not `uia`, because settle cannot tell the switches apart: their automation IDs end in a number that changes, by their pattern Phone Link and its Setup share the rest, and their names are localized. The switches need no presence probe, because a stored value counts before the sender exists.

**Windows' own apps.** `apps` is a known collection (shape rule 6) of apps that come with Windows, for the current account only. The list is not in the original notes; the maintainer asked for it. It is fixed, one key per app and package family: settle takes no package names from a file and never installs an app, because it is not a package manager. `false` uninstalls the app through Windows' package API, which needs no administrator rights, and deletes the app's data with it, which restore cannot bring back. `true`, and so restore, is `manual`: settle lists the steps and keeps the entry until the app is back. The steps lead to the Store where its catalog offers the app. For `edgeForGameBar`, `maps`, `people`, `photos`, and `teams` it does not, so there they are a PowerShell command that works only while Windows still has the package's files, which was not observed. A feature update, the Store, or another app may bring an app back (perhaps Edge `edgeForGameBar` and OneDrive `photos`), which check reveals.

An app has the same ID here as in `start.pins`, with one difference: `photos` is only `Microsoft.OneDrive.Photos`. Photo Viewer (`Microsoft.Windows.Photos`) stays. `copilot` is `Microsoft.MicrosoftOfficeHub`, which Windows shows as Copilot. `xboxLive` is `Microsoft.Xbox.TCUI`: the package is called Xbox TCUI, but its app is called Xbox Live. Left out: `Microsoft.Windows.DevHome`, which despite its name is Windows Advanced Settings on build 26300, and so part of Settings; and `Microsoft.XboxIdentityProvider`, with which games sign in. `Microsoft.XboxGameOverlay` (Xbox Game Bar Plugin) and `Microsoft.XboxSpeechToTextOverlay` (Game Speech Window) seem to serve only Game Bar, but nobody asked for them.

Not observed, because Windows Sandbox has none of these apps: once Game Bar is gone, a game or controller that calls for it reportedly makes Windows ask for an app that opens `ms-gamingoverlay` links, which `gameBar.openWithController: false` avoids for the controller; and `bing` provides web results to Windows Search, so removing it may do by itself what `search.web: false` does. settle keeps the two independent, because each reads only its own state.

**Desktop shortcuts.** `desktopShortcuts` is a known collection (shape rule 6) of browsers whose installers put a shortcut on the account's own desktop. It is not in the original notes; the maintainer asked for it. settle recognizes the shortcut by its app user model ID (`MSEdge` or `Chrome`) and the program it opens, never by its file name, which can be localized or changed. A shortcut to a web app has another ID, and one that Chrome made for a profile names the profile, so both are left alone. Rationale: restore could not make those again. `false` deletes the shortcut directly. `true`, and so restore, copies the browser's own shortcut from Start, which has the same ID, program, and icon, and never replaces a file that is there; without one in Start, settle lists the steps. The copy has the name it has in Start and may be in another place on the desktop. If OneDrive holds the desktop, the change reaches the user's other PCs, so it needs `--allow-sync`. The shared desktop (`C:\Users\Public\Desktop`), where Edge puts another copy, belongs to every account: `windows-user` neither reads nor changes it.

**Start's placeholder pins.** `ads.startPins` covers the pins Windows adds during setup for promoted apps that are not installed (on the build 26300 PC: WhatsApp, Adobe Express, and LinkedIn), all at once, because they rotate and per-app IDs would change with them. The pins stay in `start2.bin`; a list that Windows downloads into `CloudStore`, `$$windows.data.placeholdertilecollection`, decides which of them Start shows, and Start's host reads it only when it starts. `true` means the list names an app. An empty list, which Windows leaves in place of a deleted one and a new account starts with, or no list, is `false`. Check reads the list's Bond compact binary format only far enough to count its apps, and anything else is an error. `false` deletes the list, whatever the prefix of its key, which differs between PCs, then ends Start's host, which Explorer starts again; pins for installed apps that the list names, such as Outlook, stay. This hides the pins rather than removing them, so they come back if Windows downloads the list again, which check reveals. Restore is impossible: settle cannot rebuild the list, so restoring `true` is reported like a value that cannot take effect, and the entry stays until Windows fills the list or `settle forget` drops it. Ending the host closes Start if it is open and touches nothing else, so it needs no flag, and settle does not wait for the host to return: Explorer starts it again after each of its first five ends, even six minutes apart, and after that, opening Start starts it. Rationale: removing the pins from `start2.bin` needs Start's own menu, and check could not read the result.

**Start's view of all apps.** `start.allAppsView` (`"category"`, `"grid"`, or `"list"`) is the View choice in Start's All section. It is not in the original notes; the maintainer asked for it. Start stores the choice in `AllAppsViewMode` and reads it only when its host starts, so settle ends the host after writing, with no flag, as for `ads.startPins`. The number is the view's position in the menu, not a fixed code: the `HideCategoryView` policy removes Category, and then 0 means the grid and 1 the list. So while that policy is on, every value is a policy conflict, and settle neither trusts nor writes the number. Rationale: fail safe; mapping the numbers a second way would leave restore with an original that changes meaning when the policy does. A Start menu without the choice is recognized by a switch that Windows registers for the Settings app (`SystemSettings_Start_LayoutOptions_All`), and there no value can take effect; that is untested, because both builds at hand have the choice.

**The lock screen.** `lockScreen.background` is `"spotlight"`, `"picture"`, or `"slideshow"`; the original notes need only the second, and the maintainer chose to offer all three. settle writes what Settings writes, including the copy that the sign-in screen has of two values under `HKLM\...\LogonUI\Creative`, which the account itself may write, because nothing makes that copy after a direct write. It never chooses the picture or the slideshow's folders, so where none were ever chosen, `"slideshow"` cannot take effect, and the message says to choose it in Settings once. Choosing a slideshow also makes an idle PC lock, as in Settings, and leaving it turns that off; whether the user had set that otherwise is outside what restore promises. `ads.lockScreen: false` with `"spotlight"` in the same file is invalid, because Windows spotlight always shows its facts and tips. Rationale: a file should say what the user will see.

**Switches that only Settings can turn.** `lockScreen.backgroundOnSignInScreen` and `appPermissions.unpairedDevices` are `uia` in both directions, though check reads both from the registry. Only SYSTEM may write the first. The second looked like a plain value, but Windows' permission service only records its choice there and ignores what other programs write, as Windows Sandbox showed with the camera's switch, so a direct write would make check report a change that never happened. The sandbox can test neither: it greys out the first, because Windows there is not activated, and hides the second. CI does, on Windows 11 and Windows Server.

**Search's suggested results.** `search.web` and `search.microsoftStore` are the "Web Searches" and "Microsoft Store" switches under "Show suggested search results". They are not in the original notes; the maintainer asked for them. Both are under `search`, not `ads`. Rationale: each is a source of answers to what the user typed, like the account switches beside them, while an ad appears without being asked for. A build without the switches is recognized as for `start.allAppsView`, by what Windows registers for the Settings app. No value can take effect there, not even `false`, because an earlier Search may show those results with no switch to stop it; that is untested, because both builds at hand have the switches.

**The desktop background.** `desktop.background` is `"spotlight"`, `"picture"`, or `"solidColor"`. It is not in the original notes; the maintainer asked for it, because Windows spotlight is on for the desktop on a clean install and `lockScreen.background` covers only the lock screen. As for the lock screen, settle never chooses the picture: `"picture"` brings back the last one the user had, or Windows' own if they never chose one, as Settings does. Letting a file name its picture can come later as an object form, `{ "picture": "<path>" }`, which breaks no file. settle changes the picture through `IDesktopWallpaper`, the documented API, and writes the state of Windows spotlight beside it, because the API alone leaves Windows spotlight on. Explorer notices both at once, so this needs neither the Settings app nor a restart of Explorer. The API returns before Explorer is done, and a change made meanwhile is lost, so settle waits until Windows has stored the picture. It also ignores the policies that grey the choice out in Settings, so settle checks them itself. A slideshow is an error, and settle leaves it alone. Rationale: settle could not restore it, because state keeps only the choice, not its folders. For the same reason, restore brings back one picture for the whole desktop where monitors or virtual desktops had different ones.

## Browsers

**No policies.** Policies need elevation, behave differently from settings made in the UI, and make the browser show "managed by your organization".

**Unprotected preferences.** settle edits the profile's `Preferences` file or databases (search engines live in SQLite) with the browser fully closed, including background and startup-boost processes. If the browser is running, settle fails before writing anything, including other files' settings in the same run. It never ends the browser unasked (see below). Only the preference's own characters in the file change; parsing and rewriting a file the browser owns could alter its numbers, escapes, or layout.

**Detecting a running browser.** A browser holds `User Data\lockfile` for as long as it runs, in the background too. settle takes that file before its first write and keeps it until the last, which proves the browser is closed and makes one started meanwhile wait. Looking for processes instead would leave a gap: with Startup boost, Edge starts again in the background moments after its last window closes. `check` needs no lock; while the browser runs, it reads what the browser last saved, which can be a few seconds old. When the browser is saving a JSON file at that moment, settle tries to read it again for up to two seconds, then reports the error. It lets the browser replace the file meanwhile, but never reads one that is open for writing. Rationale: a save takes a moment, and a half-written file must not be read.

**Ending a browser in the background.** With `--allow-browser-close`, settle ends a browser that has no windows, because it runs only in the background through Startup boost or background apps, then takes its lockfile at once, so a browser started again waits for settle. With a window open, settle still refuses: a window may hold unsaved work, and closing windows one by one loses all but the last on restore. A window counts even when it is minimized or on another virtual desktop. settle finds the browser's processes in its own session by the full path of their program, so another channel of the same browser never counts, and a lockfile held by a process settle cannot see counts as a window. Without the flag, a browser in the background gets a message that names the flag. Rationale: closing a background browser by hand means Task Manager, and one without windows has no pages open; `browser.startupBoost: false` and `browser.backgroundApps: false` keep it from happening again.

**Where profiles are.** settle finds the last-used profile as the browser does, from `profile.last_used` in `Local State`, or `Default` when that is empty. A `UserDataDir` policy moves the profiles, which settle reports as an error rather than reading the wrong folder. A browser counts as installed when its updater records a version for the Stable channel.

**Integrity-protected preferences** (for example search engine, homepage, startup pages) are never edited directly. Such edits appear to succeed but are detected and reset on the next launch. settle never computes integrity hashes, since that is a browser-hijacker technique. These settings use UIA on the browser's settings pages when `--allow-uia` is set, or manual steps otherwise.

**Through the browser's UI.** A UIA change also starts from a closed browser. settle opens the last-used profile at `about:blank`, which tells its own tab from restored ones, then puts the page's address in the address bar and opens the suggestion for that address, because neither browser opens its own pages from its command line. One of the suggestions searches the web for the address, and a page in history whose address starts with it can come first, so settle opens only a suggestion whose English name is the address (followed, for a page in history, by how to remove the suggestion, and in Chrome by its position), and otherwise fails rather than search. It starts both browsers with `--lang=en-US`, which changes the language of that launch only: Chrome 159 and Edge 159 kept the language the user chose. Rationale: the name is all that tells the suggestions apart, and only in a known language; opening a search would send the address to a search engine, and Chrome names suggestions differently in each language. The page has opened when it shows that address, so manual steps record the address the browser shows for a page: Edge 159 opens some older addresses at a new one, such as `edge://settings/content/protectedContent` at `edge://settings/privacy/sitePermissions/allPermissions/protectedContent`, and settle would wait for the old one in vain. It finds the address bar by its class, because its ID differs between Chrome and Edge. On Chrome's pages every control has an ID except the buttons of a confirmation dialog. settle recognizes that dialog by its title, which holds the extension's name as the page shows it or, for a switch, part of the switch's label, and presses the first button; the second cancels, so a wrong guess changes nothing. Edge's pages have no IDs, so settle finds a switch by its English label, the last of its manual steps. None of this depends on the language the user chose. Afterwards settle closes the browser, unless it restored several windows from last time: closing those one by one would lose all but the last. If the browser restores one window, its tabs survive, along with one more for the page settle used.

Removing an extension counts as a change that syncs in any signed-in profile, so it needs `--allow-sync` there. settle does not read Chrome's finer switches for what syncs. Rationale: fail safe; asking for a flag too often is better than removing an extension from other devices unasked.

**File shape and profiles.** A browser file has two sections: `browser` for browser-wide settings (Local State or registry) and `profile` for per-profile settings:

```json
{
  "$schema": "https://settle-tool.github.io/schemas/edge/v1.json",
  "browser": { "startupBoost": false, "backgroundApps": false },
  "profile": { "doNotTrack": true, "tabOrganization": false }
}
```

The `profile` section applies to the profile the browser last used, the way a user file applies to the account running settle. To configure another profile, open it, close the browser, and run settle again; a file meant only for that profile leaves out `browser`. Files never name profiles. settle never creates profiles: on an account where the browser has never run, it tells the user to open and close the browser once. `-v` names the profile settle configured. State identifies profiles by folder, which, unlike the visible name, does not change. `restore` and `forget` act on the browser-wide settings and the last-used profile, as they act on the current user. v1 supports the Stable channel only.

Rationale: targeting by context matches user files, keeps profile names and keywords out of files, and lets one file serve every account in a household. Browser-wide and per-profile settings share one file because, unlike machine and user settings, they run in the same context (unelevated, same session, browser closed); separate file types would be very unbalanced for now. Revisit if that changes.

**No remote debugging protocol**, unless a serious roadblock makes it worth revisiting. Recent Chrome versions ignore remote debugging on the default profile anyway.

**Sync.** Each browser setting records whether it syncs. If sync is on, the setting syncs, and its value would change, apply requires `--allow-sync`, because the change may propagate to the user's other devices. With sync allowed, a remote value may also overwrite the change later. That is documented, by-design behavior the user opted into, and `check` reveals it.

While a Chrome profile syncs, its `Preferences` file holds a second copy of each synced preference under `account_values`, and that copy takes effect. settle reads and writes only the value in effect, so each key still has one stored value and restore returns exactly what settle changed. The browser's own page writes both copies, so after a sign-out the older one can take effect again, which `check` reveals. When restore would remove an account value, it writes the browser's default instead, because the browser would fetch a removed one from the server again. A preference counts as syncing when its account value is in effect, rather than whenever sync is on, because Chrome sends nothing else.

Edge has no account values (observed in version 159). While an Edge profile syncs its settings, it puts the server's value back soon after each launch, so an edit to the file does not last, but a change on Edge's own page does: the browser hands it to sync. Such a setting is therefore `uia` and needs both `--allow-uia` and `--allow-sync`, and a message that lacks both names both. A switch that Edge greys out fails with that reason: `copilot.pageContentAccess` does while the Copilot button is hidden, if sync puts back another value. Whether settle should show the button for a moment to get past that is an [open question](#open-questions). settle first edits the file to the wanted value while Edge is closed, then opens the page and waits until the switch shows another value for a few seconds, which means sync has started and put its value back; a change made before that would be lost (Chromium's source; not observed, because Edge took longer to show the page than sync took to start). It then turns the switch. If no other value appears within 60 seconds, sync already had the wanted value or none, and takes over the one in the file. Several such settings share one launch: settle edits them all in the file, then opens each page in turn, and the 60 seconds count from the launch. Restore works the same way. A switch cannot remove a value, so restoring an original "absent" turns the switch to what absent means, and restore also accepts that value from the user. Only Edge's "Settings" sync switch matters: with it off, the direct edit works. Any signed-in Edge profile whose switch is not clearly off counts as syncing. `check` works either way. Rationale: changing settings is the point of settle, and the user's alternatives, the same switch by hand or giving up settings sync, are worse. Whether Edge's own preferences sync is not in Chromium's source, so each counts as syncing until a signed-in profile shows otherwise; a wrong guess costs a launch, while the other guess would lose an edit silently. A signed-in Edge 159 profile showed that of the first of Edge's own profile keys only `navigationErrors.useWebService` syncs: sync put back its account value within 90 seconds of a launch, while edits to `navigationErrors.suggestSimilarSites`, `ads.shopping`, `ads.rewards`, `tabOrganization`, `newTabPage.preload`, `siteSettings.protectedContentIds`, and `copilot.showButton` survived the same launch, so those are direct. In a second signed-in check, so did edits to `windowsIntegration.shareBrowsingData`, `addressBar.localSuggestions`, and `addressBar.searchFilters`, while `copilot.pageContentAccess`, `passwords.autofill`, and the new tab page's `quickLinks`, `feed`, and `ads.newTabPage` turned out to sync. `ads.buyNowPayLater` syncs, but Edge greys out its switch, signed in or not, so while Edge syncs settings settle cannot change it at all: like a value that needs a feature the PC lacks, a differing value is reported with the current one, and the message says that turning off "Settings" in Edge's sync settings lets settle change it. `check` still reads it. Rationale: the file still shows the value, and only the user should decide to give up settings sync.

**Edge's new tab page.** `newTabPage.quickLinks`, `newTabPage.feed`, and `ads.newTabPage` are chosen on the new tab page itself, a website that keeps the choices in the profile's `ntp.*` preferences. Signed out, or with settings sync off, settle edits them directly. They sync, and Edge's settings pages have no switch for them, so while Edge syncs settings they are `manual`. Rationale: driving a website that Microsoft changes at will would be fragile, and the change is a few clicks. The page goes by the feed's preference only in its custom layout (`ntp.layout_mode` 3); its older layouts each fix the feed (none in 0, compact in 1 and where nothing is stored, expanded in 2). So settle reads the layout first and writes the custom one with the feed, as the page itself does, which changed nothing else on the page. Restoring one of the older layouts brings back the feed it showed, but in the custom layout. The key is `feed`, not the notes' "Content", because the page now calls it that.

**Signing out.** Chrome's `signIn` takes effect at the browser's next start, and turning it off then signs out whoever is signed in. While nobody is signed in, both values are direct: settle writes `signin.allowed_on_next_startup` and its cache `signin.allowed_on_next_startup_cache`, because Chrome goes by a cache that differs for one more start. While someone is signed in, `false` is manual and `true` stays direct, since it signs nobody in or out. Rationale: settle never signs anyone out (see Principles), so there is no flag for it, and Chrome's own page shows what signing out costs better than settle can.

**Search engines.** `profile.search.engines` holds one boolean per built-in engine (shape rule 6), in both browsers. Each engine is a row of the `keywords` table in the profile's `Web Data` database, which settle reads through the SQLite that Windows includes (`winsqlite3.dll`), so the binary carries no database code. An engine is `true` while a row has its ID in the browser's built-in list (`prepopulate_id`). `false` deletes its rows while the browser is closed, and the deletion lasts. Each row holds a hash of its other columns that settle cannot compute, and the browser drops a row whose hashed columns changed, so settle never edits or adds a row. For `true`, settle lowers `Builtin Keyword Version` in the database's `meta` table by one, and at its next launch the browser adds every built-in engine that is missing, as it does after an update that changes its list. This has two side effects, which the schemas document: `true`, restore included, brings back every missing built-in engine, including any that the same file sets to `false`, which the next run removes again; and until the browser starts, check reports the engine as missing. The browser adds its default engine back at once, so for it `false` cannot take effect, like a value that needs a feature the PC lacks, and the message says to choose another default first. An engine the browser does not offer in the user's country never comes back. Check reads `Web Data` while the browser runs too, as the browser last saved it. Search engines sync with the browser's settings, so the keys count as syncing. In a signed-in Edge 159 profile that synced settings, an engine deleted while Edge was closed did not come back from sync within 90 seconds of a launch, and lowering the version brought it back; whether either change reaches the account's other devices was not observed, so the keys still count as syncing. Chrome was not checked signed in. Rationale: the browser re-adds its own engines with the hashes it computes, and restore needs no new kind of original, as putting back the deleted rows would. The alternative was to make restoring an engine impossible, as for `ads.startPins`.

## Original values and restore

settle keeps one state file per file type, `<fileType>.state.json`, in its scope's folder: user scope under `%LOCALAPPDATA%\settle\`, machine scope under `%ProgramData%\settle\` (writable by admins only). For each key settle has changed, it records the original stored value (including "absent") at the first change, and the last value settle wrote. Later applies never overwrite an existing original. State is on by default, because it is the only way back once `default` is gone; an opt-out flag is planned.

Any account can create folders in `%ProgramData%` and add files to ones that others made, so settle creates its machine folder with its own permissions (owned by Administrators, read-only for users) and refuses a folder it did not create that way. Rationale: restore runs elevated and writes what the state file says, so nobody else may write that file.

A state file holds two settings files, `original` and `applied`, each complete with its `$schema`, so the loader validates them like any settings file:

```json
{
  "original": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "taskbar": { "search": "box" } },
  "applied": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": false, "taskbar": { "search": false } }
}
```

`applied` holds only the keys settle wrote, and its keys are the tracked keys. `original` holds their stored values before settle's first write, in file terms; a key missing from it was absent, so no file value for "absent" is needed. Restore puts back the stored value, not just the effective one, so a stored value must map to exactly one file value; settings already treat any other stored form as unreadable. The reverse need not hold: Windows may leave a value in more than one stored form (a clean install stores only one of the two values behind `shareAcrossDevices`, while Settings writes both), and settle reads each as that value but writes only the form Settings writes, so restore may put back the same value in that form. settle writes the state file in one atomic replace before the run's first setting write, so a crash at any point leaves restore correct: a key whose write never happened still holds its original, which restore drops silently. When `applied` is empty, the file is deleted. Browser state is split the same way: browser-wide settings in `edge.state.json`, and each profile's settings in a file named by its folder (`edge.Default.state.json`), which is already a valid file name.

Rationale: reusing the settings file format reuses its validation and keeps one vocabulary for values; one file per file type keeps every state file the same shape, browsers included. One file holding both sections, rather than separate original and applied files, makes recording state a single atomic write; there is no separate state schema, because nobody edits state files by hand. There is no format version: each section's `$schema` versions its values, and an unknown key in the wrapper is an error.

**Which scopes.** `restore` and `forget` act on every scope the same run could apply to: the user scope when settle runs as the signed-in account, and the machine scope when it runs elevated. An elevated admin signed in with the same account therefore restores both, and a key out of reach is an error that says what the run lacks. Rationale: it matches what several files in one `apply` can do, and choosing one scope by elevation would leave the user scope out of reach where UAC is disabled.

`settle restore` writes a key's original value only if the key's current value still equals settle's last-written value, then deletes the entry. Conflicts resolve as follows:

| Current value | Result |
|---|---|
| Equals settle's last-written value | Restored normally |
| Equals the original | Already restored; entry dropped silently |
| Anything else | Conflict reported with all values. Resolve by setting either value by hand, `restore --force <key>`, or `forget <key>` |

Check is required for every setting; restore is not. When settle cannot put a value back itself (for example, a removed browser extension), the setting's `x-settle` carries restore steps or says restore is impossible. `settle restore` lists it with those steps (exit 1) and keeps its entry. Once the user has followed the steps, the next restore finds the original value and drops the entry, as in the table above; `settle forget <key>` drops it without restoring. An original that cannot take effect now, such as a search engine that has since become the default, or Edge's `ads.buyNowPayLater` while Edge syncs settings, is reported with the same message as in apply, and restore keeps its entry until the next run can write it. Restore compares only the key's value, so anything the value does not capture (for example, a reinstalled extension's data, or when a startup app was turned off) is outside what restore promises.

Apply is unconditional, because it acts on explicit current intent. Restore is conditional, because it acts on recorded state that may be stale. The asymmetry is intentional. Restore shares the engine with apply (a write with a per-key precondition), including partial-result reporting and exit codes.

A "track" command was rejected: under these rules it would restore values to what they already are, and it would violate the ownership principle. A sparse `settle snapshot <file>` (current values of the keys in a file, written as a normal settings file) may be added later if a need appears.

## Settings implementation

Each feature is a folder holding a hand-authored schema fragment and C# classes. Schema fragments use an `x-settle` extension for user-facing metadata, with its own meta-schema so that authoring metadata also gets IntelliSense. Tests cross-check schema and code: every schema leaf has exactly one owning implementation, types match, and every implementation's key exists in the schema.

**Schema assembly.** Code in the test project assembles each file type's schema from the fragments, and the assembled schemas are committed under `schemas/`. A test fails when a committed schema differs from a fresh assembly and says how to regenerate it (`SETTLE_UPDATE_SCHEMAS=1`). The release workflow publishes the committed files. Rationale: every change to what editors show appears in review diffs, and there is no custom build machinery.

**Discovery.** One explicit list in the code names every setting, and each setting declares its file type and key as properties. A test fails if a setting class is missing from the list. Rationale: Native AOT trims code nothing references, so finding settings by reflection at runtime is unreliable, and a source generator adds a compiler-plugin project to maintain; a missing list entry is caught by the test, which runs on regular .NET where reflection works.

```json
"autoPlay": {
  "type": "boolean",
  "markdownDescription": "Whether AutoPlay runs when you insert media or connect a device.",
  "x-settle": {
    "manual": {
      "uri": "ms-settings:autoplay",
      "steps": ["Settings", "Bluetooth & devices", "AutoPlay",
                "Use AutoPlay for all media and devices"]
    },
    "sources": ["ProcMon: SystemSettings.exe writes DisableAutoplay"]
  }
}
```

```csharp
sealed class AutoPlay : RegistryBoolSetting
{
    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "autoPlay";

    protected override RegistryValue Location { get; } = new(
        RegistryHive.CurrentUser,
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers",
        "DisableAutoplay");

    protected override bool Inverted => true; // stored 1 = AutoPlay off
}
```

The registry location and source in this example are illustrative and have not yet been confirmed with Process Monitor.

Shared base classes cover the common patterns, so simple registry settings stay a few lines. Implementation details (storage, presence probe, which values absence satisfies, write path) live in code. User-facing facts (manual steps, sources, user-visible side effects, whether a setting syncs) live in `x-settle`. Every key needs sources, its own or its group's: evidence that holds for a whole group goes on the group once, so keys do not repeat it or point at each other. Several features may add to one group, such as `ads`, so a group's sources cover only the keys in the same fragment. Validate this split with the first two or three settings (suggested: an AutoPlay toggle, the regional-format batch, and one browser setting) before writing the rest.

**Batching.** A batch is one implementation that owns several keys. Use one only when the writes must happen in a set order or together:
- `regionalFormat`: running apps are told once, after the last write, and a future `locale` must be written before the formats, because changing it resets them.
- `inputLanguageHotkeys`: moving a key combination from one hotkey to the other passes through an invalid state if written one at a time, and while the layout's hotkey is unset, Windows derives it from the language's. When a run changes only one hotkey, settle first writes the other's current value if it is unset, so that its effect stays the same; restore leaves that value, which means what the unset one did. If the other hotkey already uses the wanted combination, settle changes neither and lists the manual steps, because the dialog would take the combination from the other hotkey, which the file did not ask for. The same combination for both in one file is invalid. Rationale: absent means don't touch, and the effect is what the user sees.
- A browser's synced switches: while Edge syncs settings, each switch waits on its page for sync to start, which happens once per launch, so they share one launch rather than waiting a minute each.
- A parent toggle and the children the UI greys out when it is off: UIA must change the children before turning the parent off, and may need to turn the parent on briefly to change a child.

A rule about which combinations are valid is validation, not a batch (for example, Spotlight with `ads.lockScreen: false`). A batch may own any set of keys, not only a subtree; a parent and its children can span groups (Edge's "buy now, pay later" appears to be a child of "Save and fill payment info" but lives under `ads`). Ownership never overlaps. Batches are invisible outside the code: files, the state file, and CLI keys always name individual keys, and restoring one key of a batch is the batch's job.

**Discovery.** Use Process Monitor filtered to registry writes and deletes from `SystemSettings.exe` and `explorer.exe`, rather than before-and-after snapshot diffs, which are noisy. Debloat and privacy tools are useful research references; check licenses before porting anything.

**Noticing new settings.** Windows registers its settings under `HKLM\SOFTWARE\Microsoft\SystemSettings\SettingId`, about 2,800 entries, many of them duplicates, links, or text. `tools/registered-settings/registered-settings.txt` lists them, one ID per line: supported (with its settle keys), wanted (agreed but not built), not wanted, unsupported, or, without a status, not yet reviewed. `Compare-RegisteredSettings.ps1` beside it shows what the PC's build adds or drops. The maintainer runs it after Windows updates and decides about each new setting; those from before the list can stay unreviewed. It only reads, except that `-Update` writes the differences to the list, never touching a status, so that the git diff is what there is to review. It shows labels from Windows' own catalogue where it has them, for fewer than a third of the IDs, but never saves them. A person has to look, because names can hide what a setting does (the switch for suggestions about mobile devices is `MobileOptInToggle`), and a registered setting may show on no page. The list does not cover browsers, Control Panel, apps, or shortcuts. Rationale: supporting every setting would cost research and upkeep for many that nobody asked for, while a list is enough not to miss one.

- **Nothing is left out.** New buttons, links, and text are only shown more briefly. Rationale: leaving entries out by type would hide real settings; the apps that may recommend actions, which the maintainer wants, are registered as a collection, not a switch.
- **Dropped settings** can stay in the registry. The PC on build 26300 has 92 entries that a clean build 26100 lacks, all from its original installation, and no library names them any more; asked in the sandbox, none of the libraries that answered knew one. So a setting also counts as dropped when its library is gone or stops naming it, and the list marks it `(gone)` or `(unnamed)`. The second is only a hint: of 103 IDs unnamed on both builds, at least 52 work, among them most of Windows Update's.
- **Builds and editions** get no special treatment. Without those leftovers, build 26300 Pro and build 26100 Enterprise, in Windows Sandbox with the same monthly update, register the same IDs. PCs with other hardware were not compared. `-Update` refuses to run on an older build than the list's, which would mark newer settings as dropped.
- **Staying right.** A test fails, and prints the line to add, when a setting's `automationId` belongs to a registered ID that the list does not mark as supported by its key, or when the list names a key that does not exist. A key without such an `automationId` is marked by hand.
- **The catalogue** is found by its contents. Its file name holds a GUID, the same on both builds, but their catalogues are identical, so that does not show the name is stable.

## Testing and verification

**Fast tier** (every build): real reads and writes in a disposable environment, never on a developer's own machine. For each setting: check, apply, check passes, apply again changes nothing, and restore returns the original. The fast tier runs on GitHub Actions Windows runners, which are fresh VMs per job and free for public repositories, and locally in Windows Sandbox started by a script. Tests that write settings refuse to run unless a marker that only CI and the sandbox script set is present (for example `SETTLE_DISPOSABLE_ENVIRONMENT=1`), so the rule against touching a developer's machine is enforced in code. Those tests are skipped without the marker, and runs that must include them pass xUnit's `-failSkips`, so a missing marker fails instead of passing silently; each test also refuses in its body, in case the skip is ever misconfigured. The CI job runs on both `windows-11-arm` (the only hosted Windows 11 client image) and `windows-latest` (x64, and a stock image without the AutoPlay policy). CI runs it twice: in the test process, and against the published Native AOT binary (`SETTLE_BINARY`), because trimming can break what works on regular .NET, such as reading the embedded schemas. Each run keeps the published binaries that passed as downloadable artifacts, one per architecture, and the workflow can also be started by hand on any branch, so work gets CI and something to try without a pull request. The Sandbox script, `tools/sandbox/Test-FastTier.ps1`, publishes the tests self-contained, because the sandbox has no SDK or network, and sets the marker only inside the sandbox. A runner job counts as signed in, so user-scope files pass the context check without any bypass: a spike (December 2026) on `windows-11-arm` (Windows 11 Enterprise) and `windows-latest` (Windows Server 2025) found the job running elevated as `runneradmin`, the account automatically signed in to the active console session, with Explorer running as the same account. On `windows-11-arm`, the first sign-in's privacy page covers the whole screen, and Windows refuses commands in a menu behind it, such as "Unpin from Start". So CI runs the tests that use one, marked `Needs=Screen`, last, after ending the page. Not before the others: ending it starts a setup program, and components then cannot be added again without a restart. The product binary never gets a bypass for its context check.

**UI tier**, kept small: for each Windows setting whose control is in the Settings app, has an `automationId`, and shows in Windows Sandbox, apply a value with settle, open the page its manual steps start from, find the control by its `automationId`, and assert that the UI shows the same value. This verifies the mapping, the page, and the control, which tend to break together on new builds. It leaves out browser settings, old dialogs, and whatever the sandbox hides. Rationale: it catches what the fast tier cannot, an update that changes what a stored value means or moves a page, for a fraction of the work. Covering every setting would take several times as long to build and more upkeep, because browser pages change often and Edge's controls have no IDs, for little more while the maintainer is the main user. Revisit when others rely on settle. UIA in tests does not conflict with "check never uses UIA", since this is test code, not product code. The UI showing the value is a strong proxy for the setting taking effect, not proof; a few settings (for example Widgets, which needs an Explorer restart) warrant manual spot checks.

**Results are cached, and the cache is the verification record.** This waits until people other than the maintainer use settle, and so do the stock values below; until then, a UI tier run only reports its result. Each result is keyed on the full Windows build including the monthly update number, the edition (or the browser's major version), the processor architecture, the setting's source, and its test source. Changes to shared helpers invalidate everything. Results are committed, and the "verified on" information in the docs comes from them rather than from hand-maintained claims. A runner flag chooses whether staleness means "not verified on this exact build" or "not verified on this build ignoring the monthly update". Running is on demand, never a gate, and stale records stay honest ("last verified on build X").

**Stock values.** Verification runs start from clean installs, so each test records the value it found before changing anything. The docs show these stock values per edition and build.

**Low-upkeep cadence.** Running the UI tier in Windows Sandbox after each monthly update needs no VM maintenance, but it vouches only for the build the sandbox runs, which can be older than the host's: in December 2026 the sandbox ran 26100 on a host with 26300, and CI's Windows 11 runner had 26200. So a pass there does not show that the host's own build works. The sandbox needs Pro or higher. Other editions and builds need VMs.

**What the sandbox cannot show.** Windows Sandbox hides the controls for the `ads` keys outside Start, `gameBar`, and `appPermissions`, has no Windows Security app (for `windowsSecurity.accountProtectionNotifications` and `windows-machine` `windowsSecurity.informationalNotifications`), and is not activated (for `lockScreen`). Where these are stored was observed on the maintainer's PC instead, as described next. The settings handlers that the Settings app loads, one library per group of switches, answer in the sandbox even for switches it hides: a small research program asks them what they show and whether a policy sets it, after each write. They are undocumented, so they are for research only, never for settle. A nested Hyper-V VM, set up and driven by scripts, was planned for this and dropped. Rationale: observing on the PC answered the same questions without a second Windows installation to license and maintain. What needs a clean install or a first interactive sign-in waits until a VM seems worth it.

**Observing settings on the PC itself.** The maintainer's PC is itself a VM and is activated, so research that the sandbox cannot do may happen there, under these rules. The maintainer first shuts the PC down and takes a checkpoint of it. They read the script and run it, not elevated; Claude does not run it. It turns one control at a time in Windows' own UI, compares the registry before and after, turns the control back, and at the end lists every difference that is left. It undoes only the ones the maintainer then names, because Windows writes things of its own meanwhile that should stay. It never runs settle, whose apply, restore, and tests stay in Windows Sandbox and CI, and it asks before turning anything that may not come back whole, such as activity history that is already being stored. Afterwards the maintainer restores the checkpoint, which discards everything done on the PC since, so the findings first go to GitHub on a branch of their own, as summaries and without raw results. Findings name the build and say that it was not a clean install; a stock value counts as confirmed only on a clean install or in a new account. Rationale: it needs no second Windows installation and covers `lockScreen`, which needs activation.

**Final proof is real use.** The bug template asks for the build, edition, and `settle check -v` output.

## Implementation notes

C# on .NET 10 (LTS), moving to the next LTS when it ships, published as a single file with Native AOT for fast startup. Users never install .NET, so the version matters only for build tools and patch rebuilds.

Builds target win-x64 and win-arm64 while ARM64 stays nearly free; if it starts to cost real effort, drop it.

UIA lives in the same binary, so releases ship as one file. CsWin32 generates the UIA interfaces as source-generated COM interop (`useComSourceGenerators`), which is AOT-compatible; the common UIA wrappers rely on the older COM interop, which is not. A spike (December 2026) confirmed this: a Native AOT binary opened `ms-settings:autoplay`, flipped the AutoPlay toggle both ways, and the registry followed each time, on `windows-11-arm` (Windows 11 build 26200, ARM64) and `windows-latest` (Windows Server 2025, x64). The whole binary, interop included, was 2.2 MB, so UIA adds little to the download. The spike found the toggle by its AutomationId (`SystemSettings_Autoplay_IsEnabled_ToggleSwitch`), which, unlike its name, does not depend on the display language. The first UIA setting, `taskbar.widgets`, confirmed the rest in Windows Sandbox (build 26100) with the real Settings app: settle changed and restored it unelevated with UAC on, elevated with UAC on, and with UAC off. CI runners and the sandbox have UAC off by default; setting `EnableLUA` to 1 and restarting inside the sandbox turns it on. The sandbox lacks the package that provides Widgets, so the test registers a stand-in with the same name. The native AOT binary then did the same with the real package on `windows-11-arm`. Windows Server has no Widgets. The `--allow-uia` check enforces the UIA boundary. The UI test tier is not AOT, so it can use any UIA library.

**Repository layout.** `src/Settle/` is the product binary and `tests/Settle.Tests/` its tests, in one solution, `settle.slnx`, at the root. Each feature is a folder, `src/Settle/Features/<FileType>/<Feature>/`, holding its classes and its schema fragment (`AutoPlay.cs`, `AutoPlay.schema.json`); a setting Edge and Chrome share is one class under `Features/Chromium/` with a fragment per browser (`DoNotTrack.edge.schema.json`), because their labels, steps, and evidence differ; the engine lives in `src/Settle/Settings/`, and what the browsers share in `src/Settle/Chromium/`. The fragments' meta-schema is `src/Settle/Features/fragment.schema.json`, and assembled schemas are committed as `schemas/<fileType>/v1.json`. `docs/examples/` holds one settings file per file type, named after it, that sets every implemented key; a test keeps each one valid and complete, so a step that adds a key adds it there too. Developer scripts live in `tools/`.

## Implementation order

Milestones are ordered by risk, not by file type and write path. Edge and Chrome share one implementation, manual settings share one mechanism, and UIA has two (the Settings app and Chromium settings pages), so a grid of every file type against every write path would mostly repeat work while leaving real unknowns late.

1. **Skeleton.** Solution, Native AOT single-file publish, argument parsing, file type dispatch from `$schema`, the result model, exit codes, and a CI build. No settings.
2. **`windows-user` `autoPlay`, end to end.** Validation, the schema fragment, the `x-settle` meta-schema, schema assembly and the cross-check tests, the session context check, policy detection, the read and write passes, the state file, `restore`, `forget`, the disposable-environment marker, and the Windows Sandbox script. This milestone includes the spike on whether a GitHub Actions job counts as an interactive session.
3. **UIA spike.** Flip one Settings toggle from an AOT binary, on a throwaway branch. Its outcome decides whether releases ship as one file or a zip, so it runs early.
4. **`windows-user` `regionalFormat`.** Validates batches, string values, and restoring one key of a batch. Then review the split between code and `x-settle` before adding more settings.
5. **Edge `profile.doNotTrack`, then Chrome's.** Preferences editing, detecting a running browser (including startup boost), the last-used profile, and the sync flag. Chrome checks that the Chromium code is really shared.
6. **`windows-machine` `startupApps.windowsSecurityNotificationIcon`.** Elevation, the machine state file, and the first known collection. Then `systemAccounts.regionalFormat`, reusing the formats from step 4, though not as a batch, because no running app is told.
7. **One manual setting**: Chrome's `extensions.googleDocsOffline`. Adding the extension again stays manual; step 8 moves removing it to UIA.
8. **UIA settings**: `taskbar.widgets` in the Settings app, then removing Google Docs Offline in Chrome, whose record of extensions is integrity-protected. It comes before `search.defaultEngine`, whose dialog does not respond to UIA, and shows a write path that depends on the value.

### From here to the original notes

All 16 steps are done, so no key is still drafted: each is in `docs/examples/` or under [Unsupported settings](#unsupported-settings). What is left is the proof described below. Steps 1 to 8 proved each mechanism with 14 of the settings in the original notes, now in `docs/examples/`; the steps below cover the rest. With the mechanisms known, they are ordered by how soon settle becomes useful, and the settings with the most unknowns come last.

The goal is that every line in `docs/notes/` is one of: applied by settle, listed by settle with manual steps, recorded as unsupported with the reason, or a one-off action. The proof is the maintainer applying their own files on a real PC, with nothing left over except manual settings.

9. **Triage.** One light pass over every drafted key on the current build and browser versions: does the setting still exist, can its value be read without the UI, and which write path looks likely? Keys for settings that are gone or unreadable leave the appendix and join the list of unsupported settings. Full evidence (Process Monitor, policies, `automationId`) waits for the step that implements the setting. Rationale: the notes are older than the current builds, and finding out late that a group is gone wastes its design. Results: [Triage results](#triage-results) and [Unsupported settings](#unsupported-settings).
10. **Usable early.** CI keeps the published binaries as downloadable artifacts and can be started by hand on any branch. `docs/examples/` starts with one file per file type, holding only implemented keys; a test validates them, and every later step adds its keys, moving them out of the appendix's drafts. From here on, each step leaves something the maintainer can run.
11. **`windows-user` toggles.** `ads`, `notifications`, `start`, `taskbar.search` and `taskbar.taskView`, `shareAcrossDevices`, `gameBar`, `feedback`, `search`, `appPermissions`, and `fileExplorer`. Triage found most of them to be plain registry values. Windows Sandbox hides the controls for `ads` (except `ads.start`), `gameBar`, and `appPermissions`, so finding where those are stored comes first, outside the sandbox; any that turns out unreadable joins the unsupported settings. The first one that needs it adds the Explorer restart, with its `--allow-explorer-restart` flag, and the report that a restart or sign-out is needed. None of the keys Windows Sandbox shows needs either (build 26100): Explorer, Start's host, and the Connected Devices Platform service read their values again as soon as another program writes them, and the rest are read when next used. `ads.startPins` and `start.allAppsView`, added later, are the exceptions: Start's host reads them only when it starts, so settle ends the host, which closes Start if it is open and needs no flag.
12. **The rest of `windows-user`.** `inputLanguageHotkeys`, the second batch, together with `systemAccounts.inputLanguageHotkeys`; `startupApps.microsoftEdge`, found by prefix, whose startup entry Edge's own startup boost switch also adds and removes; `windowsSecurity.accountProtectionNotifications`, which is per user; `lockScreen`, which is not direct, and whose background choice Windows Sandbox greys out because Windows there is not activated; and `start.pins`, read through the shell's context menu, unpinned through UIA in Explorer, and pinned directly where the app is packaged.
13. **The rest of `windows-machine`.** `optionalFeatures` and `windowsFeatures`, which share one mechanism for adding and removing Windows components and report when a restart is needed; then `windowsSecurity`, whose two Defender switches go through Defender's WMI class. Windows Sandbox has no Windows Security app, so its notification switches were observed on the maintainer's PC. Removing a component is direct, but adding it again may need a download, so restore is designed here too. Last, `newUserAccounts.regionalFormat`, which reuses the system accounts' code on the Default profile's hive and is tested by creating an account and signing in to it.
14. **Chrome.** Browser-wide settings, then the profile's ordinary preferences, then whatever is integrity-protected. Chrome comes before Edge because direct edits work while it syncs.
15. **Edge.** First, check signed in the Wallet settings that a signed-out profile does not show (see [Triage results](#triage-results)); any still missing becomes unsupported. Then the keys shared with Chrome, then Edge's own. While Edge syncs settings, most of them go through its page (see [Browsers](#browsers)), so before the second such setting they share one browser session instead of a launch each.
16. **Search engines**, in both browsers. They come last because they live in a SQLite database, which nothing else needs.

Not needed for this goal, so they come after it: the first public release (code signing, winget, a README, publishing the schemas), the small UI test tier, and, once others use settle, verification records. Until the schemas are published, moving a key between file types stays free. The README says that `docs/examples/` shows every key with one person's choices, not recommendations, and that some of them turn off security protections, such as SmartScreen and Defender's cloud protection, so people should copy only what they want. Rationale: several keys need that warning, and leaving them out would break the rule that the examples set every key.

## Distribution and license

Releases ship through GitHub Releases and winget. Chocolatey is skipped for now: settle is Windows 11 only, so every user already has winget, and a second package with a moderation queue adds little reach. Revisit if users ask; Scoop would be the next candidate.

MIT license for the whole repository, including schema fragments, manual steps, and verification records. The LICENSE file's notice uses the © symbol and the maintainer's name, not "Copyright (c)". Text files are UTF-8 without a byte order mark, enforced by `.editorconfig`, which may need per-file-type tweaks so common tools agree. Facts may be reused from other tools' research, but not code or text from copyleft projects.

## Open questions

| Topic | Notes |
|---|---|
| Code signing | Decide at the first release. Leaning toward a Certum Open Source certificate (cloud key, about €49 for 459 days, renewed only while releasing), signed locally at release time. Azure Artifact Signing signs in CI but needs a paid personal Azure subscription at about $10 a month. Unsigned binaries meet SmartScreen and Defender friction, and either certificate builds SmartScreen reputation only gradually |
| Artifact attestations | Cheap, and they prove a release binary was built by this repository's workflow, but only if signing happens in CI; local signing changes the file after it is attested. Decide with code signing |
| Browser channels | Beta, Dev, and Canary have separate profile folders; v1 is Stable only. A `channel` key can be added later without breaking files |
| State file | Name of the opt-out flag |
| Snapshot | Whether `settle snapshot <file>` is worth adding |
| Greyed out switches | Edge greys out the switch for `copilot.pageContentAccess` while its Copilot button is hidden. If sync puts back another value then, settle cannot turn the switch and says so. It could show the button for that launch and hide it again, as [Batching](#settings-implementation) foresees for a parent and its children, at the cost of writing a setting that the file may not name and must get back even after a crash. Leaning toward leaving it to the user until it comes up |
| Unset as a file value | Whether a file may ask for a setting's stored value to be absent (leading spelling: `null`), reversing "No `default` value" for settings whose storage can be absent. `check` can verify absence, and restore already writes it. Caveats: absent is not stock (a clean install stores `DisableAutoplay = 0`, while turning the toggle on deletes it), some settings may fall back to values that vary by region or rollout, and `null` reads close to a missing key, which means don't touch |

## Appendix: settings from the original notes

The settings in `docs/notes/` were drafted here as keys, following [Settings file shape](#settings-file-shape), until a step implemented each one and moved it to `docs/examples/`, or found it gone and moved it to [Unsupported settings](#unsupported-settings). No draft is left; what was found on the way stays here. Rationale: each key's value has one home, and the examples' home is tested.

Notes on the drafts:

- Of "Print and Document Services", only Internet Printing Client is on by default (see [Triage results](#triage-results)), so the draft names that one.
- Edge's new tab page "Layout: Custom" follows from changing its options, so it is not a setting.
- Edge's Copilot switches moved from the sidebar to their own page, `edge://settings/ai`, so `copilot` is a group of its own. Edge keeps SmartScreen, typo protection, and search and site suggestions in `Local State`, SmartScreen with a copy in the registry, so they are browser-wide.

To verify when implementing (current beliefs, not findings):

- Overlap: turning off Edge's startup boost also removed Edge's startup entry, which `windows-user` `startupApps.microsoftEdge` turns off.
- Edge's Windows startup entry has a hashed value name, so it must be found by prefix.
- `ads.startPins`, implemented: when and how often Windows downloads the placeholder list again, which the offline sandbox could not show; and whether Start's own menu, opened through UIA on a real desktop, removes a placeholder pin for good, which the sandbox could not show because Start opens only with focus there.

### Triage results

Step 9, December 2026, kept light: where a setting is stored was seen by turning its control through UI Automation and diffing the registry or the browser's preference files, without Process Monitor. Windows rows come from Windows Sandbox, build 26100.10251 (24H2, Enterprise), unless they say build 26300: that is a PC on build 26300.10251 (26H2, Pro), queried read-only, whose Settings app registers each setting under `HKLM\SOFTWARE\Microsoft\SystemSettings\SettingId`. Browser rows come from Edge 159.0.4402.55 and Chrome 159.0.8154.107 in the sandbox, signed out. "Absent" means a clean install stores nothing until the setting is changed. "Direct" means writing the stored value looks enough; whether a running program notices is for the step that implements it.

**windows-machine**

| Key | Exists | Stored | Path |
|---|---|---|---|
| `optionalFeatures.*` | Yes: capabilities `Microsoft.Wallpapers.Extended`, `Hello.Face`, `Browser.InternetExplorer`, `MathRecognizer`, `Print.Management.Console`, `App.StepsRecorder` (deprecated), `Media.WindowsMediaPlayer`, `Microsoft.Windows.PowerShell.ISE`, and `VBSCRIPT` are in build 26300's feature-on-demand catalog | Capability state, through the DISM API (elevated) | Direct; adding one back downloads it |
| `windowsFeatures.*` | Yes: `NetFx4-AdvSrvs`, `MediaPlayback`, `Printing-Foundation-InternetPrinting-Client`, `WorkFolders-Client` | Feature state, readable unelevated through `Win32_OptionalFeature` | Direct |
| `windowsSecurity.informationalNotifications` | Build 26300; the sandbox has no Windows Security app | Under `HKLM\SOFTWARE\Microsoft\Windows Defender Security Center`: `Notifications` `DisableEnhancedNotifications`, and `Virus and threat protection` `SummaryNotificationDisabled`, `NoActionNotificationDisabled`, and `FilesBlockedNotificationDisabled` | Direct |
| `systemAccounts.inputLanguageHotkeys` | Yes | `HKU\.DEFAULT\Keyboard Layout\Toggle`: `Hotkey`, `Language Hotkey`, `Layout Hotkey` (3 = not assigned); absent | Direct |
| `newUserAccounts.regionalFormat` | Yes | The Default profile's hive, `C:\Users\Default\NTUSER.DAT`, loaded with `RegLoadKey` (`reg load`) as an administrator; a clean install's hive has no `Control Panel\International` | Direct |

Feature defaults, from build 26100's package manifests: Print and Document Services, Internet Printing Client, Microsoft Print to PDF, Media Features, and Work Folders Client are on; LPD Print Service, LPR Port Monitor, and XPS Services are off. The default of .NET Framework 4.8 Advanced Services was not found.

**windows-user**

| Key | Exists | Stored | Path |
|---|---|---|---|
| `ads.start` | Yes | `Explorer\Advanced` `Start_IrisRecommendations`; absent | Direct |
| `ads.settingsApp` | Build 26300; the sandbox hides it | `ContentDeliveryManager` `SubscribedContent-338393Enabled`, `-353694Enabled`, and `-353696Enabled`; absent | Direct |
| `ads.tips` | Build 26300; the sandbox hides it | `ContentDeliveryManager` `SubscribedContent-338389Enabled`; stock 1 | Direct |
| `ads.finishSetup` | Build 26300; the sandbox hides it | `UserProfileEngagement` `ScoobeSystemSettingEnabled`; absent | Direct |
| `ads.lockScreen` | Build 26300; the sandbox hides it | `ContentDeliveryManager` `RotatingLockScreenOverlayEnabled` and `SubscribedContent-338387Enabled`, the first with a copy for the sign-in screen; stock 1 and absent | Direct |
| `notifications.onLockScreen` | Yes | `Notifications\Settings` `NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK` and `PushNotifications` `LockScreenToastEnabled`; absent | Direct |
| `notifications.remindersAndVoipCallsOnLockScreen` | Yes | `Notifications\Settings` `NOC_GLOBAL_SETTING_ALLOW_CRITICAL_TOASTS_ABOVE_LOCK`; absent | Direct |
| `lockScreen.background` | Yes, but greyed out in the sandbox, where Windows is not activated | `ContentDeliveryManager` `RotatingLockScreenEnabled` (stock 1), with a copy for the sign-in screen, and `Lock Screen` `SlideshowEnabled` | Direct |
| `start.recentlyAddedApps` | Yes | `Start` `ShowRecentList`; absent | Direct |
| `taskbar.search` | Yes | `Search` `SearchboxTaskbarMode`: 0 hide, 1 icon, 3 icon and label, 2 box (stock) | Direct |
| `taskbar.taskView` | Yes | `Explorer\Advanced` `ShowTaskViewButton`; absent | Direct |
| `shareAcrossDevices` | Yes, now under Apps, Advanced app settings | `CDP` `RomeSdkChannelUserAuthzPolicy` and `CdpSessionUserAuthzPolicy`: 0 off, 1 my devices (stock), 2 everyone nearby | Direct |
| `startupApps.microsoftEdge` | Yes | A `Run` value `MicrosoftEdgeAutoLaunch_` plus a hash, which Edge's startup boost switch adds and removes | Direct |
| `gameBar.openWithController` | Build 26300; the sandbox has no Game Bar | `GameBar` `UseNexusForGameBarEnabled`; absent | Direct |
| `windowsSecurity.accountProtectionNotifications` | Build 26300; the sandbox has no Windows Security app | Under `HKCU\Software\Microsoft\Windows Defender Security Center\Account protection`: `DisableNotifications`, `DisableWindowsHelloNotifications`, and `DisableDynamiclockNotifications`; absent | Direct |
| `feedback.frequency` | Yes | `Siuf\Rules` `NumberOfSIUFInPeriod` and `PeriodInNanoSeconds`; never is 0 without a period, automatic is both absent | Direct |
| `search.*` | Yes | `SearchSettings` `IsMSACloudSearchEnabled`, `IsAADCloudSearchEnabled`, `IsDeviceSearchHistoryEnabled`, `IsWebSuggestionsEnabled`, `IsStoreSuggestionsEnabled`; absent | Direct |
| `appPermissions.unpairedDevices` | Build 26300; the sandbox has no Other devices page | `CapabilityAccessManager\ConsentStore\bluetoothSync` `Value`: `Allow` or `Deny`; absent. Windows ignores a direct write | UIA |
| `lockScreen.backgroundOnSignInScreen` | Yes, but greyed out in the sandbox | `HKLM\...\SystemProtectedUserData\<SID>\AnyoneRead\LockScreen` `HideLogonBackgroundImage`, which only SYSTEM may write; absent | UIA |
| `fileExplorer.*` | Yes | `Explorer\Advanced` `LaunchTo` (1 This PC, absent Home); `Explorer` `ShowRecent`, `ShowFrequent`, `ShowCloudFilesInQuickAccess`; absent | Direct |
| `inputLanguageHotkeys` | Yes | `Keyboard Layout\Toggle`, as for the system accounts; absent | Direct |

Registry paths above are under `HKCU\Software\Microsoft\Windows\CurrentVersion` unless they start with `Siuf` or `GameBar` (under `HKCU\Software\Microsoft`) or `Keyboard Layout` (under `HKCU`).

**edge**

| Key | Stored | File |
|---|---|---|
| `browser.startupBoost` | `startup_boost.enabled` | Local State |
| `browser.backgroundApps` | `background_mode.enabled` | Local State |
| `browser.smartScreen` | `smartscreen.enabled`, which Edge copies at each launch from the default value of `HKCU\Software\Microsoft\Edge\SmartScreenEnabled` where that exists | Local State and registry |
| `browser.typoProtection` | `typosquatting.enabled` | Local State |
| `ads.newTabPage` | `ntp.hide_default_top_sites` ("Show sponsored links" on the new tab page, inverted) | Preferences |
| `ads.shopping` | `edge_shopping_assistant_enabled` | Preferences |
| `ads.rewards` | `edge_rewards.show` | Preferences |
| `windowsIntegration.shareBrowsingData` | `local_browser_data_share.enabled` | Preferences |
| `passwords.offerToSave` | `credentials_enable_service` ("Ask to save passwords and passkeys") | Preferences |
| `passwords.autofill` | `credentials_enable_autofill_passwords` and `credentials_enable_autosignin`, which the switch always sets together | Preferences |
| `payments.saveAndFill` | `autofill.credit_card_enabled` | Preferences |
| `addresses.saveAndFill` | `autofill.profile_enabled` ("Save and autofill addresses") | Preferences |
| `navigationErrors.useWebService` | `resolve_navigation_errors_use_web_service.enabled` | Preferences |
| `navigationErrors.suggestSimilarSites` | `alternate_error_pages.enabled` | Preferences |
| `tabOrganization` | `edge_tab_services_enabled` | Preferences |
| `browser.addressBar.searchAndSiteSuggestions` | `user_experience_metrics.reporting_keystrokes_omnibox_telemetry_enabled`, despite its name: edited while Edge is closed, it turns the switch and the suggestions. Edge ignores `search.suggest_enabled`, which Chrome goes by | Local State |
| `addressBar.localSuggestions` | `localsuggest.enabled` | Preferences |
| `addressBar.searchFilters` | `omnibox.scope_search_enabled` | Preferences |
| `copilot.showButton` | `browser.show_discover_toolbar_button`, which the switch and the button go by, and `browser.show_toolbar_edge_generic_sidebar_button`, which Edge sets to match ("Show Copilot button in toolbar") | Preferences |
| `copilot.pageContentAccess` | `browser.underside_chat_consent`: 1 on, 2 off, absent off ("Allow Copilot to read context clues on the web", greyed out while `copilot.showButton` is off) | Preferences |
| `newTabPage.quickLinks` | `ntp.quick_links_options`: 0 off, 1 one row (stock), 2 two rows | Preferences |
| `newTabPage.feed` (drafted as `newTabPage.content`) | `ntp.news_feed_display` (`off`, `peek`, `always`), which counts only while `ntp.layout_mode` is 3 | Preferences |
| `newTabPage.preload` | `ntp.enable_prerender` | Preferences |
| `siteSettings.protectedContentIds` | `profile.default_content_setting_values.protected_media_identifier`, so it is per profile | Preferences |

A signed-out profile does not show `payments.saveAutomatically`, `payments.expressCheckout`, `payments.allowSitesToCheck`, `addresses.fillSignUpForms`, or `memberships.saveAndFill`, and greys out `ads.buyNowPayLater`. A signed-in, syncing Edge 159 profile showed none of the five either, with payment and address autofill on or off, so they are unsupported (see below). Its payment methods page has only "Save and fill payment methods", "Save security codes", and "Show Buy now, pay later option on sites when you shop", which stays greyed out signed in and signed out, with payment autofill on or off. That switch goes by `edge_wallet_bnpl_enabled` (not `autofill.bnpl_enabled`, which `msedge.dll` also names): a new profile has none, which means on, and an edit made while Edge is closed shows on the page. A signed-in profile received the account's `false`, and an edit there was put back within 90 seconds of a launch. None of Edge's drafted keys is integrity-protected. All look direct while settings sync is off.

**chrome**

| Key | Stored | File |
|---|---|---|
| `browser.backgroundApps` | `background_mode.enabled` | Local State |
| `signIn` | `signin.allowed_on_next_startup`, applied at the next start | Preferences |
| `addressBar.improveSearchSuggestions` | `search.suggest_enabled` | Preferences |
| `passwords.offerToSave` | `credentials_enable_service` | Preferences |
| `passwords.signInAutomatically` | `credentials_enable_autosignin` | Preferences |
| `passwords.breachWarnings` | `profile.password_manager_leak_detection` | Preferences |
| `payments.saveAndFill` | `autofill.credit_card_enabled` | Preferences |
| `payments.allowSitesToCheck` | `payments.can_make_payment_enabled` | Preferences |
| `addresses.saveAndFill` | `autofill.profile_enabled` | Preferences |
| `siteSettings.location` | Not observed; likely `profile.default_content_setting_values.geolocation` | Preferences |
| `preloadPages` | `net.network_prediction_options`: 2 off, 0 standard (stock) | Preferences |

None of Chrome's drafted keys is integrity-protected except `search.defaultEngine` and `extensions.googleDocsOffline`. All look direct.

### Unsupported settings

Gone from the current builds, so settle does not offer them; the notes' lines for them are recorded here instead. "Neither build at hand" means 26100 in Windows Sandbox and 26300 on the maintainer's PC.

- `windows-machine` `optionalFeatures.wmic` and `optionalFeatures.wordPad`: Microsoft lists both as removed from Windows 11 24H2 and later. Build 26300's feature-on-demand catalog has no WordPad, and its conditions remove WMIC.
- `windows-machine` `windowsFeatures.windowsPowerShell2`: removed from Windows 11 24H2 in August 2025 (Microsoft's list of removed features). Build 26300 no longer lists it among its features.
- `windows-user` `clipboard.suggestedActions`: Microsoft deprecated suggested actions in December 2024, and its notes for the March 2025 preview update of build 26100 (KB5053656) say the feature is being removed. Neither build at hand shows the switch. Click to Do, its nearest successor, needs a Copilot+ PC.
- `windows-user` `ads.search`, search highlights: neither build at hand shows the switch, though Microsoft has not said that it removed it. Users report that the switch and the daily picture went away on builds 26200 and 26300, and on build 26100 its settings handler says Off whatever `SearchSettings` `IsDynamicSearchBoxEnabled` holds. The Search page's newer switches, `search.web` and `search.microsoftStore`, cover the same wish.
- `windows-user` `ads.welcomeExperience`: neither build at hand shows the check box, though Microsoft's support page still describes it. `ads.finishSetup` covers the same wish.
- `windows-user` `activityHistory.storeOnDevice`: neither build at hand has the Activity history page, gone since the first 24H2 previews according to elevenforum.com, though Microsoft's support page still describes it. Both builds still register the switch, in `Windows.Data.Activities.dll`, but where it is stored was not found, so check could not read it. The nearest setting is Recall's "Save snapshots", which only Copilot+ PCs have.
- `windows-user` `start.layout`: the current Start menu, on both builds, has no layout choice. "Layout options" switches (Pinned, Recent, All) and "Start menu size" replaced it.
- `edge` `ads.discover`, `ads.nonprofitCauses`, and `findOnPage.relatedMatches`: Edge 159 has no label for them and shows them on no page.
- `edge` `payments.saveAutomatically`, `payments.expressCheckout`, `payments.allowSitesToCheck`, `addresses.fillSignUpForms`, and `memberships.saveAndFill`: Edge 159 shows none of them, signed in or out. `edge://settings/autofill/memberships` opens the profiles page. Edge still keeps Chromium's `payments.can_make_payment_enabled`, but offers no switch for it.
- `edge` `passwords.saveAutomatically`: Edge 159's password settings have only "Ask to save passwords and passkeys" and "Autofill passwords and passkeys".
- `edge` `sidebar.*`, except the Copilot button and page access, which moved to `copilot`, and `ads.copilotShopping`, which was on the sidebar's Copilot page: Edge retired the sidebar's apps in version 149, as Edge 159's own notice says. Its sidebar page is empty, and searching Edge's settings for "sidebar" finds nothing.
- `edge` `newTabPage.weather`: the new tab page's settings have no weather switch.
- `chrome` `adPrivacy.*`: Chrome 159's ad privacy pages open the main settings page instead, and its resources have no "Ad topics", "Site-suggested ads", or "Ad measurement" label.

## Appendix: wanted settings

Settings the maintainer wants beyond the original notes, collected from December 2026 while other work finishes. None is implemented. A key moves from here to `docs/examples/` when a step implements it, or to [Unsupported settings](#unsupported-settings). Key names are drafts. "Stored" is a first guess from names and values on a build 26300 PC, read without changing anything, except where it says "seen": there, turning the switch in Settings changed the value both ways in Windows Sandbox (build 26100). Policies, presence, and whether a direct write is noticed are still to be researched for all of them.

### Agreed

| Key | In Windows | Stored |
|---|---|---|
| `windows-machine` `desktopShortcuts.microsoftEdge`, `desktopShortcuts.googleChrome` | The browser's shortcut on the shared desktop, which every account sees | The shortcut file in `C:\Users\Public\Desktop`, recognized and copied from Start as in `windows-user`. Edge's is there in Windows Sandbox |
| `windows-user` `ads.share` | System, Share, Show me suggested apps in share surfaces | Seen: `CDP` `EnablePromotionalAppsForShare`; absent, on |
| `windows-user` `ads.mobileDevices` | Bluetooth & devices, Mobile devices, Show me suggestions for using my mobile device with Windows | Perhaps `Mobility` `OptedIn` |
| `windows-user` `mobileDevices.access` | Bluetooth & devices, Mobile devices, Allow this PC to access content and capabilities from your mobile device | Perhaps `Mobility` `CrossDeviceEnabled` |
| `windows-user` `lockScreen.widgets.enabled` | Personalization, Lock screen, Widgets | Not found yet; registered as `SystemSettings_Personalize_LockScreenWidgetsEnabled` |
| `windows-user` `lockScreen.widgets.weather` | Personalization, Lock screen, Widgets, Weather, Remove | Not found yet. A child of the switch above, so the two may need a batch that removes the widget first |
| `windows-user` `start.recent` | Personalization, Start, Recent | Seen: `Start` `ShowRecentSection`; absent, on |
| `windows-user` `start.accountNotifications` | Personalization, Start, Show account-related notifications | Seen: `Explorer\Advanced` `Start_AccountNotifications`; absent, on. Not under `ads`, because it may also carry real problems with the account |
| `windows-user` `taskbar.resume` | Personalization, Taskbar, Resume | Seen: `Explorer\Advanced` `IsEnabled`, despite its general name; absent, on |
| `windows-user` `resume.enabled` | Apps, Resume | Seen: `CrossDeviceResume\Configuration` `IsResumeAllowed`; absent, on |
| `windows-user` `resume.apps.oneDrive` | Apps, Resume, Control which apps can use Resume, OneDrive | Probably `CrossDeviceResume\Configuration` `IsOneDriveResumeAllowed`; 1. A child of the switch above |
| `windows-user` `xboxMode` | Gaming, XBOX mode, Enable XBOX mode | Not found yet; registered as `SystemSettings_Gaming_GamingPosture_EnableFullScreenExperienceToggle` |
| `windows-user` `gameMode` | Gaming, Game Mode | Seen: `GameBar` `AutoGameModeEnabled`; absent, on |
| `windows-user` `ads.settingsNotifications` | Privacy & security, Recommendations & offers, Show notifications in settings | Perhaps `SystemSettings\AccountNotifications` `EnableAccountNotifications`; absent |
| `windowsSecurity.warnings.virusAndThreatProtectionSettings`, `.microsoftAccount`, `.reputationBasedProtection`; file type to be confirmed | Windows Security, Dismiss under each of these | Under `Software\Microsoft\Windows Security Health\State`, in `HKCU`, `HKLM`, or both; see below |
| `windows-machine` `windowsSecurity.smartScreen.appsAndFiles`; file type to be confirmed | Windows Security, App & browser control, Reputation-based protection settings, Check apps and files | Perhaps `HKLM\...\Explorer` `SmartScreenEnabled`, a text value; absent, on |
| `windows-user` `windowsSecurity.smartScreen.storeApps`; file type to be confirmed | The same page, SmartScreen for Microsoft Store apps | Perhaps `AppHost` `EnableWebContentEvaluation`; absent, on, while the same value in `HKLM` is 1 |
| `windows-user` `appActions.copilot`, `appActions.paint`, `appActions.photoViewer` | Apps, Actions, Windows can recommend actions from these apps | Not found yet; registered as the list `SystemSettings_ActionFramework_AppActionsList` |
| `ads.windowsSecurity`; file type to be confirmed | Windows Security, Virus & threat protection, Ransomware protection, Dismiss | Perhaps `DataProtection_CloudBackupProviderSetupRequired`; see below |
| `windows-user` advertising ID, tailored experiences, and inking and typing improvement; location, Find my device, and diagnostic data, whose scope is to be confirmed | The privacy page of Windows setup, and Privacy & security | Seen: `AdvertisingInfo` `Enabled`, with a copy in `CPSS\Store\AdvertisingInfo` `Value` and an `Id` that exists only while it is on; and, for tailored experiences, now called Personalized offers, `Privacy` `TailoredExperiencesWithDiagnosticDataEnabled`, which held 2 before the switch was first turned and showed Off. The others are not found yet. Keys to be named |

`ads.mobileDevices` is under `ads` because its suggestions promote Phone Link (shape rule 3).

Windows has to keep a dismissed warning somewhere, so check can probably read it, and the maintainer wants these supported. Windows Security's libraries name each warning (`AccountProtection_MicrosoftAccount_Disconnected`, `Defender_CloudProtectionDisabled`, `Defender_AutoSampleSubmissionDisabled`, `DefenderPua_PuaDisabled`), and on the build 26300 PC the `HKLM` key holds two values with such names, `DefenderPua_PuaDisabled` and `Hardware_HVCI_Off`, both 0. That suggests that a dismissal is a value named after its warning, so that it hides only that one. The account may write the `HKCU` key; only administrators may write the `HKLM` one, which users can read. No name mentions ransomware; `DataProtection_CloudBackupProviderSetupRequired`, kept per account under `State\Persist` and `State\Dynamic`, may be that warning. It asks the user to set up OneDrive, so it is under `ads` (shape rule 3); if it turns out to warn of anything else, it moves back beside the others. To confirm by dismissing each one: the values, their meaning, which file type each belongs to, whether a direct write lasts, and that a later, different problem still shows. `false` means dismissed.

### Candidates

Found by comparing the original notes with what build 26300 registers; the maintainer has not chosen among them.

- Ads: OneDrive's promotions in File Explorer, recommendations on the taskbar, the lock screen's widget recommendations.
- Start: websites from browsing history, most used apps.
- Others: websites' access to the language list, the personal typing dictionary, the assistant's button on the taskbar, and Copilot's menu on copying.
- Browsers, seen only as labels in version 159: in Edge, optional diagnostic data, the text selection menu, Visual Search, writing assistance, and sharing history with Microsoft 365 Copilot; in Chrome, "Make searches and browsing better", usage statistics, and the Gemini button.
