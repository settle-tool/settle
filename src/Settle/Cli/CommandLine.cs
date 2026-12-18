namespace Settle.Cli;

internal sealed record ParseResult(Command? Command, string? Error)
{
    public static ParseResult Ok(Command command) => new(command, null);

    public static ParseResult Fail(string error) => new(null, error);
}

internal static class CommandLine
{
    const string AllowUia = "--allow-uia";
    const string AllowSync = "--allow-sync";
    const string AllowExplorerRestart = "--allow-explorer-restart";
    const string AllowBrowserClose = "--allow-browser-close";
    const string SkipPolicyControlled = "--skip-policy-controlled";
    const string Verbose = "-v";
    const string Force = "--force";
    const string All = "--all";

    static readonly string[] Subcommands = ["apply", "check", "restore", "forget"];

    static readonly Dictionary<string, string[]> FlagsByCommand = new()
    {
        ["apply"] = [AllowUia, AllowSync, AllowExplorerRestart, AllowBrowserClose, SkipPolicyControlled, Verbose],
        ["check"] = [SkipPolicyControlled, Verbose],
        ["restore"] = [AllowUia, AllowSync, AllowExplorerRestart, AllowBrowserClose, Force, Verbose],
        ["forget"] = [All, Verbose],
    };

    static readonly HashSet<string> KnownFlags = [.. FlagsByCommand.Values.SelectMany(f => f)];

    public static ParseResult Parse(IReadOnlyList<string> args, Func<string, bool> fileExists)
    {
        if (args.Contains("--help") || args.Contains("-h"))
            return ParseResult.Ok(new HelpCommand());
        if (args.Contains("--version"))
            return ParseResult.Ok(new VersionCommand());

        var positionals = new List<string>();
        var flags = new HashSet<string>();
        string? forceKey = null;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == Force)
            {
                if (forceKey is not null)
                    return ParseResult.Fail("--force can be given only once.");
                if (i + 1 >= args.Count || args[i + 1].StartsWith('-'))
                    return ParseResult.Fail("--force needs a key, for example 'settle restore --force windows-user:autoPlay'.");
                forceKey = args[++i];
                flags.Add(Force);
            }
            else if (arg.Length > 1 && arg.StartsWith('-'))
            {
                if (!KnownFlags.Contains(arg))
                    return ParseResult.Fail($"Unknown option '{arg}'.");
                flags.Add(arg);
            }
            else
            {
                positionals.Add(arg);
            }
        }

        if (positionals.Count == 0)
            return ParseResult.Fail("No file or command given.");

        // Subcommand names always win; './check' names a file.
        string command;
        List<string> operands;
        if (Subcommands.Contains(positionals[0]))
        {
            command = positionals[0];
            operands = positionals[1..];
        }
        else
        {
            command = "apply";
            operands = positionals;
            if (!fileExists(positionals[0]))
                return ParseResult.Fail(NoSuchFile(positionals[0], suggestSubcommand: true));
        }

        foreach (var flag in flags)
        {
            if (!FlagsByCommand[command].Contains(flag))
                return ParseResult.Fail($"{flag} does not apply to 'settle {command}'.");
        }

        var options = new Options
        {
            AllowUia = flags.Contains(AllowUia),
            AllowSync = flags.Contains(AllowSync),
            AllowExplorerRestart = flags.Contains(AllowExplorerRestart),
            AllowBrowserClose = flags.Contains(AllowBrowserClose),
            SkipPolicyControlled = flags.Contains(SkipPolicyControlled),
            Verbose = flags.Contains(Verbose),
        };

        switch (command)
        {
            case "apply" or "check":
                if (operands.Count == 0)
                    return ParseResult.Fail($"'settle {command}' needs at least one file.");
                if (operands.FirstOrDefault(f => !fileExists(f)) is { } missing)
                    return ParseResult.Fail(NoSuchFile(missing, suggestSubcommand: false));
                return ParseResult.Ok(command == "apply"
                    ? new ApplyCommand(operands, options)
                    : new CheckCommand(operands, options));

            case "restore":
                if (operands.Count > 0)
                    return ParseResult.Fail("'settle restore' takes no files; it restores what settle changed in this scope.");
                return ParseResult.Ok(new RestoreCommand(forceKey, options));

            default: // forget
                var all = flags.Contains(All);
                return (operands.Count, all) switch
                {
                    (0, false) => ParseResult.Fail("'settle forget' needs a key, or --all to forget every key in this scope."),
                    (0, true) => ParseResult.Ok(new ForgetCommand(null, options)),
                    (1, false) => ParseResult.Ok(new ForgetCommand(operands[0], options)),
                    (_, true) => ParseResult.Fail("Give 'settle forget' a key or --all, not both."),
                    _ => ParseResult.Fail("'settle forget' takes one key."),
                };
        }
    }

    static string NoSuchFile(string path, bool suggestSubcommand)
    {
        var message = $"No such file: '{path}'.";
        if (!suggestSubcommand)
            return message;
        var near = Subcommands.FirstOrDefault(s => EditDistance(s, path) <= 2);
        return near is null ? message : $"{message} Did you mean 'settle {near}'?";
    }

    static int EditDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
            previous[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
