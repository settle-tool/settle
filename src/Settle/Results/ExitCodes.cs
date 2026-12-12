namespace Settle.Results;

internal static class ExitCodes
{
    /// <summary>Everything is in the desired state.</summary>
    public const int Success = 0;

    /// <summary>Drift found by check, or apply or restore did not fully complete.</summary>
    public const int Incomplete = 1;

    /// <summary>Invalid file or unexpected failure.</summary>
    public const int Error = 2;
}
