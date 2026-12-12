using Settle.Results;

namespace Settle.Tests;

// These tests run check only. Apply is never run on a developer's machine, even with no settings.
public class AppTests
{
    [Fact]
    public void Check_of_valid_files_is_silent_and_succeeds()
    {
        var env = new FakeEnvironment();
        env.Files["a.json"] = FakeEnvironment.UserSchema;
        env.Files["b.json"] = FakeEnvironment.UserSchema;

        Assert.Equal(ExitCodes.Success, env.Run("check", "a.json", "b.json"));
        Assert.Empty(env.Stdout.ToString());
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Check_reports_problems_in_every_file()
    {
        var env = new FakeEnvironment();
        env.Files["a.json"] = "{}";
        env.Files["b.json"] = "[]";

        Assert.Equal(ExitCodes.Error, env.Run("check", "a.json", "b.json"));
        var stderr = env.Stderr.ToString();
        Assert.Contains("a.json: Missing \"$schema\"", stderr, StringComparison.Ordinal);
        Assert.Contains("b.json: A settings file must be a JSON object.", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void Windows_10_is_refused()
    {
        var env = new FakeEnvironment { OsBuild = 19045 };
        env.Files["a.json"] = FakeEnvironment.UserSchema;

        Assert.Equal(ExitCodes.Error, env.Run("check", "a.json"));
        Assert.Equal("settle requires Windows 11 or later.", env.Stderr.ToString().Trim());
    }

    [Fact]
    public void Usage_errors_point_to_help()
    {
        var env = new FakeEnvironment();

        Assert.Equal(ExitCodes.Error, env.Run());
        Assert.Contains("settle --help", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Help_goes_to_stdout()
    {
        var env = new FakeEnvironment();

        Assert.Equal(ExitCodes.Success, env.Run("--help"));
        Assert.StartsWith("Usage:", env.Stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Version_names_the_build()
    {
        var env = new FakeEnvironment();

        Assert.Equal(ExitCodes.Success, env.Run("--version"));
        Assert.StartsWith("0.1.0", env.Stdout.ToString(), StringComparison.Ordinal);
    }
}
