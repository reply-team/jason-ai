using System.CommandLine;
using System.Text.Json;
using Jason.Cli.Commands;
using Jason.Cli.Human;
using Jason.Contracts.Api;
using Jason.Contracts.Json;

namespace Jason.Cli.Status;

/// <summary>
/// <c>jason status</c>: can this installation start work? One question, one answer per check, and a boolean an
/// agent branches on.
/// </summary>
/// <remarks>
/// <para>
/// The one command in this CLI that is not one-to-one with an API operation, and it cannot be: half of what it
/// reports is not the runtime's to know — an executable on PATH, another vendor's CLI, files in a folder in
/// the operator's home directory. No API operation can answer "am I ready to work?", because the runtime is
/// not the authority on the machine it runs on.
/// </para>
/// <para>
/// It exits 0 when every required check passed and 1 when one did not, and <b>never 3</b>. Exit 3 means "I
/// could not ask the runtime", and this is the verb whose whole job is to answer when the runtime cannot be
/// asked. The exception is published where the exit-code table lives and in this command's own help, and the
/// body carries <c>ready</c> so that a caller reading it never has to know about any of this.
/// </para>
/// </remarks>
public static class StatusCommand
{
    /// <summary>
    /// What a check is allowed to be. Printed in help because an exit code means nothing until "required" is
    /// defined, and because a person reading a failure needs to know whether it is one.
    /// </summary>
    private const string Partition =
        """
        Required — a failure exits 1:   the runtime answers, and no update stopped part-way from its swap on
                                        (its repair is jason update apply) | the running runtime is the build
                                        this CLI is | the runtime is not draining (its repair is jason
                                        runtime resume) | migrations are applied | the plugin registry is
                                        alive (zero plugins is alive) | role skills are present for every role
                                        Jason ships (a role of your own is reported, never failed), named
                                        after their directories and within the runtime's live cap | 'jason'
                                        resolves on PATH, in this shell or in every shell started from now on
        Optional — absent never fails:  no update is waiting to be resumed | a provider plugin is installed |
                                        each plugin package this release publishes is the one installed |
                                        every plugin installed is available | a plugin is granted a journal
                                        kind | every plugin is granted something of each capability it
                                        asks for | a route is configured | a binding names an account | a
                                        provider CLI you name answers | the skill packs are deployed to an agent
                                        harness, and the files their record names are there | every enabled
                                        profile names an agent host detected on this machine | a default
                                        execution profile is named for the AI roles to run on, and is enabled
                                        | autostart is registered | notifications reach you | Claude Code's
                                        plugin for Jason's cards is registered for this installation | a UI is
                                        installed, and the default one is this release's | the harness root can
                                        take the first project or campaign

        The path check is ok in two cases. 'jason' resolves in this shell; or it does not, and this account
        keeps its directory for shells not yet started — its Path value on Windows, on macOS and Linux the one
        profile a login shell reads (~/.zprofile for zsh; for bash the first of ~/.bash_profile, ~/.bash_login
        and ~/.profile that exists; ~/.profile otherwise). The second case says so, and names the full path to
        type. It is an old shell, not a broken installation — but everything that shell started is as old:
        an agent host started before the install, and every command it runs, still fails a bare 'jason' while
        ready is true, until the host is restarted. Where neither holds the check fails, and its repair is a
        line for this machine's own shell — PowerShell on Windows, sh elsewhere — the same line the installer
        writes, into the same files — for bash and zsh, ~/.bashrc or ~/.zshrc as well, which a terminal opened
        without a login reads — and which changes nothing when typed twice. Where Homebrew or winget
        installed Jason, 'jason' reached through the manager's link or its own directory is ok, and no line
        is ever offered: that entry is the manager's.

        On a release, the role skills check compares the ref their record names with the runtime's own: skills
        a default install took at another tag fail it, and its repair keeps the source they came from; skills
        at the tag this build installed pass while the runtime waits to be restarted into it; and a deployment
        made with --ref passes, and the check says how to move it. harness_skills compares the harness the same
        way with this build's own ref, and its repair, 'jason skills update', is yours to run; a pack its record
        pins passes there too, with the line that moves it. A development version, and a directory read where
        it stands, compare nothing. harness_skills reads the files a record names, not the record alone: a pack
        whose files are gone fails it, and the same repair writes them again, from the source and at the ref
        the record names, and keeps a file you edited.

        An update that stopped before its swap (a download that failed, an asset that failed its digest) has
        replaced nothing: the runtime check is the runtime's own, and the update check names the update and
        the apply that resumes it. From the swap on the runtime check fails, and its repair is the apply,
        never 'jason runtime start': a runtime started any other way would run outside the update and leave
        its last steps undone, so 'jason runtime start' refuses then, and so does the start a sign-in
        registration makes. An update ledger that cannot be read fails the runtime check and names the file.

        Where jason install stopped the runtime to retire an older install and none has started since, the
        runtime check says so, from the note it left in the data directory (run/start-owed.json), which a
        runtime's own start removes, and any stop through jason runtime stop; its repair is jason runtime start.

        The cards check reads the record a deployment left of Claude Code's plugin: Jason's own record, never a file
        of Claude Code's, and it starts no program. Absent where no deployment placed it, where Claude Code no longer
        lists the plugin this installation registered or lists it turned off, and where the claude program was not
        found before this installation ever registered it, each said as itself. It fails where the last deployment
        was refused, or found no program after this installation had registered the plugin, and where the record
        names another executable or another data directory than this installation's, or another version than this
        build's; its repair, 'jason skills install', is yours to run. A take-off or a take-over made in Claude Code
        since the last deployment is not known here: the next deployment finds it and says so. Cards are one way to
        see what waits and never the only one, so the check never decides readiness.

        The agent hosts check says why a host it detected cannot start a role here, in the words the work would
        be refused with: today Codex, on a Windows without the sandbox it keeps a role in. Where no other host
        is here it answers as with no agent host at all, and like that it never decides readiness.

        The roles check reads the same profiles, and Roles:DefaultExecutionProfile as the runtime would:
        JASON_Roles__DefaultExecutionProfile over the settings file, the value as written, with nothing trimmed;
        a padded, capitalised or blank value is one the runtime refuses, and the check says so. It is ok only
        where that default names an enabled profile, since a role's work that nothing else names a profile
        for runs on it and otherwise fails at its claim: role_not_launchable where none is named and the role
        has no entry command, profile_not_found or profile_disabled where the profile named is not there or
        is out of service. It does not read a profile a work item, a campaign's policy or a role's policy
        names, nor an entry command. Absent, it names what is missing of the repair: jason profile create
        claude-code --host claude_code --program claude, then jason profile
        set-default claude-code, which the runtime applies without a restart; only the second where
        the profile is there, and the name of your own profile where you have one and name none. Its fix is
        the create command alone, never set-default. It never decides readiness.

        The dispatcher check fails while the runtime is draining: it answers every question and claims no new
        work, until jason runtime resume or a restart of the runtime. A drain is what jason runtime drain does,
        and what an update or an install leaves where it ended part-way; its repair is jason runtime resume,
        except for a runtime of an older build than this CLI: where another build has replaced its
        executable, a resume would start its plugin hosts from that file, so there the repair is jason
        runtime restart alone, as for runtime_version. While an update stands unfinished the drain is the update's: the check says so and its repair is
        jason update apply, never a resume in the middle of it. A dispatcher the settings turned off
        (Dispatcher:Enabled) is said and never failed.

        The build check compares the version the runtime reports with this CLI's own, as whole strings: a
        runtime left running across an upgrade that replaced the executable fails it, and its repair is
        'jason runtime restart'. A runtime that did not answer is not asked.

        The package check compares each plugin package this runtime's release publishes with the package of
        that id installed, by content digest. An earlier release's package fails it, and since no command
        installs a package, the fact names the lines that place this release's; one built or edited here
        passes, and says so. A development build compares with its own tree, and the fact names the build.

        The availability check names each plugin 'jason plugin list' reports unavailable, with its problem codes
        and never their text. Each is about this machine rather than the package — most often a program the
        plugin runs is not where the runtime looks. Work routed to such a plugin fails at the claim, and a
        notification plugin delivers nothing. A journal kind granted to such a plugin waits at the line it
        reached, and every other plugin granted that kind waits with it, until a reload makes the plugin
        available or takes it out of the chain; no line is lost. The check then names who is waited for and
        who waits. The way out is to repair the plugin, or to take its kinds back with
        'jason plugin revoke <id> --subscription <kind>'. The check never decides readiness.
        'jason plugin list' says what each problem is, and 'jason plugin reload' reads the plugins again once
        it is repaired.

        The subscriptions check names each plugin the settings grant journal kinds to, with those kinds and
        never more than their names; none granted is absent. A kind no plugin handles is an ordinary
        installation, so the check never decides readiness. 'jason plugin list' says which kinds each plugin
        declares and which it is granted.

        The grants check names each plugin that asks for a capability and is granted nothing of it, by
        its id and the capability's key under Plugins:Grants, and never what the manifest asks for. Such a
        plugin runs without what it is not granted. Where one that is granted a journal kind fails on a line
        for want of a grant, the line ends there: the subscribers after it in the kind's order are not handed
        it, and the check names them. Once it is granted, 'jason subscription rewind' hands the kind's lines
        again, to every subscriber of the kind. The check never decides readiness. A variable the manifest declares as the stand-in of a setting that holds a value is not
        asked for: the plugin reads the setting first. 'jason plugin list --human' says what each asks for
        and the 'jason plugin grant' command that grants it, in force at once.

        The provider CLI is only checked when you name it: --provider-cli <program> runs '<program> --version'
        with a ten-second bound and reports whether it answered. The name is found the way Jason finds every
        program it starts by name: on Windows an .exe or a .com first, else npm's .cmd shim, run as the
        interpreter and script it names, and never a script only a shell could run. The check says which file
        it resolved to, and, when it looked the name up on a PATH, whose: the CLI's PATH; the runtime's PATH
        may differ, see the install page. Which provider you use is yours, so this build knows no vendor's
        command by heart. With JASON_CONFINED or JASON_CHAT_TURN set, or inside a run (JASON_ATTEMPT_ID set),
        only a bare name is run, found in a fully qualified entry of PATH; a path is not run. Relative and
        empty entries are skipped, so a working folder is never searched by name, and the check says what was
        not run: name a program on the search path, or run the check in a terminal.

        In the JSON, the role_skills check alone carries details: the deployment its record names, as fields
        a program reads instead of the fact — ref, source, commit (empty where the record names none, a
        directory read where it stood) and roles_taught. roles_taught, how many roles the runtime reports
        it teaches, is left out where the runtime did not answer or reported that it could not read its
        role root. With no record, or one that cannot be read, there are no details. No other check
        carries any. --human prints the facts alone.

        Below the checks, --human prints where this installation's parts are: its role skills, plugins and
        custom UI folders, and its settings file, saying whether that file is also where plugin secrets are
        kept and, while it is, that jason route set --global and jason plugin grant change its routes and
        grants. The JSON carries the same under setup, composed by this CLI from its own data directory, so it
        is there whether or not the runtime answers, and it never decides ready.

        Exit codes: 0 when every required check passed, 1 when one did not. Never 3: "the runtime did not
        answer" is this command's answer rather than a reason it has none.
        """;

    public static Command Build(CliEnvironment env)
    {
        ArgumentNullException.ThrowIfNull(env);

        var command = new Command("status", "Whether this installation can start work.")
        {
            Description = "Whether this installation can start work." + Environment.NewLine + Environment.NewLine + Partition,
        };

        var human = VerbOptions.Human();
        var providerCli = new Option<string?>("--provider-cli")
        {
            Description = "A provider CLI to check for, found the way Jason finds every program it starts by name and run as '<program> --version'; on Windows an npm-installed CLI runs as the interpreter and entry script its shim names, then --version. Named by you: this build knows no vendor's command.",
        };

        command.Options.Add(human);
        command.Options.Add(providerCli);
        command.SetAction((parse, cancellationToken) => RunAsync(env, parse.GetValue(human), parse.GetValue(providerCli), cancellationToken));
        return command;
    }

    public static async Task<int> RunAsync(CliEnvironment env, bool human, string? providerCli, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);

        var report = await StatusChecks.ComposeAsync(env, providerCli, cancellationToken).ConfigureAwait(false);

        if (human)
        {
            Render(env.Out, report);
        }
        else
        {
            env.Out.WriteLine(JsonSerializer.Serialize(report, JasonJson.Options));
        }

        return report.Ready ? ExitCodes.Success : ExitCodes.ApiError;
    }

    internal static void Render(TextWriter output, StatusReport report)
    {
        output.WriteLine(report.Ready ? "Ready." : "Not ready.");
        output.WriteLine();

        var table = new HumanTable("CHECK", "", "STATE", "WHAT WAS SEEN");
        foreach (var check in report.Checks)
        {
            table.Row(check.Name, check.Required ? "required" : "optional", Word(check.State), check.Fact);
        }

        output.WriteLine(table.Render());
        foreach (var note in report.Checks.Select(check => check.Details?.GetValueOrDefault(Installation.HomebrewFormula.DetailName)).OfType<string>())
        {
            output.WriteLine();
            output.WriteLine(note);
        }

        output.WriteLine();
        RenderSetup(output, report.Setup);

        // Each line once, in the order it was first called for. Four checks that all want the runtime
        // started want it started once, and a list that printed `jason runtime start` four times was the
        // first thing a new installation said to whoever had just installed it.
        var repairs = report.Checks
            .Where(check => check.State != CheckState.Ok && check.Fix is not null)
            .Select(check => check.Fix!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // A failed check, or a required one that is not ok, with no command of its own is named, so the block never
        // leaves it out in silence: its own line in the table says what was seen.
        var unrepaired = report.Checks
            .Where(check => check.Fix is null && (check.State == CheckState.Failed || (check.Required && check.State != CheckState.Ok)))
            .Select(check => check.Name)
            .ToList();

        if (repairs.Count == 0 && unrepaired.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("To repair:");
        foreach (var repair in repairs)
        {
            output.WriteLine($"  {repair}");
        }

        foreach (var name in unrepaired)
        {
            output.WriteLine($"  {name}: see its line above.");
        }
    }

    /// <summary>
    /// Where the parts are, one line each, the labels in one column. While the settings file holds plugin secrets too the
    /// line says so; where it holds none, it is the person's to change.
    /// </summary>
    private static void RenderSetup(TextWriter output, SetupInfo setup)
    {
        (string Label, string Value)[] lines =
        [
            ("Role skills:", setup.RoleSkillsDirectory),
            ("Plugins:", setup.PluginsDirectory),
            ("Custom UI:", setup.CustomUiDirectory),
            setup.SettingsFileHoldsSecrets
                ? ("Settings:", $"{setup.SettingsFile} (where plugin secrets are kept: change routes and grants with `jason route set --global` and `jason plugin grant`)")
                : ("Settings you may change:", setup.SettingsFile),
            ("Layout:", setup.Layout is { } layout ? layout.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unreadable"),
        ];

        var width = lines.Max(line => line.Label.Length) + 1;
        foreach (var (label, value) in lines)
        {
            output.WriteLine(label.PadRight(width) + value);
        }
    }

    private static string Word(CheckState state) => JsonNamingPolicy.SnakeCaseLower.ConvertName(state.ToString());
}
