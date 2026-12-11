# settle — Design

Status: draft from the initial design discussion (December 2026). Decisions below are settled unless listed under [Open questions](#open-questions).

## What settle is

settle applies a sparse, intentional set of settings to Windows and browsers from a JSON file. It replaces hand-maintained setup notes for repeatedly configuring PCs and accounts, for example a household with several PCs, each with several Windows accounts. `settle <file>` makes the settings so.

The goals are files that are discoverable through JSON schema IntelliSense, a fast and idempotent check, touching only what the file asks for, being honest about what settle cannot do (every setting carries manual steps), and an open-source codebase that others can extend with settings they care about.

The non-goals are equally important. settle does not export full machine state, because files hold only deliberate choices. It does not enforce settings at every logon; it is a one-time configuration tool with no scheduled tasks. It does not use Group Policy or browser policies. It is not a general-purpose configuration engine, so there are no plugins, expressions, variables, or inter-resource dependencies.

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
| `windows-user` | Per user | Must run unelevated, in the session of the account being configured |
| `edge` | Per user (browser profile) | Must run unelevated, in the user's session |
| `chrome` | Per user (browser profile) | Must run unelevated, in the user's session |

The boundary is the product, not "ships with Windows". Edge and Chrome are separate file types that share one Chromium implementation underneath.

Machine and user scopes stay separate because the main use case is several Windows accounts per PC, each possibly with different user files. User-scope files must not be run elevated as a different account, because that writes to the admin's own registry hive instead of the target user's. settle errors when run in the wrong context.

Schema URLs carry a version (for example `.../windows-user/v1.json`). Adding keys is a non-breaking change. Renaming or removing keys is breaking. Because unknown keys are errors, an older settle will reject a file that uses a newer key, so that error message must say a newer version of settle may support the key.

Illustrative user file (the top-level shape is still open):

```json
{
  "$schema": "https://example.invalid/settle/windows-user/v1.json",
  "autoPlay": { "enabled": false },
  "lockScreen": { "showTips": false }
}
```

## Semantics

**Validation.** The whole file is validated before anything changes. Unknown keys are errors.

**Feature absence.** Each setting has an explicit presence probe; absence is never inferred from missing storage. Each setting declares which of its values absence satisfies, usually only the "off" value. The default is that absence satisfies nothing. A satisfied value on a machine without the feature is a silent success (for example `widgets: off` where there are no widgets). An unsatisfiable value is an error. If the feature exists but its storage moved, that is an "unsupported on this build" error, not absence. A feature that moves elsewhere in a future build gets a new setting at its new location.

**No `default` value.** Files use explicit values only. Defaults vary by edition, build, OEM image, region, and upgrade path, and cannot be verified comprehensively. Instead, the docs show the stock values recorded from verification runs on clean installs, so users who want stock behavior can copy the value.

**Effective state and policy.** Getters report the effective state, including whether a policy controls the setting. If the effective value matches the file, the setting is satisfied regardless of why, and settle writes nothing. If a policy forces a different value, that is an error, because writing the preference would succeed without taking effect. With `--skip-policy-controlled`, such settings are skipped instead (listed with `-v`, exit 0). This lets one file work both on personal machines and on managed ones such as a work PC. When a policy later stops controlling a setting, the next run applies it. If a policy that happened to match is removed, the underlying preference may differ; check reports that drift, and re-running fixes it.

## CLI

| Command | Meaning |
|---|---|
| `settle <file>` | Same as `settle apply <file>` |
| `settle apply <file>` | Make the file's settings so |
| `settle check <file>` | Report drift; change nothing; never uses UIA |
| `settle restore` | Return settle-changed settings in this scope to their pre-settle values |
| `settle restore --force <key>` | Restore one key even if it changed since settle wrote it |
| `settle forget <key>` | Keep the current value and stop tracking the key's original |
| `settle forget --all` | Stop tracking all originals in this scope (changes no settings; `--all` must be explicit) |

Flags: `--enable-uia`, `--allow-sync`, `--restart-explorer`, `--skip-policy-controlled`, `-v`, and `--json` (later).

**Argument parsing.** Subcommand names always win; `settle ./check` forces a file named `check`. A lone argument that is not a subcommand and exists as a file is applied. Otherwise settle reports that no such file exists and, when the word is close to a subcommand, suggests it ("did you mean `settle check`?"). Extensionless files work, which matters for a possible future Linux version.

**Exit codes.**

| Code | Meaning |
|---|---|
| 0 | Everything is in the desired state |
| 1 | Drift found by check, or apply or restore did not fully complete (UIA needed, browser running, sync not allowed, policy conflict without `--skip-policy-controlled`, restore conflict) |
| 2 | Invalid file or unexpected failure |

**Output.** Silent on success. Actionable items go to stderr even without `-v`: a sign-out or Explorer restart is needed, settings that need UIA (with their manual steps), unsatisfiable settings, policy conflicts, sync blocks, and restore conflicts. `-v` lists each change with its old and new values. Results are a structured internal model from day one, so `-v` and `--json` are serializers over it.

## Apply flow

1. Parse and validate the whole file.
2. Verify the execution context (elevation and session) for the file type.
3. Read pass: read each setting's effective state and skip the ones already satisfied. Each unsatisfied setting requests its preconditions on demand (browser running, sync on, UIA needed, policy control). Each precondition is evaluated at most once and cached. All preconditions are therefore known before the first write, but a fully satisfied file never pays for them; for example, it never checks whether the browser is running.
4. Write, recording original values (see [Restore](#original-values-and-restore)).
5. Aggregate side effects and report them. Explorer restarts only with `--restart-explorer`.

Partial apply after a runtime failure is accepted. Applying is idempotent, so fixing the cause and re-running is the recovery. There is no generic re-read after writing; the effective-state getters and the UI verification tier cover the real failure modes.

## Write paths and manual steps

Each setting's write path is `direct`, `uia`, or `manual`. Without `--enable-uia`, apply performs everything else, then exits 1 listing the UIA settings with their manual steps. Manual-only settings are always listed with their steps. Examples include settings behind OS re-authentication (secure-desktop prompts cannot be automated) and Start pins: settle can read the current pins, so check works, but writing them is blocked.

Manual steps hold the UI path and the `ms-settings:` URI when one exists, are tagged with the builds they were verified on, and are English-only in v1. They enable a possible future walkthrough mode that opens each page and tells the user what to change.

Protected storage (Defender settings under Tamper Protection, driver-protected keys) uses UIA or manual paths. Automating the Windows Security UI may look like malware behavior to Defender, so this deserves caution per setting.

## Browsers

**No policies.** Policies need elevation, behave differently from settings made in the UI, and make the browser show "managed by your organization".

**Unprotected preferences.** settle edits the profile's `Preferences` file or databases (search engines live in SQLite) with the browser fully closed, including background and startup-boost processes. If the browser is running, settle fails before writing anything. It never kills the browser unasked.

**Integrity-protected preferences** (for example search engine, homepage, startup pages) are never edited directly. Such edits appear to succeed but are detected and reset on the next launch. settle never computes integrity hashes, since that is a browser-hijacker technique. These settings use UIA on the browser's settings pages when `--enable-uia` is set, or manual steps otherwise.

**No remote debugging protocol**, unless a serious roadblock makes it worth revisiting. Recent Chrome versions ignore remote debugging on the default profile anyway.

**Sync.** Each browser setting records whether it syncs. If sync is on, the setting syncs, and its value would change, apply requires `--allow-sync`, because the change may propagate to the user's other devices. With sync allowed, a remote value may also overwrite the change later. That is documented, by-design behavior the user opted into, and `check` reveals it.

## Original values and restore

settle keeps one state file per scope: user scope under `%LOCALAPPDATA%\settle\`, machine scope under `%ProgramData%\settle\` (writable by admins only). For each key settle has changed, it records the original value (including "absent") at the first change, and the last value settle wrote. Later applies never overwrite an existing original. The state file is on by default, because it is the only way back once `default` is gone; an opt-out flag is planned.

`settle restore` writes a key's original value only if the key's current value still equals settle's last-written value, then deletes the entry. Conflicts resolve as follows:

| Current value | Result |
|---|---|
| Equals settle's last-written value | Restored normally |
| Equals the original | Already restored; entry dropped silently |
| Anything else | Conflict reported with all values. Resolve by setting either value by hand, `restore --force <key>`, or `forget <key>` |

Apply is unconditional, because it acts on explicit current intent. Restore is conditional, because it acts on recorded state that may be stale. The asymmetry is intentional. Restore shares the engine with apply (a write with a per-key precondition), including partial-result reporting and exit codes.

A "track" command was rejected: under these rules it would restore values to what they already are, and it would violate the ownership principle. A sparse `settle snapshot <file>` (current values of the keys in a file, written as a normal settings file) may be added later if a need appears.

## Settings implementation

Each feature is a folder holding a hand-authored schema fragment and C# classes. Schema fragments use an `x-settle` extension for user-facing metadata, with its own meta-schema so that authoring metadata also gets IntelliSense. A build step assembles each file type's schema from the fragments. Tests cross-check schema and code: every schema leaf has exactly one owning implementation, types match, and every implementation's key exists in the schema.

```json
"enabled": {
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
[SettingKey("windows-user", "autoPlay.enabled")]
sealed class AutoPlayEnabled : RegistryBoolSetting
{
    protected override RegistryValue Location { get; } = new(
        RegistryHive.CurrentUser,
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers",
        "DisableAutoplay");

    protected override bool Inverted => true; // stored 1 = AutoPlay off
}
```

The registry location and source in this example are illustrative and have not yet been confirmed with Process Monitor.

Shared base classes cover the common patterns, so simple registry settings stay a few lines. Implementation details (storage, presence probe, which values absence satisfies, write path) live in code. User-facing facts (manual steps, sources, user-visible side effects, whether a setting syncs) live in `x-settle`. Validate this split with the first two or three settings (suggested: an AutoPlay toggle, the regional-format batch, and one browser setting) before writing the rest.

**Batching.** A setting owns either a leaf or a subtree of the schema. Ownership never overlaps. Values that must change together are one setting with an object value, for example `regionalFormat: { shortDate, longDate, shortTime, longTime }`, which is one schema object and one implementation.

**Discovery.** Use Process Monitor filtered to registry writes and deletes from `SystemSettings.exe` and `explorer.exe`, rather than before-and-after snapshot diffs, which are noisy. Debloat and privacy tools are useful research references; check licenses before porting anything.

## Testing and verification

**Fast tier** (every build): real reads and writes in a disposable environment, never on a developer's own machine. For each setting: check, apply, check passes, apply again changes nothing, and restore returns the original.

**UI tier**: apply a value with settle, then use UIA to follow the setting's manual path and assert that the UI shows the same value. This verifies both the mapping and the manual steps, which tend to break together on new builds. UIA in tests does not conflict with "check never uses UIA", since this is test code, not product code. The UI showing the value is a strong proxy for the setting taking effect, not proof; a few settings (for example Widgets, which needs an Explorer restart) warrant manual spot checks.

**Results are cached, and the cache is the verification record.** Each result is keyed on the full Windows build including the monthly update number, the edition (or the browser's major version), the setting's source, and its test source. Changes to shared helpers invalidate everything. Results are committed, and the "verified on" information in the docs comes from them rather than from hand-maintained claims. A runner flag chooses whether staleness means "not verified on this exact build" or "not verified on this build ignoring the monthly update". Running is on demand, never a gate, and stale records stay honest ("last verified on build X").

**Stock values.** Verification runs start from clean installs, so each test records the value it found before changing anything. The docs show these stock values per edition and build.

**Low-upkeep cadence.** Windows Sandbox always matches the host's build, so running the UI tier there after each monthly update verifies the current build with no VM maintenance. It covers only the host's edition and needs Pro or higher. Other editions and builds need VMs.

**Final proof is real use.** The bug template asks for the build, edition, and `settle check -v` output.

## Implementation notes

C#, published as a single file with Native AOT for fast startup. UIA lives in a separate, non-AOT binary, because the common UIA wrappers rely on COM interop that is unlikely to be AOT-compatible. That separation also enforces the `--enable-uia` boundary.

## Open questions

| Topic | Notes |
|---|---|
| Top-level schema shape | Feature names and nesting for each file type; draft against the original setup notes (`Windows 11 Machine Setup.txt`, `Windows 11 User Setup.txt`) |
| Browser profiles | Default profile only, all profiles, or named profiles; browser channels (Beta, Dev, Canary) have separate profile folders |
| Schema hosting | GitHub Pages (stable URL) or raw GitHub links (tied to a branch) |
| Platform | .NET version; x64 and ARM64 builds |
| Distribution | Code signing (unsigned binaries meet SmartScreen and Defender friction); license |
| New-user defaults | Whether to support the Default user profile (the original notes' "copy settings to new user accounts" step) |
| State file | Name of the opt-out flag |
| Snapshot | Whether `settle snapshot <file>` is worth adding |
