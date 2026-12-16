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
    public void A_machine_file_needs_elevation()
    {
        var env = new FakeEnvironment();
        env.Files["m.json"] = FakeEnvironment.MachineSchema;

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Equal(
            "Machine files configure this PC for every account, so settle must run elevated. Run it from a terminal opened with 'Run as administrator'.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_machine_file_does_not_need_the_signed_in_account()
    {
        var env = new FakeEnvironment { Elevated = true, ProcessAccount = @"PC\admin", SessionAccount = null };
        env.Files["m.json"] = FakeEnvironment.MachineSchema;

        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
    }

    [Fact]
    public void Machine_and_user_files_run_together_when_the_signed_in_account_is_elevated()
    {
        var env = WithUserFile();
        env.Elevated = true;
        env.Files["m.json"] = FakeEnvironment.MachineSchema;

        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json", "u.json"));
    }

    [Fact]
    public void Another_account_must_run_machine_and_user_files_separately()
    {
        var env = WithUserFile();
        env.Elevated = true;
        env.ProcessAccount = @"PC\admin";
        env.Files["m.json"] = FakeEnvironment.MachineSchema;

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json", "u.json"));
        Assert.Equal(
            @"User files configure the account signed in to this session, PC\alice, but settle is running as PC\admin. Run the machine files on their own, then the user files without 'Run as administrator'.",
            env.Stderr.ToString().Trim());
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
