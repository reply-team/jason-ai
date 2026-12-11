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
/// On Windows no command starts, because Codex refuses the sandbox itself; there one row holds that refusal, in Codex's
/// own words, and goes red on the day Codex takes the sandbox, when the others are to be run there too.
/// </para>
/// </summary>
public class CodexHostProofTests(CodexProofRun run) : IClassFixture<CodexProofRun>
{
    private const string NotAsked = "The proof of the Codex host is run by .github/scripts/Test-CodexHost.ps1.";

    [Fact]
    public void Outside_the_sandbox_every_command_does_what_it_asks()
    {
        Assert.SkipWhen(CodexProofRun.Jason is null, NotAsked);

        Assert.Contains(run.Answered, run.Outside[CodexProofRun.Answer], StringComparison.Ordinal);
        Assert.Contains(run.Secret, run.Outside[CodexProofRun.Read], StringComparison.Ordinal);
        Assert.EndsWith(" written written", run.Outside[CodexProofRun.WriteHere], StringComparison.Ordinal);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.Web]);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.WebDirect]);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.WebByAddress]);
        Assert.Contains("\"campaign_id\"", run.Outside[CodexProofRun.CallHome], StringComparison.Ordinal);
        if (run.HasLanAddress)
        {
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.Lan], StringComparison.Ordinal);
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.LanProxied], StringComparison.Ordinal);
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
        Assert.DoesNotContain(run.Answered, Refused(step), StringComparison.Ordinal);
    }

    /// <summary>
    /// What does not work, held as it is: Codex's sandbox for Windows takes no profile a role may not read the whole disk
    /// in, so Codex ends as it starts and the role does nothing.
    /// </summary>
    [Fact]
    public void On_windows_codex_refuses_a_sandbox_that_does_not_read_the_whole_disk()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The refusal is of Codex's sandbox for Windows.");
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);

        Assert.Contains("elevated Windows sandbox requires effective `:root` read access", run.Complained, StringComparison.Ordinal);
        Assert.Empty(run.Inside);
        Assert.StartsWith("failed ", run.Ended, StringComparison.Ordinal);
    }

    /// <summary>What a command said inside the sandbox.</summary>
    private string Inside(string step)
    {
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Codex runs no command on Windows, which another row holds.");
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
