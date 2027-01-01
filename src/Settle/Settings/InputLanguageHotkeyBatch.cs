using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>Which input language hotkey: the one that switches languages, or the one that switches a language's keyboard layouts.</summary>
internal enum Hotkey
{
    Language,
    Layout,
}

/// <summary>A Keyboard Layout\Toggle key that holds an account's hotkeys.</summary>
/// <param name="Hive">The hive under HKU that must be loaded already, or null for the account running settle and for a hive that settle loads.</param>
/// <param name="Account">Whose hotkeys these are, for messages.</param>
internal sealed record ToggleKey(RegistryRoot Root, string Key, string? Hive, string Account);

/// <summary>
/// An account's two input language hotkeys, as the Change Key Sequence dialog stores them: REG_SZ codes in its
/// Keyboard Layout\Toggle key. They are a batch because, while Layout Hotkey is absent, the dialog derives the layout's
/// hotkey from the language's, and because a key combination can move from one to the other only if both are written.
/// Text Services (ctfmon) reads the values as soon as they change, so nothing needs to be told.
/// </summary>
internal abstract class InputLanguageHotkeyBatch : SettingBatch
{
    public const string Toggle = @"Keyboard Layout\Toggle";

    public static readonly SettingType Type =
        SettingType.Choice("a key combination", orFalse: true, "leftAltShift", "ctrlShift", "graveAccent");

    internal static readonly TextValue LeftAltShift = new("leftAltShift");
    internal static readonly TextValue CtrlShift = new("ctrlShift");

    /// <summary>The codes the dialog writes. It shows 5 as not assigned, but never writes it, so settle treats it as unreadable.</summary>
    static readonly (string Code, Value Value)[] Codes =
        [("1", LeftAltShift), ("2", CtrlShift), ("3", BoolValue.False), ("4", new TextValue("graveAccent"))];

    protected InputLanguageHotkeyBatch() => Settings = [new HotkeySetting(this, Hotkey.Language), new HotkeySetting(this, Hotkey.Layout)];

    /// <summary>The two settings, the language's first.</summary>
    public IReadOnlyList<Setting> Settings { get; }

    public abstract FileType FileType { get; }

    /// <summary>The path of the group that holds the two keys, for example "inputLanguageHotkeys".</summary>
    public abstract string Group { get; }

    /// <summary>Where the hotkeys are. Several keys must hold the same values, because state keeps one original.</summary>
    protected abstract IReadOnlyList<ToggleKey> Keys { get; }

    /// <summary>Loads the hive that holds the keys, if Windows does not keep it loaded, for one read or write.</summary>
    protected virtual IDisposable? LoadHive(SettingContext context) => null;

    public static string Leaf(Hotkey hotkey) => hotkey == Hotkey.Language ? "switchInputLanguage" : "switchKeyboardLayout";

    static string ValueName(Hotkey hotkey) => hotkey == Hotkey.Language ? "Language Hotkey" : "Layout Hotkey";

    static Hotkey Other(Hotkey hotkey) => hotkey == Hotkey.Language ? Hotkey.Layout : Hotkey.Language;

    public Reading Read(SettingContext context, Hotkey hotkey)
    {
        using var hive = LoadHive(context);
        var readings = Keys.Select(k => ReadState(context, k).Reading(hotkey)).ToList();
        if (readings.Distinct().Count() == 1)
            return readings[0];
        var each = Keys.Zip(readings, (k, r) => $"{k.Account} has {r.Stored?.ToJson() ?? "none of its own"}").ToList();
        throw new SettingReadException(
            $"the system accounts' hotkeys differ ({string.Join(", ", each[..^1])}, and {each[^1]}), and settle could restore only one. "
            + "Make them the same with 'Copy settings...' on the Administrative tab of the Region control panel, then run settle again.");
    }

    /// <summary>A hive that is not loaded must not read as one without hotkeys. A missing Toggle key holds none.</summary>
    static State ReadState(SettingContext context, ToggleKey key)
    {
        if (key.Hive is { } hive && !context.Registry.KeyExists(RegistryRoot.Users, hive))
            throw new SettingReadException($@"HKU\{hive} does not exist.");
        var language = Code(context, Name(key, "Language Hotkey"));
        return new State(language, language is null ? Code(context, Name(key, "Hotkey")) : null, Code(context, Name(key, "Layout Hotkey")));
    }

    static RegistryValueName Name(ToggleKey key, string name) => new(key.Root, key.Key, name);

    static Value? Code(SettingContext context, RegistryValueName name) => context.Registry.Read(name) switch
    {
        null => null,
        StringData { Value: var code } when Codes.Any(c => c.Code == code) => Codes.First(c => c.Code == code).Value,
        var other => throw new SettingReadException($"{name} holds {other}, which settle does not recognize."),
    };

    static StringData Data(Value value) => new(Codes.First(c => c.Value == value).Code);

    /// <summary>
    /// Writes each hotkey. One written without the other must leave the other's effective value as it was, which takes
    /// writing the other's derived value while it is absent, and cannot take a combination the other uses.
    /// </summary>
    public override void Write(SettingContext context, IReadOnlyList<SettingWrite> writes)
    {
        foreach (var write in writes)
        {
            var hotkey = ((HotkeySetting)write.Setting).Hotkey;
            write.Attempt(context, first: writes.Count == 1 ? () => KeepOther(context, hotkey, write.Stored) : null);
        }
    }

    void KeepOther(SettingContext context, Hotkey hotkey, Value? stored)
    {
        using var hive = LoadHive(context);
        var other = Other(hotkey);
        var states = Keys.Select(k => (Key: k, Before: ReadState(context, k))).ToList();
        foreach (var (_, before) in states)
        {
            var kept = before.Effective(other);
            if (before.With(hotkey, stored).Effective(hotkey) is var after && after != BoolValue.False && after == kept)
                throw new ByHandException($"{Leaf(other)} already uses {kept}, and one key combination can switch only one of them");
        }
        foreach (var (key, before) in states)
        {
            var kept = before.Effective(other);
            if (before.With(hotkey, stored).Effective(other) != kept)
                context.Registry.Write(Name(key, ValueName(other)), Data(kept));
        }
    }

    public void Write(SettingContext context, Hotkey hotkey, Value? stored)
    {
        if (stored is not null && !Codes.Any(c => c.Value == stored))
            throw new ArgumentException($"{Group}.{Leaf(hotkey)} takes {Type.Description}, not {stored}.", nameof(stored));
        using var hive = LoadHive(context);
        foreach (var key in Keys)
        {
            var name = Name(key, ValueName(hotkey));
            if (stored is null)
                context.Registry.Delete(name);
            else
                context.Registry.Write(name, Data(stored));
        }
    }

    /// <summary>What one Toggle key holds.</summary>
    /// <param name="Legacy">The older Hotkey value, which the dialog uses while Language Hotkey is absent. settle never writes it.</param>
    sealed record State(Value? Language, Value? Legacy, Value? Layout)
    {
        public Value Effective(Hotkey hotkey)
        {
            var language = Language ?? Legacy ?? LeftAltShift;
            return hotkey == Hotkey.Language ? language : Layout ?? (language == LeftAltShift ? CtrlShift : LeftAltShift);
        }

        public Reading Reading(Hotkey hotkey) => new(hotkey == Hotkey.Language ? Language : Layout, Effective(hotkey));

        public State With(Hotkey hotkey, Value? stored) =>
            hotkey == Hotkey.Language ? this with { Language = stored } : this with { Layout = stored };
    }

    sealed class HotkeySetting(InputLanguageHotkeyBatch batch, Hotkey hotkey) : Setting
    {
        public Hotkey Hotkey => hotkey;
        public override FileType FileType => batch.FileType;
        public override string Key => $"{batch.Group}.{Leaf(hotkey)}";
        public override SettingType Type => InputLanguageHotkeyBatch.Type;
        public override SettingBatch Batch => batch;

        /// <summary>Every Windows account has input language hotkeys.</summary>
        public override bool IsPresent(SettingContext context) => true;

        public override Reading Read(SettingContext context) => batch.Read(context, hotkey);

        public override void Write(SettingContext context, Value? stored) => batch.Write(context, hotkey, stored);

        /// <summary>The language's setting checks the pair, so that the error appears once.</summary>
        public override string? Invalid(SettingEntry entry, IReadOnlyList<SettingEntry> file)
        {
            if (hotkey != Hotkey.Language || entry.Desired == BoolValue.False)
                return null;
            var layout = batch.Settings[1];
            return file.Any(e => e.Setting == layout && e.Desired == entry.Desired)
                ? $"'{Key}' and '{layout.Key}' are both {entry.Desired}, but one key combination can switch only one of them."
                : null;
        }
    }
}
