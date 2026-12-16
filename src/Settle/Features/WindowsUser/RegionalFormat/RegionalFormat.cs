using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// The account's date and time formats. They are a batch so that running apps are told once, after the last one. A future
/// locale setting joins it and goes first, because changing the locale resets every format.
/// </summary>
internal sealed class RegionalFormat : SettingBatch
{
    static readonly RegionalFormat Batch = new();

    public static IReadOnlyList<Setting> Settings { get; } = [.. RegionalFormatStorage.All.Select(s => new Format(s))];

    public override void Write(SettingContext context, IReadOnlyList<SettingWrite> writes)
    {
        foreach (var write in writes)
            write.Attempt(context);
        if (writes.Any(w => w.Error is null))
            context.RegionalFormats.NotifyChanged();
    }

    sealed class Format(RegionalFormatStorage storage) : Setting
    {
        const string PolicyKey = @"Software\Policies\Microsoft\Control Panel\International";

        readonly RegistryValueName location = new(RegistryRoot.CurrentUser, RegionalFormatStorage.RegistryKey, storage.Name);

        public override FileType FileType => FileType.WindowsUser;
        public override string Key => $"regionalFormat.{storage.Key}";
        public override SettingType Type => storage.Type;
        public override SettingBatch Batch => RegionalFormat.Batch;

        /// <summary>Every Windows account has regional formats.</summary>
        public override bool IsPresent(SettingContext context) => true;

        /// <summary>An account that stores no format, as a new one does not, uses its locale's.</summary>
        public override Reading Read(SettingContext context)
        {
            switch (context.Registry.Read(location))
            {
                case null:
                    return new Reading(null, new TextValue(context.RegionalFormats.LocaleDefault(storage.Format)));
                case StringData { Value: var text } when Type.Accepts(text):
                    return new Reading(new TextValue(text), new TextValue(text));
                case var other:
                    throw new SettingReadException($"{location} holds {other}; expected {Type.Description}.");
            }
        }

        /// <summary>
        /// The policy against user overrides freezes the formats as they are: Windows refuses to change them. A direct
        /// registry write would still take effect, which is why settle never makes one.
        /// </summary>
        public override PolicyReading? ReadPolicy(SettingContext context)
        {
            var freezing = new List<RegistryValueName>();
            foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
            {
                var policy = new RegistryValueName(root, PolicyKey, "PreventUserOverrides");
                switch (context.Registry.Read(policy))
                {
                    case null:
                        break;
                    case DwordData dword:
                        if (dword.Value == 1)
                            freezing.Add(policy);
                        break;
                    case var other:
                        throw new SettingReadException($"{policy} holds {other}; expected a DWORD.");
                }
            }
            return freezing.Count == 0
                ? null
                : new PolicyReading(Read(context).Effective, [], string.Join("; ", freezing.Select(p => $"{p} is 1")));
        }

        /// <summary>
        /// Removing a format first sets the locale's own, so that a policy can refuse the change, then deletes what
        /// Windows stored.
        /// </summary>
        public override void Write(SettingContext context, Value? stored)
        {
            if (stored is TextValue value)
            {
                context.RegionalFormats.Set(storage.Format, value.Text);
                return;
            }
            if (stored is not null)
                throw new ArgumentException($"{QualifiedKey} takes text, not {stored}.", nameof(stored));
            context.RegionalFormats.Set(storage.Format, context.RegionalFormats.LocaleDefault(storage.Format));
            context.Registry.Delete(location);
            foreach (var name in storage.DerivedNames)
                context.Registry.Delete(location with { Name = name });
        }
    }
}
