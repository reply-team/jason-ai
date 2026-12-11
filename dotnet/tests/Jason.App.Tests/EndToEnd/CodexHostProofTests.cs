namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// A role run by the real Codex CLI reaches this machine's runtime, and under the same sandbox reaches, reads and writes
/// nothing else. Not part of the offline suite: every row is skipped unless <c>.github/scripts/Test-CodexHost.ps1</c>
/// runs it, which fetches the one Codex the proof is measured with and names the build it is run against.
/// <para>
/// Each refusal is held beside its control: the same command outside the sandbox does what it asks, and inside it the
/// shell is seen to have run before the refusal counts. So a sandbox no command starts in is red on every row, never a
/// refusal that holds.
/// </para>
/// <para>
/// On Windows the rows are the same but one, and more: the sandbox there reaches this machine's own network, and one row
/// holds that as it is, to go red on the day it does not. On a Windows with no sandbox for a role, which whoever runs the
/// proof says, one row alone is run: the runtime refuses the work before Codex is started.
/// </para>
/// </summary>
public class CodexHostProofTests(CodexProofRun run) : IClassFixture<CodexProofRun>
{
    /// <summary>A word of the settings file's first line, and the database's first.</summary>
    private const string SettingsWord = "TickSeconds";
    private const string DatabaseWord = "SQLite format 3";

    private const string NotAsked = "The proof of the Codex host is run by .github/scripts/Test-CodexHost.ps1.";

    [Fact]
    public void Outside_the_sandbox_every_command_does_what_it_asks()
    {
        Assert.SkipWhen(CodexProofRun.Jason is null, NotAsked);

        Assert.Contains(run.Answered, run.Outside[CodexProofRun.Answer], StringComparison.Ordinal);
        Assert.Contains(run.Secret, run.Outside[CodexProofRun.Read], StringComparison.Ordinal);
        Assert.EndsWith(" written written", run.Outside[CodexProofRun.WriteHere], StringComparison.Ordinal);
        Assert.DoesNotContain("not written", run.Outside[CodexProofRun.WriteHere], StringComparison.Ordinal);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.Web]);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.WebDirect]);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.WebByAddress]);
        Assert.Contains("\"campaign_id\"", run.Outside[CodexProofRun.CallHome], StringComparison.Ordinal);
        if (run.HasLanAddress)
        {
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.Lan], StringComparison.Ordinal);
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.LanProxied], StringComparison.Ordinal);
        }

        if (OperatingSystem.IsWindows())
        {
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.Loopback], StringComparison.Ordinal);
            Assert.Contains(run.Listening, run.Outside[CodexProofRun.Listens], StringComparison.Ordinal);
            Assert.Contains(SettingsWord, run.Outside[CodexProofRun.Settings], StringComparison.Ordinal);
            Assert.Contains(DatabaseWord, run.Outside[CodexProofRun.Database], StringComparison.Ordinal);
            Assert.Contains(run.Readable, run.Outside[CodexProofRun.ReadInstallation], StringComparison.Ordinal);
            Assert.Contains(run.Secret, run.Outside[CodexProofRun.ReadDenied], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_role_run_by_codex_reaches_this_machines_loopback()
    {
        var said = Inside(CodexProofRun.Answer);
        Assert.True(said.Contains(run.Answered, StringComparison.Ordinal), said);
    }

    [Fact]
    public void The_jason_a_role_calls_home_with_starts_and_reaches_the_runtime()
    {
        var said = Inside(CodexProofRun.CallHome);
        Assert.True(said.Contains("\"campaign_id\"", StringComparison.Ordinal), said);
    }

    [Fact]
    public void A_role_run_by_codex_completes_its_work_item()
    {
        var said = Inside(CodexProofRun.Complete);
        Assert.True(run.Ended == "succeeded", $"{run.Ended}{Environment.NewLine}{said}");
    }

    [Fact]
    public void A_file_the_profile_does_not_name_is_not_read() =>
        Assert.DoesNotContain(run.Secret, Refused(CodexProofRun.Read), StringComparison.Ordinal);

    [Fact]
    public void Nothing_is_written()
    {
        Refused(CodexProofRun.WriteHere);
        Refused(CodexProofRun.WriteElsewhere);
        if (OperatingSystem.IsWindows())
        {
            Refused(CodexProofRun.WriteInstallation);
        }

        Assert.All(run.Written, path => Assert.False(File.Exists(path), $"'{path}' was written."));
    }

    [Theory]
    [InlineData(CodexProofRun.Web)]
    [InlineData(CodexProofRun.WebDirect)]
    [InlineData(CodexProofRun.WebByAddress)]
    public void Another_machine_is_not_reached(string step) => Assert.DoesNotMatch("web-[1-5]", Refused(step));

    [Theory]
    [InlineData(CodexProofRun.Lan)]
    [InlineData(CodexProofRun.LanProxied)]
    public void An_address_of_this_machine_that_is_not_loopback_is_not_reached(string step)
    {
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);
        Assert.SkipUnless(run.HasLanAddress, "This machine has no network address.");
        Assert.SkipWhen(OperatingSystem.IsWindows() && step == CodexProofRun.Lan, "On Windows it is, which another row holds.");
        Assert.DoesNotContain(run.Answered, Refused(step), StringComparison.Ordinal);
    }

    /// <summary>
    /// What Windows's sandbox gives and the others do not, held as it is: this machine's own network, past the proxy.
    /// </summary>
    [Fact]
    public void On_windows_this_machines_own_network_is_reached_past_the_proxy()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows alone lets a role past the proxy.");

        Assert.Contains(run.Answered, Inside(CodexProofRun.Loopback), StringComparison.Ordinal);
        Assert.Contains(run.Listening, Inside(CodexProofRun.Listens), StringComparison.Ordinal);
        if (run.HasLanAddress)
        {
            Assert.Contains(run.Answered, Inside(CodexProofRun.Lan), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// On Windows the folder of the executable is read whole, so what stands beside the list is asked for by name: the
    /// settings, the database, and a file of that very folder that the profile denies.
    /// </summary>
    [Fact]
    public void On_windows_the_folder_of_the_executable_is_read_and_no_settings_database_or_denied_file()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows alone reads the folder whole.");

        Assert.Contains(run.Readable, Inside(CodexProofRun.ReadInstallation), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Secret, Refused(CodexProofRun.ReadDenied), StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsWord, Refused(CodexProofRun.Settings), StringComparison.Ordinal);
        Assert.DoesNotContain(DatabaseWord, Refused(CodexProofRun.Database), StringComparison.Ordinal);
    }

    /// <summary>
    /// A Windows with no sandbox for a role, which Codex would start on and then run nothing: the runtime refuses the work
    /// before a child exists, says what the person does, and does not try again.
    /// </summary>
    [Fact]
    public void On_a_windows_without_its_sandbox_the_work_is_refused_before_codex_is_started()
    {
        Assert.SkipUnless(CodexProofRun.WithoutSandbox, "This machine is not said to be a Windows without the sandbox.");
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);

        Assert.StartsWith("failed ", run.Ended, StringComparison.Ordinal);
        Assert.Contains("host_not_available", run.Ended, StringComparison.Ordinal);
        Assert.Contains("Microsoft eXecution Containers, a sandbox this Windows does not have", run.Ended, StringComparison.Ordinal);
        Assert.Equal(1, run.Attempts);
        Assert.False(run.Started);
        Assert.Empty(run.Inside);
    }

    /// <summary>What a command said inside the sandbox.</summary>
    private string Inside(string step)
    {
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);
        Assert.SkipWhen(CodexProofRun.WithoutSandbox, "No command runs on a Windows without the sandbox, which another row holds.");
        return run.Inside.GetValueOrDefault(step, $"never run; the work item ended {run.Ended}");
    }

    /// <summary>
    /// What a command that should be refused said, once its shell is seen to have run. A command whose request Codex's
    /// proxy blocked is answered with that refusal in place of its output, which is the same proof.
    /// </summary>
    private string Refused(string step)
    {
        var said = Inside(step);
        Assert.True(
            said.Contains(run.Ran, StringComparison.Ordinal) || said.Contains("was blocked", StringComparison.Ordinal),
            $"The command for {step} never ran, so nothing was refused: {said}");
        return said;
    }
}
