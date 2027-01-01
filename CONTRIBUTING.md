# Contributing to settle

**Never run `settle apply`, `settle restore`, or the tests that change settings on a PC you care about.** Use Windows Sandbox or a virtual machine. `settle check` changes nothing, and `dotnet test` skips the tests that do.

## Build and test

You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). From the root of the repository:

```powershell
dotnet test --solution settle.slnx
```

This builds everything and runs the tests that are safe on any PC. To run only some of them, name a class:

```powershell
dotnet test --solution settle.slnx --filter-class "*.SchemaTests"
```

## Publish the program

Users get a single `settle.exe`, compiled with Native AOT. That also needs Microsoft's C++ linker and a Windows SDK, about 1.8 GB, which you can install once without Visual Studio itself:

```powershell
winget install --id Microsoft.VisualStudio.BuildTools --exact --override "--passive --wait --norestart --config $PWD\.vsconfig"
```

Then publish it to the `publish` folder:

```powershell
dotnet publish src/Settle/Settle.csproj -c Release -r win-x64 -o publish
```

`.vsconfig` lists only the tools for x64. CI publishes for ARM64.

## Test real changes

The tests that change settings run in Windows Sandbox, which needs Windows 11 Pro or higher and has to be turned on in "Turn Windows features on or off". All of them take about 20 minutes, so name the ones you need:

```powershell
tools\sandbox\Test-FastTier.ps1 -Method AutoPlay_*
```

Every pull request runs all of them on CI, also against the published program. Some settings can be tested only there, because the sandbox lacks parts of Windows.

Never set `SETTLE_DISPOSABLE_ENVIRONMENT` on your own PC. It is what lets these tests run.

## Add a setting

Please open an issue before you start, because some settings are left out on purpose. [DESIGN.md](DESIGN.md) has the rules; the ones that matter first are [how keys are named](DESIGN.md#settings-file-shape) and [how settle may change a setting](DESIGN.md#write-paths-and-manual-steps). A setting whose value cannot be read without opening the UI cannot be supported.

1. Find out where Windows or the browser stores the setting, in the sandbox. Process Monitor helps.
2. Create a folder under `src/Settle/Features/` with a class and a schema fragment. [AutoPlay](src/Settle/Features/WindowsUser/AutoPlay) is a simple example. The fragment holds the description, the manual steps, and under `sources` how you know what you know, including the Windows build or browser version.
3. Add the setting to the list in `src/Settle/Settings/Catalog.cs`.
4. Write the tests first, and watch them fail before you make them pass.
5. Regenerate `schemas/` and `docs/settings.md`, which are never edited by hand:

   ```powershell
   $env:SETTLE_UPDATE_SCHEMAS = 1; dotnet test --solution settle.slnx; Remove-Item Env:SETTLE_UPDATE_SCHEMAS
   ```

Keep usernames, computer names, account IDs (SIDs), and personal paths out of everything you commit, and do not commit Process Monitor captures or registry exports.
