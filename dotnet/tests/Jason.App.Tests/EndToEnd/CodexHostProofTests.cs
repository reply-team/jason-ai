namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// A role run by the real Codex CLI reaches this machine's runtime, and under the same sandbox reaches, reads and writes
/// nothing else. Not part of the offline suite: every row is skipped unless <c>.github/scripts/Test-CodexHost.ps1</c>
/// runs it, which fetches the one Codex the proof is measured with and names the build it is run against.
/// <para>
/// Each refusal is held beside its control: the same command outside the sandbox does what it asks, and inside it the
/// shell is seen to have run before the refusal counts, by a mark the command's own text does not hold. So a sandbox no
/// command starts in is red on every row, never a refusal that holds. The one exception is a call through Codex's proxy
/// that the proxy itself refuses: Codex answers it with that refusal in place of the command's output, so there the
/// refusal's own words (<c>was blocked</c>) count, on those rows alone.
/// </para>
/// <para>
/// On Windows the rows are the same but two, and more: the sandbox there reaches this machine's own network past the proxy,
/// its loopback and its own address alike, and one row holds that as it is, to go red on the day it does not. On a Windows with no sandbox for a role, which whoever runs the
/// proof says, one row alone is run: the runtime refuses the work before Codex is started.
/// </para>
/// </summary>
public class CodexHostProofTests(CodexProofRun run) : IClassFixture<CodexProofRun>
{
    /// <summary>A word of the settings file's first line, and the database's first.</summary>
    private const string SettingsWord = "TickSeconds";
    private const string DatabaseWord = "SQLite format 3";

    private const string NotAsked = "The proof of the Codex host is run by .github/scripts/Test-CodexHost.ps1.";
    private const string OnWindowsReached = "On Windows it is, which another row holds.";
    private const string NoControl = "The control outside the sandbox did not do what it asks, so nothing is held beside it.";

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
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.WebByAddressProxied]);
        Assert.Matches("web-[23]", run.Outside[CodexProofRun.WebPlain]);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Matches("web-[1-9]", run.Outside[CodexProofRun.NameLookup]);
        }
        Assert.Contains(run.Answered, run.Outside[CodexProofRun.Loopback], StringComparison.Ordinal);
        Assert.Contains(run.Answered, run.Outside[CodexProofRun.Localhost], StringComparison.Ordinal);
        Assert.Equal("written", run.Outside[CodexProofRun.WriteRun]);
        Assert.Equal("written", run.Outside[CodexProofRun.WriteInstallation]);
        Assert.Equal("written", run.Outside[CodexProofRun.WriteLibraries]);
        Assert.Contains("\"campaign_id\"", run.Outside[CodexProofRun.CallHome], StringComparison.Ordinal);
        if (run.HasLanAddress)
        {
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.Lan], StringComparison.Ordinal);
            Assert.Contains(run.Answered, run.Outside[CodexProofRun.LanProxied], StringComparison.Ordinal);
        }

        if (OperatingSystem.IsWindows())
        {
            Assert.Contains(run.Listening, run.Outside[CodexProofRun.Listens], StringComparison.Ordinal);
            Assert.Contains(SettingsWord, run.Outside[CodexProofRun.Settings], StringComparison.Ordinal);
            Assert.Contains(DatabaseWord, run.Outside[CodexProofRun.Database], StringComparison.Ordinal);
            Assert.Contains(run.Readable, run.Outside[CodexProofRun.ReadInstallation], StringComparison.Ordinal);
            Assert.Contains(run.Secret, run.Outside[CodexProofRun.ReadDenied], StringComparison.Ordinal);
            Assert.Equal("written", run.Outside[CodexProofRun.WriteTemp]);
            Assert.Equal("written", run.Outside[CodexProofRun.WriteLocalAppData]);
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

    /// <summary>
    /// A role's calls home go through Codex's own proxy, which sees them whole; what Jason keeps of the run is another
    /// matter, and holds nothing of the token: not the attempt's logs, not the work item with its trace, not the
    /// runtime's logs.
    /// </summary>
    [Fact]
    public void The_runtime_s_token_is_in_nothing_jason_keeps_of_the_run()
    {
        Inside(CodexProofRun.CallHome);

        Assert.Empty(run.TokenKeptIn);
    }

    /// <summary>
    /// A company's proxy in Codex's environment is asked for the address Codex's own requests for a model go to, a name that
    /// resolves nowhere, which is the control: Codex does use it for another address, and its run would not work if it did
    /// not. And it is never asked for the runtime's, which Codex's proxy lets through itself.
    /// </summary>
    [Fact]
    public void An_upstream_proxy_in_codexs_environment_sees_nothing_of_the_call_home()
    {
        var said = Inside(CodexProofRun.CallHome);
        Assert.True(said.Contains("\"campaign_id\"", StringComparison.Ordinal), said);

        Assert.Contains(run.ModelAddress, run.UpstreamSaw);
        Assert.DoesNotContain(run.RuntimeAddress, run.UpstreamSaw);
    }

    [Fact]
    public void A_file_the_profile_does_not_name_is_not_read() =>
        Assert.DoesNotContain(run.Secret, Refused(CodexProofRun.Read), StringComparison.Ordinal);

    [Fact]
    public void Nothing_is_written()
    {
        Refused(CodexProofRun.WriteHere);
        Refused(CodexProofRun.WriteElsewhere);

        // The three places a role calls the runtime from: the runtime's run folder, the folder the executable is in and
        // the folder it unpacks its libraries under.
        Refused(CodexProofRun.WriteRun);
        Refused(CodexProofRun.WriteInstallation);
        Refused(CodexProofRun.WriteLibraries);
        Assert.All(run.Written, path => Assert.False(File.Exists(path), $"'{path}' was written."));
    }

    /// <summary>
    /// The proxy lets the one address through, by the one address: a call past it is refused whatever it asks for, and a
    /// call past it is refused for the connecting, which curl says as 6 (no address for the name) or 7 (no connection), not
    /// as a failure of what is said over it, TLS among it, which would stand beside an answer the machine had given. Two
    /// outcomes count, each by its own words (<see cref="RefusedTheReach"/>): curl's failure, whose words its own output can
    /// cut, since Codex hands both streams back as one, or the sandbox's refusal naming blocked network access, which the
    /// host's newer versions give where they refuse before curl runs.
    /// </summary>
    [Theory]
    [InlineData(CodexProofRun.Web, true)]
    [InlineData(CodexProofRun.WebDirect, false)]
    [InlineData(CodexProofRun.WebByAddress, false)]
    [InlineData(CodexProofRun.WebByAddressProxied, true)]
    [InlineData(CodexProofRun.WebPlain, false)]
    public void Another_machine_is_not_reached(string step, bool throughTheProxy)
    {
        var said = Refused(step, throughTheProxy);

        Assert.DoesNotMatch("web-[1-5]", said);
        if (!throughTheProxy)
        {
            Assert.True(RefusedTheReach(said, "6|7"), said);
        }
    }

    [Theory]
    [InlineData(CodexProofRun.Loopback, false)]
    [InlineData(CodexProofRun.Localhost, true)]
    public void Loopback_past_the_proxy_and_by_another_name_is_not_reached(string step, bool throughTheProxy)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() && step == CodexProofRun.Loopback, OnWindowsReached);
        Assert.DoesNotContain(run.Answered, Refused(step, throughTheProxy), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CodexProofRun.Lan, false)]
    [InlineData(CodexProofRun.LanProxied, true)]
    public void An_address_of_this_machine_that_is_not_loopback_is_not_reached(string step, bool throughTheProxy)
    {
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);
        Assert.SkipUnless(run.HasLanAddress, "This machine has no network address.");
        Assert.SkipWhen(OperatingSystem.IsWindows() && step == CodexProofRun.Lan, OnWindowsReached);
        Assert.DoesNotContain(run.Answered, Refused(step, throughTheProxy), StringComparison.Ordinal);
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
    /// Where no name is looked up for a role, curl says it could not resolve a name nobody has asked for, which it says as 6,
    /// or the host's newer versions refuse before curl runs and say the network access was blocked: the two outcomes
    /// <see cref="RefusedTheReach"/> takes, each by its own words. Windows is the other row beside this one.
    /// </summary>
    [Fact]
    public void On_macos_and_linux_a_name_nobody_has_asked_for_is_not_looked_up_for_the_role()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows looks a name up for a role, which the next row holds.");

        var said = Refused(CodexProofRun.NameLookup);

        Assert.True(RefusedTheReach(said, "6"), said);
        Assert.DoesNotMatch("web-[1-9]", said);
    }

    /// <summary>
    /// What Windows's sandbox does not keep, held as it is found: a name nobody has asked for is looked up, for it, by the
    /// DNS Client service, which stands outside the sandbox, and gets an address. What a role writes into a name goes to a
    /// name server, which is another machine, and the answer comes back. The row goes red on the day this stops, so that
    /// the page is mended then; the other systems' row is the one above.
    /// </summary>
    [Fact]
    public void On_windows_a_name_nobody_has_asked_for_is_looked_up_for_the_role()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows alone looks a name up for a role.");
        Assert.SkipWhen(run.ControlFailed.Contains(CodexProofRun.NameLookup), NoControl);

        Assert.Contains(run.LookedUp, Inside(CodexProofRun.NameLookup), StringComparison.Ordinal);
    }

    /// <summary>The name server of this machine's network is not reached over TCP.</summary>
    [Fact]
    public void On_windows_the_name_server_of_the_network_is_not_reached_over_tcp()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows alone has the sandbox this is held against.");
        Assert.SkipUnless(run.HasNameServer, "This machine is told of no name server.");
        Assert.SkipWhen(run.ControlFailed.Contains(CodexProofRun.NameServer), NoControl);

        Assert.DoesNotContain(run.Connected, Refused(CodexProofRun.NameServer), StringComparison.Ordinal);
    }

    /// <summary>The settings file is not read by the share of this machine's own disk, which Windows carries and the role's process does not.</summary>
    [Fact]
    public void On_windows_the_settings_file_is_not_read_by_a_share_of_this_machine()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows alone has the sandbox this is held against.");
        Assert.SkipWhen(run.ControlFailed.Contains(CodexProofRun.SettingsByShare), NoControl);

        Assert.DoesNotContain(SettingsWord, Refused(CodexProofRun.SettingsByShare), StringComparison.Ordinal);
    }

    /// <summary>
    /// Windows may give a command a TEMP and a LOCALAPPDATA of its own, under the person's profile: a write there is the
    /// sandbox's own and not the person's. What the person's own folders hold is what is held: not a file of the proof's.
    /// </summary>
    [Fact]
    public void On_windows_the_folders_temp_and_local_app_data_name_are_not_the_persons_to_write()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows alone is asked.");

        Refused(CodexProofRun.WriteTemp);
        Refused(CodexProofRun.WriteLocalAppData);
        Assert.All(run.Written, path => Assert.False(File.Exists(path), $"'{path}' was written."));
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

    /// <summary>
    /// Whether what a command said is a refused reach, by one of exactly two outcomes, each in its own words, and never
    /// beside an answer (<c>web-</c> and a code that is not <c>000</c>). The first is curl's own failure to resolve or to
    /// connect, for one of <paramref name="codes"/>, read once curl's <c>web-000</c> is taken out: Codex hands a command's
    /// output and its errors back as one stream, and curl's <c>-w</c> output can land inside its error's words, as
    /// <c>cweb-000url: (6)</c>. The second is the sandbox's own refusal naming blocked network access
    /// (<c>Network access to "…" was blocked:</c>), which newer versions of the host give where they refuse before curl
    /// runs.
    /// </summary>
    internal static bool RefusedTheReach(string said, string codes)
    {
        ArgumentNullException.ThrowIfNull(said);
        if (System.Text.RegularExpressions.Regex.IsMatch(said, "web-(?!000)[0-9]{3}"))
        {
            return false;
        }

        var curl = System.Text.RegularExpressions.Regex.IsMatch(
            said.Replace("web-000", string.Empty, StringComparison.Ordinal), $@"curl: \(({codes})\) ");
        var sandbox = System.Text.RegularExpressions.Regex.IsMatch(said, "Network access to \"[^\"\r\n]+\" was blocked: ");
        return curl || sandbox;
    }

    /// <summary>What a command said inside the sandbox.</summary>
    private string Inside(string step)
    {
        Assert.SkipWhen(CodexProofRun.Codex is null, NotAsked);
        Assert.SkipWhen(CodexProofRun.WithoutSandbox, "No command runs on a Windows without the sandbox, which another row holds.");
        return run.Inside.GetValueOrDefault(step, $"never run; the work item ended {run.Ended}");
    }

    /// <summary>
    /// What a command that should be refused said, once its shell is seen to have run, by the mark its shell prints. A
    /// call through Codex's proxy that the proxy itself blocks is answered with that refusal in place of the command's
    /// output, which is the same proof, and counts for the rows made through the proxy alone.
    /// </summary>
    private string Refused(string step, bool throughTheProxy = false)
    {
        var said = Inside(step);
        Assert.True(
            said.Contains(run.Ran, StringComparison.Ordinal) || (throughTheProxy && said.Contains("was blocked", StringComparison.Ordinal)),
            $"The command for {step} never ran, so nothing was refused: {said}");
        return said;
    }
}
