using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether Windows favors a game that is running over other programs.</summary>
internal sealed class GameMode : RegistryBoolSetting
{
    /// <summary>
    /// Settings has no Game Mode page under this policy, but the stored value stays. Whether the policy turns Game Mode off
    /// everywhere is unverified, so it does not count as forcing false.
    /// </summary>
    static readonly RegistryPolicy NotAllowed = RegistryPolicy.When(
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowAutoGameMode"), 0, BoolValue.False, otherwise: 1);

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "gameMode";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");

    protected override bool WhenMissing => true;

    public override bool IsPresent(SettingContext context) => true;

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        RegistryPolicy.Read(context, [NotAllowed]) is { } policy ? policy with { Forces = null, Prevents = [BoolValue.True] } : null;
}
