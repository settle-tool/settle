using System.Runtime.CompilerServices;

namespace Settle.Tests;

/// <summary>
/// A test that changes real settings. It runs only where SETTLE_DISPOSABLE_ENVIRONMENT=1, which only CI and the
/// Windows Sandbox script set, and is skipped everywhere else, so a developer's own machine is never touched.
/// Runs that must include these tests pass -failSkips, so a missing marker fails instead of passing silently.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class DisposableFactAttribute : FactAttribute
{
    public DisposableFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = "Changes real settings; runs only where SETTLE_DISPOSABLE_ENVIRONMENT=1 (CI and the Windows Sandbox script).";
        SkipType = typeof(DisposableEnvironment);
        SkipUnless = nameof(DisposableEnvironment.IsMarked);
    }
}

/// <inheritdoc cref="DisposableFactAttribute"/>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class DisposableTheoryAttribute : TheoryAttribute
{
    public DisposableTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = "Changes real settings; runs only where SETTLE_DISPOSABLE_ENVIRONMENT=1 (CI and the Windows Sandbox script).";
        SkipType = typeof(DisposableEnvironment);
        SkipUnless = nameof(DisposableEnvironment.IsMarked);
    }
}

public static class DisposableEnvironment
{
    public const string Marker = "SETTLE_DISPOSABLE_ENVIRONMENT";

    public static bool IsMarked => Environment.GetEnvironmentVariable(Marker) == "1";
}
