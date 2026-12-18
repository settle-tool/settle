using Settle.Cli;

namespace Settle.Tests;

public class CommandLineTests
{
    static readonly HashSet<string> ExistingFiles = ["user.json", "edge.json", "check", "./check"];

    static ParseResult Parse(params string[] args) => CommandLine.Parse(args, ExistingFiles.Contains);

    static Command Ok(params string[] args)
    {
        var result = Parse(args);
        Assert.Null(result.Error);
        return result.Command!;
    }

    static string Fail(params string[] args)
    {
        var result = Parse(args);
        Assert.Null(result.Command);
        return result.Error!;
    }

    [Fact]
    public void A_file_alone_is_applied()
    {
        var apply = Assert.IsType<ApplyCommand>(Ok("user.json"));
        Assert.Equal(["user.json"], apply.Files);
    }

    [Fact]
    public void Several_files_are_applied_with_or_without_the_subcommand()
    {
        Assert.Equal(["user.json", "edge.json"], Assert.IsType<ApplyCommand>(Ok("user.json", "edge.json")).Files);
        Assert.Equal(["user.json", "edge.json"], Assert.IsType<ApplyCommand>(Ok("apply", "user.json", "edge.json")).Files);
        Assert.Equal(["user.json", "edge.json"], Assert.IsType<CheckCommand>(Ok("check", "user.json", "edge.json")).Files);
    }

    [Fact]
    public void Subcommand_names_win_over_files_with_the_same_name()
    {
        Assert.IsType<CheckCommand>(Ok("check", "user.json"));
        Assert.Contains("needs at least one file", Fail("check"));
    }

    [Fact]
    public void A_path_forces_a_file_named_like_a_subcommand()
    {
        Assert.Equal(["./check"], Assert.IsType<ApplyCommand>(Ok("./check")).Files);
    }

    [Fact]
    public void A_missing_file_close_to_a_subcommand_suggests_it()
    {
        Assert.Equal("No such file: 'chek'. Did you mean 'settle check'?", Fail("chek"));
        Assert.Equal("No such file: 'chek'. Did you mean 'settle check'?", Fail("chek", "user.json"));
    }

    [Fact]
    public void A_missing_file_far_from_any_subcommand_has_no_suggestion()
    {
        Assert.Equal("No such file: 'missing.json'.", Fail("missing.json"));
    }

    [Fact]
    public void Every_file_must_exist()
    {
        Assert.Equal("No such file: 'missing.json'.", Fail("user.json", "missing.json"));
        Assert.Equal("No such file: 'missing.json'.", Fail("check", "user.json", "missing.json"));
    }

    [Fact]
    public void Flags_can_appear_anywhere()
    {
        var apply = Assert.IsType<ApplyCommand>(Ok("--allow-uia", "user.json", "-v", "--allow-sync"));
        Assert.True(apply.Options.AllowUia);
        Assert.True(apply.Options.AllowSync);
        Assert.True(apply.Options.Verbose);
        Assert.False(apply.Options.AllowExplorerRestart);
        Assert.False(apply.Options.AllowBrowserClose);
        Assert.False(apply.Options.SkipPolicyControlled);
    }

    [Fact]
    public void Apply_and_restore_accept_allow_browser_close()
    {
        Assert.True(Assert.IsType<ApplyCommand>(Ok("user.json", "--allow-browser-close")).Options.AllowBrowserClose);
        Assert.True(Assert.IsType<RestoreCommand>(Ok("restore", "--allow-browser-close")).Options.AllowBrowserClose);
    }

    [Theory]
    [InlineData("--allow-uia")]
    [InlineData("--allow-sync")]
    [InlineData("--allow-explorer-restart")]
    [InlineData("--allow-browser-close")]
    public void Check_rejects_flags_that_allow_changes(string flag)
    {
        Assert.Equal($"{flag} does not apply to 'settle check'.", Fail("check", "user.json", flag));
    }

    [Fact]
    public void Check_accepts_skip_policy_controlled()
    {
        Assert.True(Assert.IsType<CheckCommand>(Ok("check", "user.json", "--skip-policy-controlled")).Options.SkipPolicyControlled);
    }

    [Fact]
    public void An_implicit_apply_names_apply_when_rejecting_a_flag()
    {
        Assert.Equal("--all does not apply to 'settle apply'.", Fail("user.json", "--all"));
    }

    [Fact]
    public void Unknown_options_are_errors()
    {
        Assert.Equal("Unknown option '--json'.", Fail("user.json", "--json"));
    }

    [Fact]
    public void Restore_takes_an_optional_forced_key()
    {
        Assert.Null(Assert.IsType<RestoreCommand>(Ok("restore")).ForceKey);
        Assert.Equal("windows-user:autoPlay", Assert.IsType<RestoreCommand>(Ok("restore", "--force", "windows-user:autoPlay")).ForceKey);
        Assert.Contains("--force needs a key", Fail("restore", "--force"));
        Assert.Contains("--force needs a key", Fail("restore", "--force", "-v"));
        Assert.Contains("takes no files", Fail("restore", "user.json"));
    }

    [Fact]
    public void Forget_takes_a_key_or_an_explicit_all()
    {
        Assert.Equal("autoPlay", Assert.IsType<ForgetCommand>(Ok("forget", "autoPlay")).Key);
        Assert.Null(Assert.IsType<ForgetCommand>(Ok("forget", "--all")).Key);
        Assert.Contains("--all to forget every key", Fail("forget"));
        Assert.Contains("not both", Fail("forget", "autoPlay", "--all"));
        Assert.Contains("takes one key", Fail("forget", "a", "b"));
    }

    [Fact]
    public void Help_and_version_win_over_everything_else()
    {
        Assert.IsType<HelpCommand>(Ok("check", "--help"));
        Assert.IsType<HelpCommand>(Ok("-h"));
        Assert.IsType<VersionCommand>(Ok("--version"));
    }

    [Fact]
    public void No_arguments_is_an_error()
    {
        Assert.Equal("No file or command given.", Fail());
        Assert.Equal("No file or command given.", Fail("-v"));
    }
}
