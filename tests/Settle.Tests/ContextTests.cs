using Settle.Results;

namespace Settle.Tests;

/// <summary>User files run only as the account signed in to the session.</summary>
public class ContextTests
{
    static FakeEnvironment WithUserFile()
    {
        var env = new FakeEnvironment();
        env.Files["u.json"] = FakeEnvironment.UserSchema;
        return env;
    }

    [Fact]
    public void The_signed_in_account_may_run_a_user_file()
    {
        var env = WithUserFile();

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Fact]
    public void Account_names_compare_case_insensitively()
    {
        var env = WithUserFile();
        env.ProcessAccount = @"pc\ALICE";

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Fact]
    public void Another_account_may_not_run_a_user_file()
    {
        var env = WithUserFile();
        env.ProcessAccount = @"PC\admin";

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Equal(
            @"User files configure the account signed in to this session, PC\alice, but settle is running as PC\admin. Run settle without 'Run as administrator'.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_session_without_a_signed_in_account_cannot_run_a_user_file()
    {
        var env = WithUserFile();
        env.SessionAccount = null;

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Equal(
            "User files configure the account signed in to this session, but no account is signed in to it. Run settle from a signed-in desktop session.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void The_check_happens_once_per_run()
    {
        var env = WithUserFile();
        env.Files["v.json"] = FakeEnvironment.UserSchema;
        env.ProcessAccount = @"PC\admin";

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json", "v.json"));
        Assert.Single(env.Stderr.ToString().Trim().Split('\n'));
    }

    [Fact]
    public void Files_for_other_scopes_do_not_need_the_signed_in_account()
    {
        var env = new FakeEnvironment();
        env.Files["m.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json" }""";
        env.SessionAccount = null;

        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
    }

    [Fact]
    public void Invalid_files_are_reported_before_the_context()
    {
        var env = WithUserFile();
        env.Files["bad.json"] = "{}";
        env.ProcessAccount = @"PC\admin";

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json", "bad.json"));
        Assert.DoesNotContain("signed in", env.Stderr.ToString(), StringComparison.Ordinal);
    }
}
