using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>restore and forget in the user scope, against an in-memory registry and file system.</summary>
public class RestoreTests
{
    static readonly RegistryValueName DisableAutoplay = ApplyTests.DisableAutoplay;

    /// <summary>autoPlay applied as false over <paramref name="original"/>, then the given value stored afterwards.</summary>
    static FakeEnvironment Applied(RegistryData? original, RegistryData? now = null)
    {
        var env = ApplyTests.WithAutoPlay("false", original);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        if (now is not null)
            env.Registry.Set(DisableAutoplay, now);
        env.Registry.Changes.Clear();
        env.ClearOutput();
        return env;
    }

    [Fact]
    public void Restore_puts_back_a_stored_original_and_forgets_it()
    {
        var env = Applied(new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([$"set {DisableAutoplay} = 0"], env.Registry.Changes);
        Assert.Empty(env.Stderr.ToString());
        Assert.Empty(env.Stdout.ToString());
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Restore_deletes_a_value_that_was_absent()
    {
        var env = Applied(null);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal([$"delete {DisableAutoplay}"], env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Verbose_restore_lists_each_change()
    {
        var env = Applied(null);

        Assert.Equal(ExitCodes.Success, env.Run("restore", "-v"));
        Assert.Equal("windows-user:autoPlay: false -> absent", env.Stdout.ToString().Trim());
    }

    [Fact]
    public void A_value_already_back_at_its_original_is_dropped_silently()
    {
        var env = Applied(new DwordData(0), now: new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Stderr.ToString());
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void A_value_changed_since_settle_wrote_it_is_a_conflict()
    {
        var env = Applied(null, now: new DwordData(0));

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.Equal(
            "windows-user:autoPlay: is true, but settle wrote false and the original was absent. "
            + "Run 'settle restore --force windows-user:autoPlay' to restore it anyway, "
            + "or 'settle forget windows-user:autoPlay' to keep the current value.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
        Assert.Equal(StateTests.State("", StateTests.AutoPlayFalse), env.Files[FakeEnvironment.UserState]);
    }

    [Theory]
    [InlineData("windows-user:autoPlay")]
    [InlineData("autoPlay")]
    public void Force_restores_a_conflicting_key(string key)
    {
        var env = Applied(null, now: new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--force", key));
        Assert.Equal([$"delete {DisableAutoplay}"], env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Force_needs_a_key_settle_changed()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(1));

        Assert.Equal(ExitCodes.Error, env.Run("restore", "--force", "autoPlay"));
        Assert.Equal("windows-user:autoPlay: settle has no original value to restore.", env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Restore_with_nothing_recorded_is_silent()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Empty(env.Stderr.ToString());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_failed_restore_write_keeps_the_entry()
    {
        var env = Applied(new DwordData(0));
        env.Registry.FailWrites = true;

        Assert.Equal(ExitCodes.Error, env.Run("restore"));
        Assert.Equal("windows-user:autoPlay: could not restore true: Access is denied.", env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Restore_as_another_account_changes_nothing()
    {
        var env = Applied(new DwordData(0));
        env.ProcessAccount = @"PC\admin";

        Assert.Equal(ExitCodes.Error, env.Run("restore"));
        Assert.Empty(env.Registry.Changes);
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Restore_reports_an_invalid_state_file()
    {
        var env = Applied(new DwordData(0));
        env.Files[FakeEnvironment.UserState] = "{";

        Assert.Equal(ExitCodes.Error, env.Run("restore"));
        Assert.StartsWith($"{FakeEnvironment.UserState}: Invalid JSON", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("windows-user:autoPlay")]
    [InlineData("autoPlay")]
    public void Forget_keeps_the_current_value_and_drops_the_original(string key)
    {
        var env = Applied(null);

        Assert.Equal(ExitCodes.Success, env.Run("forget", key));
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Stderr.ToString());
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Forget_all_drops_every_original_in_the_scope()
    {
        var env = Applied(new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("forget", "--all"));
        Assert.Empty(env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Forget_needs_a_key_settle_changed()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(1));

        Assert.Equal(ExitCodes.Error, env.Run("forget", "autoPlay"));
        Assert.Equal("windows-user:autoPlay: settle has no original value to forget.", env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("forget", "taskbar.colors", "Unknown key 'taskbar.colors'.")]
    [InlineData("forget", "edge:autoPlay", "Unknown key 'edge:autoPlay'.")]
    [InlineData("forget", "windows-machine:autoPlay", "Unknown key 'windows-machine:autoPlay'.")]
    public void An_unknown_key_is_an_error(string command, string key, string message)
    {
        var env = Applied(new DwordData(0));

        Assert.Equal(ExitCodes.Error, env.Run(command, key));
        Assert.Equal(message, env.Stderr.ToString().Trim());
        Assert.True(env.Files.ContainsKey(FakeEnvironment.UserState));
    }
}
