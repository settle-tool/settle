# settle

settle applies the Windows, Edge, and Chrome settings you choose from a JSON file. Write down the few settings you care about once, then run settle on each new PC or account instead of clicking through Settings.

<!-- RELEASE: delete this note once 0.1.0 is on GitHub Releases and winget, and the schemas are published. -->
> [!NOTE]
> settle is not released yet. The downloads, the winget package, and editor completion described below arrive with version 0.1.0.

- **It changes only what your file names.** A setting you leave out is never touched.
- **It is safe to run again.** Settings that already match are skipped, and a run that has nothing to tell you prints nothing.
- **It remembers what was there before.** `settle restore` puts the original values back, with [a few exceptions](#check-restore-and-forget).
- **It says what it cannot do.** When only you can change a setting, settle lists the steps.

settle deliberately does not:

- export all of a PC's settings, because a file holds only deliberate choices;
- enforce anything: it runs when you run it, with no service or scheduled task;
- use Group Policy or browser policies, or work around them;
- install apps, though it can uninstall some that come with Windows;
- run scripts, plugins, or expressions: a settings file is only data.

## A first file

Save this as `me.json`:

```json
{
  "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json",
  "autoPlay": false,
  "fileExplorer": { "openTo": "thisPc" },
  "taskbar": { "search": "iconOnly", "taskView": false },
  "ads": { "start": false, "tips": false }
}
```

See what differs, without changing anything. For example:

```powershell
settle check me.json
```

```text
windows-user:autoPlay: is true; the file wants false.
windows-user:taskbar.search: is "box"; the file wants "iconOnly".
```

Then apply it, and check again. This time `check` prints nothing:

```powershell
settle me.json
settle check me.json
```

Add `-v` to either command to list every setting or change.

## Install

<!-- RELEASE: check that the winget package makes `settle` available as a command. -->

With winget, from a terminal opened with "Run as administrator":

```powershell
winget install --id settle-tool.settle --exact --scope machine
```

This installs one copy for every account on the PC, in a folder that only administrators can change. If you are not an administrator, leave out `--scope machine` to install settle for your account only.

Or download settle for your processor (x64 or ARM64) from [GitHub Releases](https://github.com/settle-tool/settle/releases). The zip holds a single program, `settle.exe`, that needs no installer and no .NET. Extract it to a folder on your `PATH`.

Releases are signed. Windows may still warn about a new one, because SmartScreen builds up trust in a program over time.

## Settings files

[docs/settings.md](docs/settings.md) lists every setting. Read what one does before you name it: some turn off security protections, and some uninstall apps along with their data.

`$schema` says which of the four types a file is:

| Type | Configures | Run it |
|---|---|---|
| [`windows-machine`](docs/settings.md#windows-machine) | The PC, for every account | From a terminal opened with "Run as administrator" |
| [`windows-user`](docs/settings.md#windows-user) | Your Windows account | As the account signed in to Windows |
| [`edge`](docs/settings.md#edge) | Edge, and the profile you used last | As the account signed in to Windows |
| [`chrome`](docs/settings.md#chrome) | Chrome, and the profile you used last | As the account signed in to Windows |

The URL is always `https://settle-tool.github.io/schemas/<type>/v1.json`.

**Run your own files as yourself.** If you type another account's password when Windows asks for an administrator, the program runs as that account and would change its settings instead of yours. settle notices and stops. If your own account is an administrator, "Run as administrator" is fine.

**You can give several files at once**, such as `settle windows.json edge.json`. A machine file can join them only if your own account is an administrator. Each setting may appear in only one of the files.

**Close the browser before applying its file.** If settle has to change something in a browser that is running, it changes nothing at all and says so. Edge often keeps running in the background; `--allow-browser-close` lets settle end it there. Checking works while the browser is open.

**Editors can complete the keys.** An editor that supports JSON Schema, such as VS Code, uses the `$schema` line to suggest keys, explain them, and mark mistakes. If VS Code does not download the schema, add `https://settle-tool.github.io/` to its `json.schemaDownload.trustedDomains` setting. settle itself never downloads it.

Files are strict JSON, so comments and trailing commas are errors, and so are unknown keys.

## Fewer ads

There is no single switch for ads, so that a new version of settle never changes something your file did not name. This turns off the ones in Windows that settle can change:

```json
{
  "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json",
  "ads": {
    "finishSetup": false,
    "lockScreen": false,
    "mobileDevices": false,
    "settingsApp": false,
    "settingsNotifications": false,
    "share": false,
    "start": false,
    "startPins": false,
    "tips": false
  },
  "lockScreen": { "background": "picture" }
}
```

The last line is there because Windows spotlight, the other kind of lock screen background, always shows its tips. Only Windows can bring back what `startPins` hides. Edge has [its own](docs/settings.md#profileads).

## Commands

| Command | What it does |
|---|---|
| `settle <file>...` | Applies the files; short for `settle apply <file>...` |
| `settle check <file>...` | Lists what differs from the files; changes nothing |
| `settle restore` | Puts back the values from before settle changed them |
| `settle restore --force <key>` | Puts one back even if it has changed since |
| `settle forget <key>` | Keeps the current value, and forgets the one before it |
| `settle forget --all` | Does that for every setting |

### Check, restore, and forget

`restore` and `forget` take no file. They cover your account and the browser profiles you used last and, from an administrator's terminal, the PC. If a setting has changed since settle wrote it, `restore` leaves it alone and asks you to choose. A key is written as in settle's output, such as `windows-user:autoPlay`.

Some changes cannot simply be put back: apps that settle uninstalled, for example. `restore` then lists the steps or says why not.

### Options

By default, settle leaves these alone and tells you which option allows them:

| Option | Allows `apply` and `restore` to |
|---|---|
| `--allow-uia` | Open Settings, File Explorer, or the browser and change a setting there, when there is no other way |
| `--allow-sync` | Change browser settings that sync, which may change them on your other devices too |
| `--allow-browser-close` | End a browser that runs in the background; never one with an open window |

`--skip-policy-controlled` makes `apply` and `check` skip settings that a policy keeps from changing, as on a work PC, instead of reporting them. `-v` works with every command.

### Exit codes

| Code | Meaning |
|---|---|
| 0 | Everything is as it should be, though Windows may need a restart, or a browser may need to start, which settle then says |
| 1 | `check` found differences, or something is left for you to do |
| 2 | A file or the command is invalid, settle runs as the wrong account or without administrator rights it needs, or something failed |

## Supported versions

Windows 11 (build 22000 or later), on x64 and ARM64, and the Stable channels of Edge and Chrome. Windows moves settings around between builds, and settle is developed and tested on build 26100 and later. When it does not recognize what it finds, it reports an error rather than guess.

## Report a bug

[Open an issue](https://github.com/settle-tool/settle/issues) with:

- your Windows build and edition, which `winver` shows;
- the browser's version, if it is about a browser;
- the output of `settle check -v <file>`. Read it before you post it: it can include the names of your browser profile and your Windows account.

[DESIGN.md](DESIGN.md) explains how settle works and why, and lists settings it cannot support. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to build settle, test it, and add a setting.

## License

[MIT](LICENSE)
