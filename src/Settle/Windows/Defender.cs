namespace Settle.Windows;

/// <summary>Microsoft Defender Antivirus's preferences, so tests can supply an in-memory Defender.</summary>
internal interface IDefender
{
    /// <summary>
    /// Asks Defender to store a preference, or, for null, to remove it. Defender may report success and keep the old value, as
    /// when its service is stopped or Tamper Protection blocks the change, so the caller must read the value back.
    /// </summary>
    /// <param name="preference">The preference's name, for example "MAPSReporting".</param>
    /// <exception cref="IOException">The call failed. The message is the error, such as "WMI error 0x80041001".</exception>
    void Set(string preference, byte? value);
}
