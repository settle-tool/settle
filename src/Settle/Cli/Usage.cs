namespace Settle.Cli;

internal static class Usage
{
    public const string Text = """
        Usage:
          settle <file>...                 Same as settle apply <file>...
          settle apply <file>...           Make the files' settings so
          settle check <file>...           Report drift; change nothing
          settle restore [--force <key>]   Return settings settle changed to their original values
          settle forget <key> | --all      Stop tracking original values; change no settings

        Options:
          --allow-uia                Let apply and restore change settings through the UI
          --allow-sync               Let apply and restore change browser settings that sync
          --allow-explorer-restart   Let apply and restore restart Explorer
          --allow-browser-close      Let apply and restore end a browser that runs in the background
          --skip-policy-controlled   Skip settings a policy controls instead of failing
          -v                         List each change
          --help, --version

        """;
}
