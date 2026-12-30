using System.Reflection;
using Settle.Cli;
using Settle.Files;
using Settle.Results;
using Settle.Settings;
using Settle.State;

namespace Settle;

internal static class App
{
    /// <summary>Windows 11's first build. No verification records will ever exist for earlier ones.</summary>
    public const int MinimumOsBuild = 22000;

    public static int Run(IReadOnlyList<string> args, AppEnvironment env)
    {
        var parsed = CommandLine.Parse(args, env.FileExists);
        if (parsed.Error is { } error)
        {
            env.Stderr.WriteLine(error);
            env.Stderr.WriteLine("Run 'settle --help' for usage.");
            return ExitCodes.Error;
        }

        switch (parsed.Command)
        {
            case HelpCommand:
                env.Stdout.Write(Usage.Text);
                return ExitCodes.Success;
            case VersionCommand:
                env.Stdout.WriteLine(Version);
                return ExitCodes.Success;
        }

        if (env.OsBuild < MinimumOsBuild)
        {
            env.Stderr.WriteLine("settle requires Windows 11 or later.");
            return ExitCodes.Error;
        }

        var report = new Report();
        try
        {
            switch (parsed.Command)
            {
                case ApplyCommand apply:
                    if (SettingsFileLoader.LoadAll(apply.Files, env, report) is { } toApply && ContextCheck.Verify(toApply, env, report))
                        Engine.Apply(toApply, new SettingContext(env), apply.Options.SkipPolicyControlled, Allowed(apply.Options), new StateStore(env), report);
                    break;
                case CheckCommand check:
                    if (SettingsFileLoader.LoadAll(check.Files, env, report) is { } files && ContextCheck.Verify(files, env, report))
                        Engine.Check(files, new SettingContext(env), check.Options.SkipPolicyControlled, report);
                    break;
                case RestoreCommand restore:
                    if (ContextCheck.Scope(env, report) is { } toRestore)
                        Restorer.Restore(restore.ForceKey, toRestore, Allowed(restore.Options), new SettingContext(env), new StateStore(env), report);
                    break;
                case ForgetCommand forget:
                    if (ContextCheck.Scope(env, report) is { } toForget)
                        Restorer.Forget(forget.Key, toForget, new SettingContext(env), new StateStore(env), report);
                    break;
                default:
                    throw new InvalidOperationException($"Unhandled command {parsed.Command}.");
            }
        }
        finally
        {
            env.Components.Close();
        }

        var options = parsed.Command switch
        {
            ApplyCommand c => c.Options,
            CheckCommand c => c.Options,
            RestoreCommand c => c.Options,
            ForgetCommand c => c.Options,
            _ => new Options(),
        };
        TextReporter.Write(report, options.Verbose, env.Stdout, env.Stderr);
        return report.ExitCode;
    }

    static Permissions Allowed(Options options) => new(options.AllowUia, options.AllowSync, options.AllowBrowserClose);

    static string Version =>
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";
}
