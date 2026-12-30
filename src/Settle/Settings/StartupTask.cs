using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// Whether a packaged app starts at sign-in. Its package declares a startup task, and Windows keeps the task's state, a
/// StartupTaskState, per account. Settings changes that state, and Windows honors one that another program writes.
/// </summary>
/// <param name="family">The app's package family.</param>
/// <param name="task">The task's ID in the package's manifest, which must turn the task on, because that applies until a state is stored.</param>
internal sealed class StartupTask(string id, string family, string task) : Setting
{
    const uint Disabled = 0;
    const uint DisabledByUser = 1;
    const uint Enabled = 2;
    const uint DisabledByPolicy = 3;
    const uint EnabledByPolicy = 4;

    const string SystemPolicies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    const string ExplorerPolicies = @"Microsoft\Windows\CurrentVersion\Policies\Explorer";

    static readonly IReadOnlyList<RegistryPolicy> Policies =
    [
        new(new(RegistryRoot.LocalMachine, SystemPolicies, "EnableFullTrustStartupTasks"), new Dictionary<uint, Value?> { [0] = BoolValue.False, [1] = BoolValue.True, [2] = null }),
        RegistryPolicy.When(new(RegistryRoot.LocalMachine, SystemPolicies, "SupportFullTrustStartupTasks"), 0, BoolValue.False, otherwise: 1),
        RegistryPolicy.When(new(RegistryRoot.LocalMachine, $@"SOFTWARE\{ExplorerPolicies}", "DisableCurrentUserRun"), 1, BoolValue.False, otherwise: 0),
        RegistryPolicy.When(new(RegistryRoot.CurrentUser, $@"Software\{ExplorerPolicies}", "DisableCurrentUserRun"), 1, BoolValue.False, otherwise: 0),
    ];

    readonly string key =
        $@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\{family}\{task}";

    RegistryValueName State => Value("State");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => $"startupApps.{id}";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => context.Env.PackageInstalled(family);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override Reading Read(SettingContext context)
    {
        if (ReadState(context) is not { } state)
            return new Reading(null, BoolValue.True);
        var value = state is Enabled or EnabledByPolicy ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    /// <summary>The policies do not change the task's state, but Windows can also store there that a policy decides it.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, Policies) ?? ReadState(context) switch
    {
        DisabledByPolicy => new PolicyReading(BoolValue.False, [], $"{State} is {DisabledByPolicy}"),
        EnabledByPolicy => new PolicyReading(BoolValue.True, [], $"{State} is {EnabledByPolicy}"),
        _ => null,
    };

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is null)
        {
            // Windows makes the key again when it next needs the task.
            context.Registry.DeleteKey(RegistryRoot.CurrentUser, key);
        }
        else if (stored == BoolValue.True)
        {
            // Without the first, Windows would not start an app that was never opened.
            context.Registry.Write(Value("UserEnabledStartupOnce"), new DwordData(1));
            context.Registry.Write(State, new DwordData(Enabled));
        }
        else if (stored == BoolValue.False)
        {
            context.Registry.Write(Value("LastDisabledTime"), new QwordData((ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            context.Registry.Write(State, new DwordData(DisabledByUser));
        }
        else
        {
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored.ToJson()}.", nameof(stored));
        }
    }

    uint? ReadState(SettingContext context) => context.Registry.Read(State) switch
    {
        null => null,
        DwordData { Value: Disabled or DisabledByUser or Enabled or DisabledByPolicy or EnabledByPolicy } state => state.Value,
        var other => throw new SettingReadException($"{State} holds {other}; expected {Disabled} to {EnabledByPolicy}."),
    };

    RegistryValueName Value(string name) => new(RegistryRoot.CurrentUser, key, name);
}
