using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// A setting stored in one or more registry values. Each file value has a form that settle writes: what each value holds,
/// or that it is absent. Any other combination is unreadable, unless Windows itself leaves it and shows it as one value.
/// </summary>
internal abstract class RegistrySetting : Setting
{
    /// <summary>The registry values, in the order each form lists their data.</summary>
    protected abstract IReadOnlyList<RegistryValueName> Locations { get; }

    /// <summary>
    /// Each file value and what each location holds for it, null meaning absent. The first form of a value is the one settle
    /// writes; later ones are other states Windows leaves for the same value.
    /// </summary>
    protected abstract IReadOnlyList<Form> Forms { get; }

    /// <summary>The value that applies when every location is absent, unless a form says so.</summary>
    protected abstract Value WhenMissing { get; }

    /// <summary>Policies that force a value, if any.</summary>
    protected virtual IReadOnlyList<RegistryPolicy> Policies => [];

    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, Policies);

    public override Reading Read(SettingContext context)
    {
        var data = Locations.Select(context.Registry.Read).ToList();
        if (Forms.FirstOrDefault(f => f.Data.SequenceEqual(data)) is { } form)
            return new Reading(form.Value, form.Value);
        if (data.All(d => d is null))
            return new Reading(null, WhenMissing);
        var held = Locations.Zip(data, (location, d) => $"{location} {(d is null ? "is absent" : $"holds {d}")}");
        throw new SettingReadException($"{string.Join(", and ", held)}, which settle does not recognize.");
    }

    public override void Write(SettingContext context, Value? stored)
    {
        IReadOnlyList<RegistryData?> data = stored is null
            ? [.. Locations.Select(_ => (RegistryData?)null)]
            : Forms.FirstOrDefault(f => f.Value == stored)?.Data
                ?? throw new ArgumentException($"{QualifiedKey} takes {Type.Description}, not {stored}.", nameof(stored));
        foreach (var (location, d) in Locations.Zip(data))
        {
            if (d is null)
                context.Registry.Delete(location);
            else
                context.Registry.Write(location, d);
        }
    }

    /// <param name="Data">What each location holds for the value, null meaning absent.</param>
    protected sealed record Form(Value Value, params IReadOnlyList<RegistryData?> Data);

    /// <summary>The forms of a boolean stored in one DWORD.</summary>
    protected static IReadOnlyList<Form> Bool(uint on, uint off) =>
        [new(BoolValue.True, new DwordData(on)), new(BoolValue.False, new DwordData(off))];
}

/// <summary>A policy stored as a DWORD, and the setting value it forces for each data it can hold.</summary>
/// <param name="Forces">Each data the policy can hold, and the value it forces, or null where it has no effect.</param>
internal sealed record RegistryPolicy(RegistryValueName Name, IReadOnlyDictionary<uint, Value?> Forces)
{
    /// <summary>A policy that forces a value when it holds <paramref name="data"/>, and has no effect when it holds <paramref name="otherwise"/>.</summary>
    public static RegistryPolicy When(RegistryValueName name, uint data, Value forces, uint otherwise) =>
        new(name, new Dictionary<uint, Value?> { [data] = forces, [otherwise] = null });

    /// <summary>
    /// What these policies do together. Where which one wins is unverified, they force a value only if every policy that
    /// forces one agrees; otherwise each value they force is kept from taking effect.
    /// </summary>
    public static PolicyReading? Read(SettingContext context, IEnumerable<RegistryPolicy> policies)
    {
        var forcing = new List<(RegistryValueName Name, uint Data, Value Value)>();
        foreach (var policy in policies)
        {
            switch (context.Registry.Read(policy.Name))
            {
                case null:
                    break;
                case DwordData { Value: var data } when policy.Forces.TryGetValue(data, out var forced):
                    if (forced is not null)
                        forcing.Add((policy.Name, data, forced));
                    break;
                case var other:
                    throw new SettingReadException(
                        $"{policy.Name} holds {other}; expected {string.Join(" or ", policy.Forces.Keys)}.");
            }
        }
        if (forcing.Count == 0)
            return null;
        var because = string.Join("; ", forcing.Select(f => $"{f.Name} is {f.Data}"));
        var values = forcing.Select(f => f.Value).Distinct().ToList();
        return values.Count == 1 ? new PolicyReading(values[0], [], because) : new PolicyReading(null, values, because);
    }
}
