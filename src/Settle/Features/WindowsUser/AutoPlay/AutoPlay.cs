using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

internal sealed class AutoPlay : RegistryBoolSetting
{
    const string PolicyKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";

    /// <summary>
    /// The NoDriveTypeAutoRun bits for drives that get AutoPlay: removable (0x4), fixed (0x8), CD and DVD (0x20), and
    /// RAM disks (0x40). The others cover unknown, network, and rootless drives, which the stock value 0x91 already
    /// blocks.
    /// </summary>
    const uint DriveTypes = 0x04 | 0x08 | 0x20 | 0x40;

    static readonly RegistryRoot[] PolicyRoots = [RegistryRoot.LocalMachine, RegistryRoot.CurrentUser];

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "autoPlay";

    protected override RegistryValueName Location { get; } = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay");

    protected override bool Inverted => true; // stored 1 = AutoPlay off

    protected override bool WhenMissing => true;

    /// <summary>The Shell Hardware Detection service runs AutoPlay.</summary>
    public override bool IsPresent(SettingContext context) =>
        context.Registry.KeyExists(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\ShellHWDetection");

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>
    /// Any policy value that stops AutoPlay somewhere keeps true from taking effect. Policy makes AutoPlay off only when
    /// every value that exists stops it everywhere, because which value wins when both scopes set one is unverified.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context)
    {
        var driveTypes = new List<(RegistryValueName Name, uint Value)>();
        var nonVolume = new List<(RegistryValueName Name, uint Value)>();
        foreach (var root in PolicyRoots)
        {
            var name = new RegistryValueName(root, PolicyKey, "NoDriveTypeAutoRun");
            switch (context.Registry.Read(name))
            {
                case null:
                    break;
                case DwordData dword:
                    driveTypes.Add((name, dword.Value));
                    break;
                case var other:
                    throw new SettingReadException($"{name} holds {other}; expected a DWORD.");
            }
        }
        foreach (var root in PolicyRoots)
        {
            var name = new RegistryValueName(root, PolicyKey, "NoAutoplayfornonVolume");
            switch (context.Registry.Read(name))
            {
                case null:
                    break;
                case DwordData { Value: 0 or 1 } dword:
                    nonVolume.Add((name, dword.Value));
                    break;
                case var other:
                    throw new SettingReadException($"{name} holds {other}; expected 0 or 1.");
            }
        }

        var stopping = driveTypes.Where(d => (d.Value & DriveTypes) != 0).Select(d => $"{d.Name} is 0x{d.Value:X2}")
            .Concat(nonVolume.Where(n => n.Value == 1).Select(n => $"{n.Name} is 1"))
            .ToList();
        if (stopping.Count == 0)
            return null;

        var everywhere = driveTypes.Count > 0 && driveTypes.All(d => (d.Value & DriveTypes) == DriveTypes)
            && nonVolume.Count > 0 && nonVolume.All(n => n.Value == 1);
        return new PolicyReading(everywhere ? BoolValue.False : null, [BoolValue.True], string.Join("; ", stopping));
    }
}
