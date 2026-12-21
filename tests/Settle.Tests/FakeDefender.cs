using Settle.Windows;

namespace Settle.Tests;

/// <summary>An in-memory Defender, which keeps its preferences in the registry as the real one does.</summary>
internal sealed class FakeDefender(FakeRegistry registry) : IDefender
{
    const string Spynet = @"SOFTWARE\Microsoft\Windows Defender\Spynet";

    public static readonly RegistryValueName MapsReporting = new(RegistryRoot.LocalMachine, Spynet, "SpyNetReporting");
    public static readonly RegistryValueName SubmitSamplesConsent = new(RegistryRoot.LocalMachine, Spynet, "SubmitSamplesConsent");

    /// <summary>Every change asked for, in order.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes every call fail.</summary>
    public bool Fails { get; set; }

    /// <summary>Accepts changes but does not make them, as while Defender's service is stopped or Tamper Protection blocks them.</summary>
    public bool KeepsValues { get; set; }

    public void Set(string preference, byte? value)
    {
        if (Fails)
            throw new IOException("WMI error 0x80041001");
        var name = preference switch
        {
            "MAPSReporting" => MapsReporting,
            "SubmitSamplesConsent" => SubmitSamplesConsent,
            _ => throw new ArgumentException($"Defender has no {preference}.", nameof(preference)),
        };
        Changes.Add($"{preference}={value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "removed"}");
        if (KeepsValues)
            return;
        if (value is { } v)
            registry.Set(name, new DwordData(v));
        else
            registry.Delete(name);
    }
}
