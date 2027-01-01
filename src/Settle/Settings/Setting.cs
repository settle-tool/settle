using Settle.Files;
using Settle.State;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>One key in one file type, and the code that reads and writes it.</summary>
internal abstract class Setting
{
    public abstract FileType FileType { get; }

    /// <summary>The key's path in its file, for example "autoPlay" or "taskbar.search".</summary>
    public abstract string Key { get; }

    public abstract SettingType Type { get; }

    /// <summary>The key as the CLI, the state file, and output name it, for example "windows-user:autoPlay".</summary>
    public string QualifiedKey => $"{FileType.Name}:{Key}";

    /// <summary>The presence probe: whether this PC has the feature. Absence is never inferred from missing storage.</summary>
    public abstract bool IsPresent(SettingContext context);

    /// <summary>The values a PC without the feature satisfies. Usually only "off"; by default, none.</summary>
    public virtual IReadOnlyCollection<Value> AbsenceSatisfies => [];

    /// <summary>
    /// Why the file's value cannot take effect now though the feature is present, as a sentence, or null if it can. Asked only when
    /// the value is not already in effect. Like a feature this PC lacks, it needs the user to act, and settle writes nothing.
    /// </summary>
    public virtual string? Unsatisfiable(SettingContext context, Value desired) => null;

    /// <summary>Reads the setting's stored and effective value, ignoring policy.</summary>
    /// <exception cref="SettingReadException">The storage holds something settle does not understand.</exception>
    public abstract Reading Read(SettingContext context);

    /// <summary>Reads what policy does to the setting, or null when no policy affects it.</summary>
    /// <exception cref="SettingReadException">A policy value holds something settle does not understand.</exception>
    public virtual PolicyReading? ReadPolicy(SettingContext context) => null;

    /// <summary>What must hold while this setting is written, or null if nothing must. Reading never needs it.</summary>
    public virtual WritePrecondition? WritePrecondition => null;

    /// <summary>Which state file holds this setting's original.</summary>
    public virtual StateTarget Target(SettingContext context) => new(FileType);

    /// <summary>What the setting configures when its file does not say, such as a browser profile; null if nothing.</summary>
    public virtual string? DescribeTarget(SettingContext context) => null;

    /// <summary>Whether the setting can sync to the user's other devices. The schema says the same to users.</summary>
    public virtual bool Syncs => false;

    /// <summary>Whether a value written now may reach the user's other devices.</summary>
    public virtual bool WouldSync(SettingContext context) => false;

    /// <summary>
    /// How settle gives the setting a stored value. It can depend on the value, because some changes are easier to make than to undo,
    /// and on the PC, because sync can undo a direct write.
    /// </summary>
    /// <param name="stored">The stored value, or null to remove the storage.</param>
    public virtual WritePath WritePathTo(SettingContext context, Value? stored) => WritePath.Direct;

    /// <summary>The stored value that restoring an original leaves. An original "absent" may have to become the value it means.</summary>
    public virtual Value? Restorable(SettingContext context, Value? original) => original;

    /// <summary>
    /// What is wrong with this setting's value together with the rest of its file, or null if nothing. A rule that spans
    /// keys lives on one of them, so that it is reported once.
    /// </summary>
    public virtual string? Invalid(SettingEntry entry, IReadOnlyList<SettingEntry> file) => null;

    /// <summary>
    /// The setting that is off now and that writing this one through the UI may turn on for a moment, because the UI greys this one
    /// out without it; or null. Whoever writes this one turns it off again, or says in <see cref="SettingContext.LeftOn"/> why not.
    /// </summary>
    public virtual Setting? TurnsOnBriefly(SettingContext context) => null;

    /// <summary>
    /// What the user must do before a value settle has just written takes effect, as a sentence, or null if nothing. A restart of
    /// Windows is in <see cref="SettingContext.RestartNeeded"/> instead, because only the write knows whether it needs one.
    /// </summary>
    public virtual string? ToFinish(SettingContext context, Value? stored) => null;

    /// <summary>The batch that writes this setting together with others, or null if it is written on its own.</summary>
    public virtual SettingBatch? Batch => null;

    /// <summary>Writes a stored value, directly or through the UI. Null removes the storage, which restores an original "absent".</summary>
    /// <exception cref="UiException">The change goes through the UI, and the UI did not behave as expected.</exception>
    public abstract void Write(SettingContext context, Value? stored);
}

internal enum WritePath
{
    /// <summary>Through the storage, or an API for it.</summary>
    Direct,

    /// <summary>Through the UI, and only with --allow-uia. The steps in the setting's schema do the same by hand.</summary>
    Uia,

    /// <summary>Not at all: settle lists the steps in the setting's schema.</summary>
    Manual,
}

/// <param name="Stored">What the setting's storage holds, or null if the storage is absent.</param>
/// <param name="Effective">The value that applies, ignoring policy.</param>
/// <param name="RestartPending">
/// Whether the stored value takes effect only once Windows restarts. It counts as the value already, because running
/// settle again before the restart would change nothing, but each run says that a restart is needed.
/// </param>
internal sealed record Reading(Value? Stored, Value Effective, bool RestartPending = false);

/// <param name="Forces">The only value that can be effective under the policy, or null if it forces none.</param>
/// <param name="Prevents">The values the policy keeps from taking effect, besides every value other than the forced one.</param>
/// <param name="Because">The policy values responsible, as the user would look them up.</param>
internal sealed record PolicyReading(Value? Forces, IReadOnlyCollection<Value> Prevents, string Because);

/// <summary>
/// settle could not make a change, but the user can, by following the setting's manual steps. The message says why, as a
/// clause, for example "the download failed".
/// </summary>
internal class ByHandException(string message) : Exception(message);

/// <summary>settle cannot tell a setting's value. Fail safe: that is an error, never a guess.</summary>
internal class SettingReadException(string message) : Exception(message);

/// <summary>The setting's storage does not exist until the user does something, which the message says.</summary>
internal sealed class SettingNotReadyException(string message) : SettingReadException(message);
