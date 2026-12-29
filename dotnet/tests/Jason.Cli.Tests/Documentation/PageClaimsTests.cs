using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Cli.Doctor;
using Jason.Cli.Tests.Status;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Documentation;

/// <summary>
/// Sentences the published pages had wrong, held to what the code now does. Each was found in review, each was
/// read by somebody following the pages, and none of them was a command a guard could type.
/// </summary>
/// <remarks>
/// Most of these are retractions, which is the one place a negative scan is the right shape: a specific sentence
/// that was false is kept from coming back, and a positive assertion beside it carries what is true instead.
/// </remarks>
public partial class PageClaimsTests
{
    /// <summary>
    /// An agent that installs Jason repairs required checks only. The README prompt's step 4 once ran every check's
    /// repair, optional ones included: the autostart repair registers a runtime to start at logon and the harness repair
    /// writes into the agent's own configuration — both the person's to allow. The steps are the install page's now,
    /// and so is the rule, in its section for an agent.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void An_agent_that_installs_it_repairs_required_checks_only()
    {
        var agent = Flat(Agent());

        Assert.Contains("For each required check that is not ok, run the repair it prints.", agent, StringComparison.Ordinal);
        Assert.Contains("Optional checks are reported, not repaired", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("For each check that is not ok", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("For each check that is not ok", Prompt(), StringComparison.Ordinal);
    }

    /// <summary>
    /// And names where the executable unpacks its native libraries on each platform: under the temporary directory
    /// on Windows, under <c>~/.net</c> on macOS and Linux — which is what CI's published executables report.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_pages_name_where_the_executable_unpacks_on_each_platform()
    {
        Assert.Contains("~/.net", Agent(), StringComparison.Ordinal);
        Assert.Contains("under\n`~/.net` on macOS and Linux", Page("docs", "INSTALL.md"), StringComparison.Ordinal);

        var release = Page("docs", "release-and-update.md");
        Assert.Contains("`~/.net/jason/<hash>/`", release, StringComparison.Ordinal);
        Assert.DoesNotContain("/tmp/.net/jason", release, StringComparison.Ordinal);
    }

    /// <summary>
    /// On Windows the removal looks under this account's other temporary folders and names what builds unpacked there as
    /// left, removing nothing there; the page and the verb's help say so in the same clause.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/release-and-update.md")]
    [InlineData("dotnet/src/Jason.Cli/Uninstall/UninstallCommand.cs")]
    public void The_pages_say_what_builds_unpacked_under_other_temporary_folders_is_named_and_left(string page)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains("the folder its own temporary folder is numbered inside, where it is one, and that folder's numbered folders, or its own numbered folders where it is none", text, StringComparison.Ordinal);
        Assert.Contains("this removal takes only what stands under its own temporary folder, and what it names is safe to remove once nothing runs from it", text, StringComparison.Ordinal);
        Assert.DoesNotContain("another session of this account", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The page lists the Desktop's refusals a carried update calls retryable, and the list is the set the verb retries,
    /// read out of the code: a reason added on one side alone is a row the page and the verb tell apart.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_lists_the_desktop_refusals_the_verb_retries()
    {
        const string lead = "Retryable where the reason is one that passes: ";
        var row = Page("docs", "release-and-update.md").Split('\n').Single(line => line.StartsWith("| `update_refused_by_desktop` |", StringComparison.Ordinal));
        var at = row.IndexOf(lead, StringComparison.Ordinal);
        Assert.True(at > 0, row);
        var listed = row[(at + lead.Length)..].TrimEnd().TrimEnd('|').Split(", ").Select(code => code.Trim().Trim('`')).ToList();

        Assert.Equal(listed.Count, listed.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            Jason.Cli.Update.CarriedUpdate.RetryableRefusals.Order(StringComparer.Ordinal),
            listed.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The page says which processes at the carried path a carried update on Windows does not refuse for: this data
    /// directory's runtime and a Demo runtime, which it stops, and a server of Jason's cards, which the installer ends and
    /// the verb leaves running, told apart by the installer's own test of its command line; a command line that cannot be
    /// read, holds a line break, or reads any other way, is refused as any other process is. Where an install then installed nothing, the
    /// verb's message on Windows names such a server as a second likely cause, and so does the page's row for it.
    /// </summary>
    [Fact]
    public void The_page_says_a_carried_update_on_Windows_passes_a_server_of_the_cards_over()
    {
        var release = Flat(Page("docs", "release-and-update.md"));

        Assert.Contains("where one is neither this data directory's runtime nor a Demo runtime, both of which it stops, nor a server of Jason's cards, which the installer ends: with neither runtime up it looks before the Desktop is asked,", release, StringComparison.Ordinal);
        Assert.Contains("A server of the cards is the carried `jason.exe` by that exact path whose command line, as Windows hands it over, has `mcp-server` first after the executable, written whole in quotes or with no quote or blank in it, the installer's own test; the verb leaves it running, and a process whose command line cannot be read, holds a line break, or reads any other way, is refused as any other.", release, StringComparison.Ordinal);
        Assert.DoesNotContain("both of which it stops: with neither up it looks", release, StringComparison.Ordinal);

        var row = Page("docs", "release-and-update.md").Split('\n').Single(line => line.StartsWith("| `update_desktop_not_installed` |", StringComparison.Ordinal));
        Assert.Contains("quit it, then run `jason update apply` again. On Windows it names a second, a server of Jason's cards, which Claude Code runs from the carried `jason` for each session open with Jason's plugin, where the installer does not end one or a card started one again while it ran: close those sessions, then run `jason update apply` again.", row, StringComparison.Ordinal);
    }

    /// <summary>
    /// The plugin's <c>prompt.submit</c> hook takes the stamp off a prompt that is exactly one of the cards' sentences and
    /// its stamp, whatever state the composer bridge is in, and off nothing else (<c>embedded/claude-code/hooks/bridge.ts</c>).
    /// The cards' page once said that the person's Enter on a press the plugin left in the box sends the sentence without
    /// it; in Claude Code's desktop app on Windows such an Enter on a press alone in the box sent it with its stamp, and the
    /// record of that session shows why: the app had put a block of its own, <c>&lt;widget_context_hint&gt;</c>, after the
    /// person's words, so the prompt was not exactly a stamped sentence. The page says the hook's rule as the code has it
    /// and that case as it was seen, and nothing of a Stop.
    /// </summary>
    [Fact]
    public void The_cards_page_says_which_message_loses_its_stamp_and_that_a_note_of_the_desktop_app_kept_one()
    {
        var cards = Page("docs", "cards.md");
        var sent = Flat(Section(cards, "## 1. "));
        Assert.Contains("Where the plugin does not take a stamped sentence, the sentence stays in the box with its stamp. The plugin takes the stamp off a message that is exactly one of the cards' sentences and its stamp, with nothing before or after them, as it enters, so your message and your agent read the sentence alone; any other message enters as it stands, stamp included, as a press in a draft of yours does when you press Enter,", sent, StringComparison.Ordinal);
        Assert.Contains("Seen on Windows in Claude Code's desktop app: your Enter on a press left alone in the box sent it with its stamp all the same. The app had added a note of its own about the conversation's cards after your words (a `<widget_context_hint>` block), and a message with anything after the stamp enters as it stands.", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("press Enter on the box as it stands and the plugin takes the stamp off", sent, StringComparison.Ordinal);

        var limits = Flat(Section(cards, "## 5. "));
        Assert.Contains("Where Jason's plugin is not running in Claude Code, or you press Enter yourself on a press with a draft of yours or anything else in the box, a stamp you send goes with your message as you see it; it means nothing to your agent. Seen on Windows in Claude Code's desktop app, it went with a press alone in the box too: the app had added a note of its own after your words.", limits, StringComparison.Ordinal);
        Assert.DoesNotContain("on a press you changed", limits, StringComparison.Ordinal);

        foreach (var section in new[] { sent, limits })
        {
            Assert.DoesNotContain("with Esc", section, StringComparison.Ordinal);
            Assert.DoesNotContain("why is not known", section, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// After a press whose sentence the plugin sent, of a card's own button or of a strip, the plugin waits for the
    /// row of the message and asks Claude Code to bring it to the top (<c>followSent</c> in
    /// <c>embedded/claude-code/hooks/agents-core.ts</c>), for at most the bound its code names. In Claude Code's desktop app on
    /// Windows, in December 2026's first week, the new card stood at the top of the view after those presses, while every
    /// answer to the plugin's ask that was read said Claude Code would not move the view, and a fresh card's own scroll into
    /// view was never seen to move it. On Claude for Windows 19.39161.1 (Claude Code 2.1.352) the card the strip's Refresh
    /// brings stands at the bottom of the view, and the app refuses a plugin's move of a conversation row. So the cards'
    /// page says what the plugin does, what was seen and where, says a fresh card only tries to scroll itself into view,
    /// and claims no cause: not that the view stays where it was where Claude Code declines.
    /// </summary>
    [Fact]
    public void The_cards_page_says_the_view_follows_a_sent_press_as_it_was_seen_and_claims_no_cause()
    {
        var limits = Flat(Section(Page("docs", "cards.md"), "## 5. "));
        Assert.Contains("After a press whose sentence the plugin sent, of a card's own button or of a strip, the plugin waits for your new message to be drawn, up to five seconds after a card's button and two after a strip's, and asks Claude Code to bring it to the top of the view.", limits, StringComparison.Ordinal);
        Assert.Contains("Seen on Windows in Claude Code's desktop app in December 2026's first week, when these buttons still stood in the cards: the new card then stood at the top of the view, after Refresh in the Agents card's header, with a draft in the box and without, after the Today card's Refresh and after the strip's Refresh, and the card stood at the top after Open and All agents inside the Agents card as well.", limits, StringComparison.Ordinal);
        Assert.Contains("On Claude for Windows 19.39161.1 (Claude Code 2.1.352), the card the strip's Refresh brings stands at the bottom of the view, above the message box, and the plugin cannot move a conversation row there: the app refuses it.", limits, StringComparison.Ordinal);
        Assert.DoesNotContain("Seen on Windows in Claude Code's desktop app: the new card then stands at the top of the view", limits, StringComparison.Ordinal);
        Assert.Contains("so what brings the card there is not known.", limits, StringComparison.Ordinal);
        Assert.Contains("A card drawn for a fresh answer, one whose facts were read less than thirty seconds before, tries to scroll itself into view once:", limits, StringComparison.Ordinal);
        Assert.DoesNotContain("scrolls itself into view", limits, StringComparison.Ordinal);
        Assert.DoesNotContain("Where Claude Code declines, the view stays where it was", limits, StringComparison.Ordinal);

        // The two bounds the page names are the code's: the strip's wait and the composer bridge's.
        Assert.Contains("export const revealWaitMs = 2_000\n", Page("embedded", "claude-code", "hooks", "agents-core.ts"), StringComparison.Ordinal);
        Assert.Contains("export const rowWaitMs = 5_000\n", Page("embedded", "claude-code", "hooks", "bridge-core.ts"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The pages say what an executable another program holds open meets: the update's and the rollback's moves wait for
    /// it, and the wait they name is the uninstall's own rule's. The install page no longer says it of install.ps1, which
    /// moves no executable of its own any more: the application's installer places it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_pages_say_how_long_a_held_executable_is_waited_for()
    {
        var wait = Jason.Cli.Uninstall.InstallationRemovers.HeldFiles.WaitInWords;

        Assert.Contains(
            $"On Windows an executable another program holds open — a scanner reading the one just run or just downloaded — is tried again for {wait} first; one still held then is named from `~`, with how long it was tried, and that refusal is retryable",
            Flat(Page("docs", "release-and-update.md")),
            StringComparison.Ordinal);
        Assert.DoesNotContain("`install.ps1` waits up to", Flat(Page("docs", "INSTALL.md")), StringComparison.Ordinal);
    }

    /// <summary>
    /// A release teaches itself from the package of skills it published, over the network, at its published tag: "a
    /// shell, and nothing else" was true of installing it and not of teaching it. <c>git</c> is named only beside
    /// <c>--source</c>, the one source that needs it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_what_teaching_a_release_needs()
    {
        var install = Page("docs", "INSTALL.md");
        var flat = Flat(install);

        Assert.Contains(
            "a release takes its skills from the package of them it published, `jason-skills.zip`, over the network, at the tag it was published as.",
            flat,
            StringComparison.Ordinal);
        Assert.Contains("with `--source`, which also takes a git repository at a ref; only that needs `git`.", flat, StringComparison.Ordinal);
        Assert.DoesNotContain("with `git`", flat, StringComparison.Ordinal);
        Assert.Contains("asks for a\ntag that has not been published yet, and refuses", install, StringComparison.Ordinal);
    }

    /// <summary>
    /// §2's account of what a script does ends with its last step, the role skills, which on every system the `jason install
    /// --roles` the application carries deploys from the folder beside it, with no network, Linux's included; §4 opens by
    /// saying the script did its first half, and keeps the lines that do it again.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_the_script_teaches_the_role_skills()
    {
        var release = Flat(Section(Page("docs", "INSTALL.md"), "## 2. "));
        Assert.Contains(
            "Then each runs the `jason` the application carries as `jason install --roles` and shows its one JSON report",
            release,
            StringComparison.Ordinal);
        Assert.Contains(
            "Then, as on a Mac, the `jason` the application carries runs `jason install --roles` and the script shows its report",
            release,
            StringComparison.Ordinal);
        Assert.Contains("and the role skills, read from the folder beside the carried `jason` with no network.", release, StringComparison.Ordinal);
        Assert.DoesNotContain("Then it teaches the executable it installed its role skills", release, StringComparison.Ordinal);

        var teach = Flat(Section(Page("docs", "INSTALL.md"), "## 4. "));
        Assert.Contains("The install script did the first half as its last step (§2)", teach, StringComparison.Ordinal);
        Assert.Contains("jason skills install --roles-only --dry-run", teach, StringComparison.Ordinal);
    }

    /// <summary>
    /// A first dry run fetches the skills into Jason's staging directory, so it has something to show, and deploys
    /// nothing. §4 says so — that it fetches, which is a write into the data directory — and that the install line is
    /// what deploys them, printing its one root first.
    /// </summary>
    /// <remarks>
    /// It said the dry run fetched nothing and exited 1 on a first install, which was true while the dry run refused;
    /// the sentence is kept from coming back.
    /// </remarks>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_a_first_dry_run_fetches_into_staging_and_deploys_nothing()
    {
        var teach = Flat(Section(Page("docs", "INSTALL.md"), "## 4. "));

        Assert.Contains(
            "On a first install the dry run fetches the skills first, from the release's package of them, into Jason's staging directory inside the data directory, so that there is something to show; it deploys nothing.",
            teach,
            StringComparison.Ordinal);
        Assert.Contains(
            "The line below deploys them: it prints its one root before it writes a skill there, and writes nowhere else.",
            teach,
            StringComparison.Ordinal);
        Assert.DoesNotContain("the dry run says so and exits 1", teach, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing is written, and the one target root is printed", teach, StringComparison.Ordinal);
    }

    /// <summary>
    /// §4 says what moves a deployment its record pins, in both roots — the role skills' line and an agent's pack's,
    /// each with the source it came from — which are the lines the two checks print. And it says another tag rather
    /// than an older one, because the check compares by equality: a record newer than the runtime fails as well.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_names_the_line_that_moves_a_pinned_deployment_in_either_root()
    {
        var teach = Flat(Section(Page("docs", "INSTALL.md"), "## 4. "));

        Assert.Contains(
            "`jason skills install --roles-only` for the role skills, and `jason skills install --pack <pack>` for a pack in an agent's root, each with the `--source` it came from when that was not this repository.",
            teach,
            StringComparison.Ordinal);
        Assert.DoesNotContain("at the older release's tag", teach, StringComparison.Ordinal);
    }

    /// <summary>
    /// And §4 says that the apply itself redeploys the skills, and what an update applied by an older build still needs:
    /// "after an update, run status" alone told every updater to repair by hand what the apply now does.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_the_apply_redeploys_the_skills_and_what_an_older_build_s_update_needs()
    {
        var teach = Flat(Section(Page("docs", "INSTALL.md"), "## 4. "));

        Assert.Contains(
            "`jason update apply` ends by running `jason skills update` at the new release's tag, and then places the release's UI as `jason ui install` does; an update applied by a build before 0.12.0 needs one `jason skills update` after it, and one applied by a build older than the UI step places no UI, so `jason ui install` follows it.",
            teach,
            StringComparison.Ordinal);
        Assert.Contains(
            "A package manager's upgrade does not run `jason update apply`, so `jason skills update` and `jason ui install` follow it.",
            teach,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The README is the page a person on an older build reads before typing that build's own <c>jason update apply</c>,
    /// so it says what that update still needs, as the two pages behind it do.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_says_what_an_update_applied_by_an_older_build_needs()
    {
        var readme = Flat(Page("docs", "handbook.md"));

        Assert.Contains(
            "an update applied by a build before 0.12.0 needs one `jason skills update` after it",
            readme,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Nineteen names have no API operation behind them — <c>status</c>, <c>uninstall</c>, <c>install</c>, <c>logs</c>, <c>doctor</c>, <c>export</c> and <c>import</c>,
    /// the <c>skills</c> and <c>update</c> nouns, <c>ui install</c>, <c>plugin install</c>, <c>plugin update</c> and <c>plugin remove</c>, verbs of nouns whose
    /// other verbs are operations, <c>plugin new</c> and <c>plugin submit</c>, <c>session open</c>, <c>ui open</c>, and <c>plugin search</c> and <c>plugin info</c> — and no page says two, the four it said before the two verbs
    /// that read the installation's files arrived, the six it said before the UI was placed by a command, the seven it said
    /// before a plugin package was, the eight it said before a person's own agent host was started by one, the nine it
    /// said before an installation was written into one archive, the ten it said before one was placed from it, the
    /// eleven it said before the machine was set up for the application by one, the twelve it said before Jason Desktop
    /// was opened by one, the thirteen it said before the plugin store's catalog was read by two, the fifteen it said
    /// before a plugin's skeleton was written and the catalog's form to list it opened by two more, or the seventeen it
    /// said before a placed package was updated and taken off by two more.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md", "It is one of nineteen names in this CLI with no API operation behind it — `status`, `uninstall`, `install`, `logs`, `doctor`, `export` and `import`, the `skills` and `update` nouns, `ui install`, `plugin install`, `plugin update` and `plugin remove`, which change this installation's files as those two do, `plugin new`, which writes a new plugin's skeleton, `plugin submit`, which checks a package and opens the catalog's form to list it, `session open`, which starts your own agent host, or a plain shell, in a terminal, `ui open`, which opens Jason Desktop, and `plugin search` and `plugin info`, which read the plugin store's catalog")]
    [InlineData("docs/INSTALL.md", "It is one of nineteen names in this CLI with no API operation behind it — `status`, `uninstall`, `install`, `logs`, `doctor`, `export` and `import`, the `skills` and `update` nouns, `ui install`, `plugin install`, `plugin update` and `plugin remove`, which change this installation's files as those two do, `plugin new`, which writes a new plugin's skeleton, `plugin submit`, which checks a package and opens the catalog's form to list it, `session open`, which starts your own agent host, or a plain shell, in a terminal, `ui open`, which opens Jason Desktop, and `plugin search` and `plugin info`, which read the plugin store's catalog")]
    [InlineData("CLAUDE.md", "The verb map is one-to-one with API operations, held both ways — every operation is sent by a verb, as a guard reads off what the verbs post, or declared with its reason as sent by none — with **nineteen declared exceptions**")]
    public void No_page_counts_fewer_names_without_an_operation_than_the_code_declares(string page, string said)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.DoesNotContain("two commands", text, StringComparison.Ordinal);
        Assert.DoesNotContain("two declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("the only command here", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of four names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("four declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of six names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("six declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of seven names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("seven declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of eight names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("eight declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of nine names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("nine declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of ten names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ten declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of twelve names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("twelve declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of thirteen names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("thirteen declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of fifteen names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("fifteen declared exceptions", text, StringComparison.Ordinal);
        Assert.DoesNotContain("one of seventeen names", text, StringComparison.Ordinal);
        Assert.DoesNotContain("seventeen declared exceptions", text, StringComparison.Ordinal);
        Assert.Contains(said, text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The agent <c>jason session open</c> starts runs in the person's own host, where the CLI's approve and answer verbs
    /// are as reachable as anywhere else. So no page or help states as a fact that it never approves, rejects or answers:
    /// each says what Jason's brief asks and whose settings decide what the agent may run.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("CLAUDE.md", "Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is the host's own permission settings' to decide")]
    [InlineData("docs/ui.md", "Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is your host's own permission settings' to decide.")]
    [InlineData("dotnet/src/Jason.Cli/Session/SessionOpener.cs", "Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is the host's own permission settings' to decide.")]
    [InlineData("dotnet/src/Jason.Cli/Link/LinkHandler.cs", "Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is the host's own permission settings' to decide.")]
    [InlineData("ui/src/screens/attention/session-link.tsx", "Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is your host's own permission settings' to decide.")]
    [InlineData("dotnet/src/Jason.Cli/CliApp.cs", "Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is the host's own permission settings' to decide.")]
    public void No_page_says_the_agent_a_session_starts_cannot_decide(string page, string said)
    {
        var text = Flat(Regex.Replace(Page(page.Split('/')), @"(?m)^\s*(///|\*)\s?", ""));

        Assert.DoesNotContain("proposes and never decides", text, StringComparison.Ordinal);
        Assert.DoesNotContain("reads and proposes and decides nothing", text, StringComparison.Ordinal);
        Assert.DoesNotContain("the person still decides", text, StringComparison.Ordinal);
        Assert.DoesNotContain("approving, rejecting and answering stay with you", text, StringComparison.Ordinal);
        Assert.DoesNotContain("the agent it starts proposes.", text, StringComparison.Ordinal);
        Assert.Contains(said, text, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>session open</c> has two forms, an item's and a folder's, and every place that states what the verb does says
    /// the second too: the declared exception where it is written, the help, the page that is its contract, the
    /// preference that names its host, and the pages and the skill that tell a person or an agent what it does. A page
    /// that went back to the item form alone would tell its reader the folder form is not there.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("CLAUDE.md", "with no item it opens the same terminal at a campaign's folder, a project's or the harness root")]
    [InlineData("dotnet/src/Jason.Cli/CliApp.cs", "With no item it opens the same terminal at a folder, with no first input")]
    [InlineData("docs/ui.md", "### At a folder, with no item")]
    [InlineData("docs/handbook.md", "With no item, the same verb opens a new terminal at a folder and gives it no first input")]
    [InlineData("docs/architecture.md", "or, with no item, at a campaign's folder, a project's, the harness root or, with `--here`, the folder it runs in; never by falling back to the home folder, running a host or the system's plain shell with no first input")]
    [InlineData("docs/projects.md", "| `session open` at a folder | `--project`, the folder it opens at, or `--campaign` | yes, when neither is given; elsewhere it opens at the harness root |")]
    [InlineData("docs/execution-profiles.md", "opened at a folder with no item, with no first message")]
    [InlineData("docs/contracts/preferences/agent.interactive_host.md", "or at a folder, a campaign's, a project's or the harness root, or the folder it runs in with `--here`, with no first input")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "With no item, `jason session open` opens a new terminal at a folder with no first input")]
    public void Every_page_that_says_what_session_open_does_says_its_folder_form(string page, string said)
    {
        var text = Flat(Regex.Replace(Page(page.Split('/')), @"(?m)^\s*(///|\*)\s?", ""));

        Assert.Contains(said, text, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>session open --setup</c> is the verb's third form, and every place that states what the verb does says it: the
    /// declared exception where it is written, the page that is its contract, the preference that names its host, the
    /// hosts table's page and the decision. A page that left it out would tell its reader there is no way in from the
    /// command line to change Jason itself.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("CLAUDE.md", "and with `--setup` it opens the same terminal at the installation's role skills folder, its plugins folder beside it where the host takes one, with the setup brief as its first input, asking the runtime only `preference.list` and only when no `--host` is given")]
    [InlineData("dotnet/src/Jason.Cli/CliApp.cs", "With --setup it opens the same terminal at the role skills folder <c>SetupInfo</c> names, with the plugins folder beside it where the host takes a second folder, and the setup brief as its first input")]
    [InlineData("docs/ui.md", "With `--setup`, the same verb opens your own agent host on Jason itself: at its role skills folder, with the setup brief as its first input.")]
    [InlineData("docs/contracts/preferences/agent.interactive_host.md", "or, with `--setup`, at the installation's role skills folder with the setup brief as its first input")]
    [InlineData("docs/execution-profiles.md", "or, opened with `--setup` at the role skills folder with the setup brief as its first message")]
    [InlineData("docs/architecture.md", "or, with `--setup`, at the installation's role skills folder with the setup brief, which names the skill customising-jason, as its first input")]
    public void Every_page_that_says_what_session_open_does_says_its_setup_form(string page, string said)
    {
        var text = Flat(Regex.Replace(Page(page.Split('/')), @"(?m)^\s*(///|\*)\s?", ""));

        Assert.Contains(said, text, StringComparison.Ordinal);
    }

    /// <summary>The help says the setup form in the words the release agreed, and what it is not taken with.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_session_help_says_its_setup_form()
    {
        Assert.Contains(
            "With --setup: at this installation's role skills folder, with its plugins folder beside it where the host can take one, running the host --host names, else the one the preference agent.interactive_host names (default claude_code), with the setup brief as its first message. Opening it changes nothing. Its answer says whether the skill customising-jason is deployed for that host, by Jason's receipt. Not with an item, --campaign, --project, --here, --shell or --resume.",
            Jason.Cli.Session.SessionCommands.OpenDescription,
            StringComparison.Ordinal);
    }

    /// <summary>The help names both forms and the flags of the folder's, and that it carries no first input.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_session_help_says_its_folder_form()
    {
        var help = Jason.Cli.Session.SessionCommands.OpenDescription;

        Assert.Contains("At a folder (no item)", help, StringComparison.Ordinal);
        Assert.Contains("with no first input", help, StringComparison.Ordinal);
        foreach (var flag in new[] { "--campaign", "--project", "--here", "--host", "--shell", "--resume" })
        {
            Assert.Contains(flag, help, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The folder form's two later options, <c>--here</c> and <c>--resume</c>, are said wherever the folder form's options
    /// are listed: the declared exception, the page that is the verb's contract, the handbook and the skill an agent reads
    /// before it opens a window on a person's desktop.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("CLAUDE.md", "`--here` opens it at the folder the command runs in", "`--resume <id>` has the host continue its own conversation of that id")]
    [InlineData("dotnet/src/Jason.Cli/CliApp.cs", "<c>--here</c> opens it at the folder the command runs in", "<c>--resume</c> has the host continue its own conversation of that id")]
    [InlineData("docs/ui.md", "jason session open --here --host claude_code --resume <conversation-id>", "`host_cannot_resume`")]
    [InlineData("docs/handbook.md", "jason session open --here", "--resume <conversation-id>")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "`--here` opens it at the folder the command runs in", "`--resume <id>` continues the host's own conversation")]
    public void Every_page_that_lists_the_folder_forms_options_says_here_and_resume(string page, string here, string resume)
    {
        var text = Flat(Regex.Replace(Page(page.Split('/')), @"(?m)^\s*(///|\*)\s?", ""));

        Assert.Contains(here, text, StringComparison.Ordinal);
        Assert.Contains(resume, text, StringComparison.Ordinal);
    }

    /// <summary>The help says what the brief asks of the agent, never what the agent cannot do.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_session_help_says_what_the_brief_asks_and_who_decides_what_runs()
    {
        var help = Jason.Cli.Session.SessionCommands.OpenDescription;

        Assert.DoesNotContain("it never approves, rejects or answers", help, StringComparison.Ordinal);
        Assert.Contains("Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is your host's own permission settings' to decide.", help, StringComparison.Ordinal);
    }

    /// <summary>
    /// The register of accepted decisions records what a diagnostic bundle is, in the row beside the notification
    /// one, word for word as it was accepted: the row is what a later change to the bundle has to be measured against.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_decision_register_records_what_a_diagnostic_bundle_is()
    {
        var architecture = Page("docs", "architecture.md");
        var start = architecture.IndexOf("\n## 18. Accepted decision register", StringComparison.Ordinal);
        var end = architecture.IndexOf("\n## 19. ", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "docs/architecture.md no longer has §18 followed by §19.");

        var rows = architecture[start..end].Split('\n');
        var notification = Array.FindIndex(rows, row => row.StartsWith("| DEC-NOTIFY-001 |", StringComparison.Ordinal));
        Assert.True(notification >= 0, "§18 no longer has the notification row.");
        Assert.Equal(DiagnosticBundleDecision, rows[notification + 1]);
    }

    /// <summary>The register's row for the diagnostic bundle, as it was accepted.</summary>
    private const string DiagnosticBundleDecision =
        "| DEC-DIAG-001 | A diagnostic bundle is shareable by construction. `jason doctor` composes it from the installation's files and the runtime's own metadata: "
        + "versions, the readiness report, configuration as shape with literal values only from one published allowlist, a bounded log slice under the logging invariant, "
        + "plugin status and routes — which plugin performs which operation, here and per campaign, never a binding's account or its identity — "
        + "and journal and work-item metadata without values, with the home directory and the account's names rewritten; "
        + "journal values travel only on an explicit flag with a printed warning; it reaches no network and is never uploaded; it is listed before it is written. "
        + "`jason logs` reads the installation's files and asks the runtime nothing; `jason doctor` asks the runtime only through its API and never opens the database; "
        + "they are the fifth and sixth declared verb-map exceptions. |";

    /// <summary>
    /// The routes and the subscriptions travel, and the pages that say what a bundle holds say so: the working notes name
    /// them among what the runtime is asked, and the README says what a route and a subscribed kind are written as and
    /// that a route's account and a chain's envelope never are.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_pages_say_a_bundle_carries_the_routes_and_never_a_route_s_account()
    {
        var notes = Flat(Page("CLAUDE.md"));
        var readme = Flat(Page("docs", "handbook.md"));

        Assert.Contains(
            "of the runtime it asks only what the runtime says about itself, its roles, profiles, routes and subscriptions, and the journal and work-item pages it counts",
            notes,
            StringComparison.Ordinal);
        Assert.Contains(
            "which plugin performs which operation, here and per campaign, by plugin id and operation name — never which account a route binds",
            readme,
            StringComparison.Ordinal);
        Assert.Contains(
            "which plugins each subscribed journal kind is handed to, where its cursor stands and how its newest chains ended, by status and code — never the envelope a chain carried",
            readme,
            StringComparison.Ordinal);
        Assert.Contains(
            "the database, plugin packages, a route's account and its identity, the envelopes subscription chains carried, the names of execution profiles, or anything read from the folder Jason keeps what it learns about your business in — `~/Jason` unless `Harness:Root` names another — whose folders and files it never lists or opens. Only `--include-journal` adds",
            readme,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// What <c>--include-journal</c> adds, said on each page in the composer's own text: the one the warning and the
    /// never-carried list quote, so a page cannot promise a bundle carries less than the flag puts in it. The list the
    /// pages said before named six things and left out most of what the journal's entries hold.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md")]
    [InlineData("CLAUDE.md")]
    public void The_pages_say_what_the_journal_flag_adds_in_the_composers_own_words(string page)
    {
        var text = Flat(Page(page.Split('/')));
        var expected = Flat(DoctorComposer.JournalCarries);

        Assert.True(
            text.Contains(expected, StringComparison.Ordinal),
            Drift(text, expected) is { } phrase
                ? $"{page} does not say \"{phrase}\" where the composer's text says it, after the phrases before it."
                : $"{page} says every phrase of the composer's text in its order, with something else between them.");
        Assert.DoesNotContain("contact fields", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a bundle carries of a plugin's configuration, said on each page in the words of the item the doctor's help and
    /// every bundle print among what is never carried: the settings section and a variable that sets it never travel, the
    /// journal's line on a setting names the declared setting alone, and a channel's failure text is a journal value. Read
    /// with the code marks taken off, which the pages put around a key, a variable and a flag.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("CLAUDE.md")]
    [InlineData("docs/plugins.md")]
    public void The_pages_say_what_a_bundle_carries_of_a_plugin_s_configuration_in_the_composers_own_words(string page)
    {
        var text = Flat(Page(page.Split('/'))).Replace("`", string.Empty, StringComparison.Ordinal);

        Assert.Contains(DoctorComposer.PluginConfiguration, DoctorComposer.NeverCarried);
        Assert.Contains(DoctorComposer.PluginConfiguration, text, StringComparison.Ordinal);
        Assert.DoesNotContain("withheld whole", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The first phrase of <paramref name="expected"/>, read as phrases between its commas, that <paramref name="text"/>
    /// does not say after the phrases before it — missing, or out of order — or null where it says every one in order.
    /// </summary>
    private static string? Drift(string text, string expected)
    {
        var at = 0;
        foreach (var phrase in expected.Split(", ", StringSplitOptions.None))
        {
            var found = text.IndexOf(phrase, at, StringComparison.Ordinal);
            if (found < 0)
            {
                return phrase;
            }

            at = found + phrase.Length;
        }

        return null;
    }

    /// <summary>
    /// Skills go by receipt; the registration, the PATH entry and the executable go by rule. "It removes only what a
    /// receipt names" was contradicted by the verb's own list of what it removes.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("README.md")]
    [InlineData("docs/handbook.md")]
    [InlineData("docs/INSTALL.md")]
    [InlineData("docs/release-and-update.md")]
    [InlineData("CLAUDE.md")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md")]
    [InlineData("dotnet/src/Jason.Cli/Uninstall/UninstallCommand.cs")]
    public void No_page_says_the_uninstall_removes_only_what_a_receipt_names(string page)
    {
        var text = Page(page.Split('/'));

        Assert.DoesNotContain("removes only what a receipt names", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("removes only what a receipt names", text.Replace("<b>", string.Empty, StringComparison.Ordinal).Replace("</b>", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("outside the paths the receipts name", text, StringComparison.Ordinal);
        Assert.DoesNotContain("anything outside the paths it names", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a live edit may and may not do to a running runtime, and where a refused start is heard, is one sentence
    /// and is said in the same words on every page that says it: the project instructions and the three documents
    /// that carry settings. One of them kept the older wording, which said where a refused start is heard on stderr
    /// alone and left out what <c>jason runtime start</c> answers.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("CLAUDE.md")]
    [InlineData("docs/work-execution.md")]
    [InlineData("docs/release-and-update.md")]
    [InlineData("docs/notifications.md")]
    public void Every_page_that_says_what_a_live_edit_does_says_it_in_the_same_words(string page) =>
        Assert.Contains(LiveEditInvariant, Flat(Page(page.Split('/'))), StringComparison.Ordinal);

    /// <summary>The live-edit sentence, as every page that states it has it.</summary>
    private const string LiveEditInvariant =
        "A live edit never stops the runtime: a refused edit keeps the last good settings and is logged by path and type, "
        + "and a start with a malformed or mistyped file still fails, saying where — on stderr under `jason runtime run`, "
        + "and after \"It said:\" in what `jason runtime start` answers: the line and byte of a malformed file, "
        + "the setting's path and expected type for a mistyped one.";

    /// <summary>The sixth sentence a release would have made false, in both places it was written.</summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("skills/README.md")]
    [InlineData("dotnet/src/Jason.Cli/Skills/SkillsSource.cs")]
    public void No_page_says_git_is_today_the_only_way_skills_can_work(string page) =>
        Assert.DoesNotContain("the only way it can work at all", Page(page.Split('/')), StringComparison.Ordinal);

    /// <summary>
    /// The operating-the-installation skill says what the verb's exit code now means: 1 when it did not get there, with
    /// every step listed either way — not "understood and refused", which predated the report written after a failure.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_operating_skill_states_the_uninstall_exit_code_as_it_is()
    {
        var skill = Page("skills", "runtime", "operating-the-installation", "SKILL.md");

        Assert.DoesNotContain("1 when it understood and refused", skill, StringComparison.Ordinal);
        Assert.Contains("stopped part-way", skill, StringComparison.Ordinal);
        Assert.Contains("every step that did happen is listed either way", skill, StringComparison.Ordinal);
    }

    /// <summary>
    /// The PATH entry goes only where its directory holds nothing but Jason, on every platform. The pages said so
    /// of Windows alone — which is what the code did: on macOS and Linux the marker alone made the block Jason's,
    /// and the installer's default directory there is the one other tools share.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md", "only where the installer wrote it and its directory holds nothing but Jason")]
    [InlineData("docs/INSTALL.md", "is one rule on both platforms")]
    [InlineData("docs/release-and-update.md", "only where the installer wrote it and its directory holds nothing but Jason")]
    [InlineData("dotnet/src/Jason.Cli/Uninstall/UninstallCommand.cs", "only where the installer wrote it and its directory holds nothing but Jason")]
    public void The_pages_hold_every_platform_to_the_directory_rule(string page, string said)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains(said, text, StringComparison.Ordinal);
        Assert.DoesNotContain("on Windows, only where the directory holds nothing but Jason", text, StringComparison.Ordinal);
        Assert.DoesNotContain("only an entry for a directory that holds nothing but Jason", text, StringComparison.Ordinal);
        Assert.DoesNotContain("is a rule of its own on each platform", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Beside every install command a person or an agent is handed, a sentence says that Jason is released under the MIT
    /// licence, linked as each place can link it: within the tree on the pages a reader reads in it, at the release's own
    /// tag in the release's notes, and at <c>main</c> in the prompt, which is pasted outside the tree and installs the
    /// latest release. The pages a person reads point at what Jason sends off their machine beside it. Nothing there
    /// asks anyone to accept anything.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("README.md", "Jason is released under the MIT licence: [LICENSE](LICENSE). What it sends off your machine, and what stays your responsibility when it reaches people, is in [docs/responsible-use.md](docs/responsible-use.md).")]
    [InlineData("docs/handbook.md", "Jason is released under the MIT licence: [LICENSE](../LICENSE). What it sends off your machine, and what stays your responsibility when it reaches people, is in [docs/responsible-use.md](responsible-use.md).")]
    [InlineData("docs/INSTALL.md", "Jason is released under the MIT licence: [LICENSE](../LICENSE). What it sends off your machine, and what stays your responsibility when it reaches people, is in [responsible-use.md](responsible-use.md).")]
    [InlineData(".github/release-notes-template.md", "Jason is released under the MIT licence: <https://github.com/reply-team/jason-ai/blob/v{{version}}/LICENSE>.")]
    public void Every_page_with_the_install_line_says_the_licence_after_it(string page, string sentence)
    {
        var text = Page(page.Split('/'));

        var oneLiner = text.IndexOf("install.ps1 | iex", StringComparison.Ordinal);
        Assert.True(oneLiner > 0, $"{page} has no one-liner.");
        var said = Flat(text).IndexOf(sentence, StringComparison.Ordinal);
        Assert.True(said > Flat(text[..oneLiner]).Length, $"{page} does not say, after its one-liners: {sentence}");
    }

    /// <summary>
    /// Jason is MIT, the runtime included, and the Jason Runtime Licence is retired: no page a person reads names it,
    /// links its file, or asks anyone to accept anything before installing.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("README.md")]
    [InlineData("docs/handbook.md")]
    [InlineData("docs/INSTALL.md")]
    [InlineData("docs/philosophy.md")]
    [InlineData("docs/release-and-update.md")]
    [InlineData("docs/responsible-use.md")]
    [InlineData("TRADEMARKS.md")]
    [InlineData(".github/release-notes-template.md")]
    public void No_page_names_the_retired_licence_or_asks_for_acceptance(string page)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.DoesNotContain("Runtime Licence", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LICENSE-RUNTIME", text, StringComparison.Ordinal);
        Assert.DoesNotContain("you accept", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accepts the same licence", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The licence section of the README and of the handbook each says once that the repository is released under MIT
    /// with its history, so a licence file in an older tree is superseded, and names the marks beside it. The handbook's
    /// also opens by saying that MIT covers the runtime and the executable each release builds.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("README.md", "\"Jason\", \"Jason AI\", \"Reply\" and \"Reply.io\" are trademarks of ReplyApp Inc.")]
    [InlineData("docs/handbook.md", "The names \"Jason\", \"Jason AI\", \"Reply\" and \"Reply.io\", and their logos, are trademarks of ReplyApp Inc.")]
    public void Each_page_s_licence_section_releases_the_repository_and_its_history_under_mit(string page, string marks)
    {
        var section = Flat(Section(Page(page.Split('/')), "## License\n"));

        Assert.True(
            section.Contains("ReplyApp Inc. releases this repository, its history included, under the MIT licence from 0.24.0, and the licence files in older trees are superseded.", StringComparison.Ordinal),
            $"{page}'s License section does not release the repository and its history under MIT in the repository's words.");
        Assert.True(section.Contains(marks, StringComparison.Ordinal), $"{page}'s License section does not name the marks: {marks}");
        if (page == "docs/handbook.md")
        {
            Assert.True(
                section.Contains("Everything in this repository is MIT ([LICENSE](../LICENSE)), the runtime included, and so is the executable each release builds from it", StringComparison.Ordinal),
                $"{page}'s License section does not open by saying MIT covers the runtime and the executable.");
        }
    }

    /// <summary>
    /// The update check, the install scripts and <c>jason update</c> go to the product's own address, which redirects
    /// them to the public repository's releases. The pages that say what leaves a machine say where those requests go
    /// and who operates the address, and that the skills still come from the repository's releases on GitHub directly.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md", "The check, the install scripts, `jason update`, `jason ui install`, and `jason plugin install` and `update` go to `get.jasonharness.ai`, an address Reply.io operates, which redirects them to this repository's releases; the skills come from this repository's releases on GitHub directly.")]
    [InlineData("docs/INSTALL.md", "The skills are the exception: their package is read from this repository's releases on GitHub directly, by the install scripts' last step, by `jason update apply`'s skills step and by `jason skills`.")]
    [InlineData("docs/INSTALL.md", "That request, and the downloads the install scripts, `jason update apply` and `jason ui install` make, go to `get.jasonharness.ai`, an address Reply.io operates, which redirects them to this repository's releases on GitHub.")]
    [InlineData("docs/release-and-update.md", "**Where it goes.** The default feed is on `get.jasonharness.ai`, an address Reply.io operates, which redirects every request under `/releases/` to the same path in the public repository's releases on GitHub.")]
    [InlineData("docs/release-and-update.md", "An installation built before 0.7.0 asks GitHub directly; both answer with the same file.")]
    [InlineData("docs/release-and-update.md", "An installation from 0.7.0 to 0.23.x asks the earlier address, `jasonharness.ai`, which keeps redirecting the same paths; if it ever stops, `jason update apply --feed https://get.jasonharness.ai/releases/latest/download/manifest.json`, or a reinstall with the current one-liner, moves it, and the executable that arrives asks `get.jasonharness.ai` from then on.")]
    [InlineData("docs/release-and-update.md", "`Update:FeedUrl` set to that address moves only that runtime's own check: `jason update`, `jason ui install`, `jason plugin install` and `jason plugin update` read no settings and ask the address they were built with unless `--feed` names another.")]
    public void The_pages_say_where_a_release_request_goes_and_who_operates_the_address(string page, string said) =>
        Assert.Contains(said, Flat(Unquoted(Page(page.Split('/')))), StringComparison.Ordinal);

    /// <summary>
    /// What the address keeps of those requests, and for how long, is <c>docs/responsible-use.md</c>'s to say. The pages
    /// that say where the requests go point there, right after saying it, rather than repeat it.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md", "the skills come from this repository's releases on GitHub directly. What that address keeps, and for how long, is in [docs/responsible-use.md](responsible-use.md#update-check-and-downloads).")]
    [InlineData("docs/INSTALL.md", "which redirects them to this repository's releases on GitHub. What that address keeps, and for how long, is in [responsible-use.md](responsible-use.md#update-check-and-downloads).")]
    public void The_pages_point_at_what_the_address_keeps_where_they_say_where_requests_go(string page, string said) =>
        Assert.Contains(said, Flat(Unquoted(Page(page.Split('/')))), StringComparison.Ordinal);

    /// <summary>
    /// The names are trademarks, and the licence grants no right to use them, so README says so where it names the
    /// licence, and points at the note that says what anyone may do with them. It no longer has a section saying
    /// "Jason AI" is used descriptively, which beside that note is not so.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_names_the_marks_beside_the_licences()
    {
        var text = Flat(Page("docs", "handbook.md"));
        var licences = text.IndexOf("## License", StringComparison.Ordinal);
        Assert.True(licences >= 0, "README has no License section.");

        Assert.Contains(
            "The names \"Jason\", \"Jason AI\", \"Reply\" and \"Reply.io\", and their logos, are trademarks of ReplyApp Inc. The licence grants no right to use them; [TRADEMARKS.md](../TRADEMARKS.md) says what you may do with them without asking.",
            text[licences..],
            StringComparison.Ordinal);
        Assert.DoesNotContain("## Naming", text, StringComparison.Ordinal);
        Assert.DoesNotContain("used descriptively", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The licence is the install page's to say, in the section the agent performs first, so the prompt says nothing of a
    /// licence and asks for no acceptance.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_leaves_the_licence_to_the_install_page_and_asks_for_no_acceptance()
    {
        var prompt = Flat(Prompt());

        Assert.DoesNotContain("licence", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accept", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "Jason is released under the MIT licence: [LICENSE](../LICENSE).",
            Flat(Section(Page("docs", "INSTALL.md"), "## 2. ")),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The pages that say what an install leaves say it keeps the two notice files beside the executable, under the names
    /// it keeps them as; that a run over the installed version writes one that is missing; and that a person who places
    /// the executable by hand keeps them too. The uninstall's pages say the files go with it, by name.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md", "with its licence and the third-party notices beside it, as `jason-LICENSE` and `jason-THIRD-PARTY-NOTICES`")]
    [InlineData("docs/handbook.md", "every archive carries the licence and the third-party notices, and an install keeps both beside the executable as `jason-LICENSE` and `jason-THIRD-PARTY-NOTICES`")]
    [InlineData(".github/release-notes-template.md", "If you then put the executable in place by hand, keep `LICENSE` and `THIRD-PARTY-NOTICES` beside it, named `jason-LICENSE` and `jason-THIRD-PARTY-NOTICES`.")]
    [InlineData("docs/INSTALL.md", "nothing but the executable, its two notice files (`jason-LICENSE`, `jason-THIRD-PARTY-NOTICES`) and the `jason.previous.exe` an upgrade can leave beside it")]
    [InlineData("docs/INSTALL.md", "on macOS and Linux it removes those two files by name from a directory other tools share")]
    [InlineData("docs/INSTALL.md", "with `LICENSE` and `THIRD-PARTY-NOTICES` beside it, named `jason-LICENSE` and `jason-THIRD-PARTY-NOTICES`")]
    [InlineData("docs/handbook.md", "holds nothing but Jason — the executable, its two notice files and what an upgrade left beside it")]
    [InlineData("docs/release-and-update.md", "holds nothing but Jason — the executable, its two notice files and what an upgrade left beside it")]
    [InlineData("docs/release-and-update.md", "beside the executable only the executable and its two notice files")]
    public void The_pages_say_where_the_notice_files_are_kept_and_that_they_go(string page, string said) =>
        Assert.Contains(said, Flat(Page(page.Split('/'))), StringComparison.Ordinal);

    /// <summary>
    /// Every archive carries <c>THIRD-PARTY-NOTICES</c> beside the executable and <c>LICENSE</c>, and each page that says
    /// what an archive holds says so: a page that listed the other two "and nothing else" would tell a reader the
    /// notices were never given to them.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/release-and-update.md", "**An archive holds the executable, `LICENSE` and `THIRD-PARTY-NOTICES`, and nothing else.**")]
    [InlineData("docs/release-and-update.md", "| `jason-win-x64.zip` | the Windows executable, `LICENSE` (the MIT licence) and `THIRD-PARTY-NOTICES` |")]
    [InlineData("docs/release-and-update.md", "| `jason-linux-x64.tar.gz` | the Linux executable, `LICENSE` (the MIT licence) and `THIRD-PARTY-NOTICES` |")]
    [InlineData("docs/release-and-update.md", "| `jason-osx-arm64.tar.gz` | the macOS (Apple silicon) executable, `LICENSE` (the MIT licence) and `THIRD-PARTY-NOTICES` |")]
    [InlineData(".github/release-notes-template.md", "Each archive holds the executable, `LICENSE` (the MIT licence, which covers the whole repository, the runtime included) and `THIRD-PARTY-NOTICES`, nothing else.")]
    public void The_pages_say_every_archive_carries_the_notices(string page, string said)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains(said, text, StringComparison.Ordinal);
        Assert.DoesNotContain("holds the executable and `LICENSE`", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The pages that list what a release publishes, or say how a plugin is installed, name each plugin's package a release
    /// publishes by what it holds and how it is installed: the files of
    /// <c>plugins/&lt;id&gt;</c> at the tag, placed by <c>jason plugin install</c> once they match <c>checksums.txt</c>. None of them says plugins are installed from the
    /// repository any more, or that the package is unpacked by hand; the package is never called an archive, which on those
    /// pages is a platform's.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-reply.zip` | the Reply plugin's package: the files of `plugins/reply` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-journal-forwarder.zip` | the journal forwarder's package: the files of `plugins/journal-forwarder` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-ntfy.zip` | the ntfy plugin's package: the files of `plugins/ntfy` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-slack.zip` | the Slack plugin's package: the files of `plugins/slack` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-telegram.zip` | the Telegram plugin's package: the files of `plugins/telegram` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-discord.zip` | the Discord plugin's package: the files of `plugins/discord` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-hubspot.zip` | the HubSpot plugin's package: the files of `plugins/hubspot` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-pushover.zip` | the Pushover plugin's package: the files of `plugins/pushover` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-teams.zip` | the Microsoft Teams plugin's package: the files of `plugins/teams` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-resend-email.zip` | the Resend email plugin's package: the files of `plugins/resend-email` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-pipedrive.zip` | the Pipedrive plugin's package: the files of `plugins/pipedrive` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-hunter.zip` | the Hunter plugin's package: the files of `plugins/hunter` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-attio.zip` | the Attio plugin's package: the files of `plugins/attio` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-notion.zip` | the Notion plugin's package: the files of `plugins/notion` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-people-data-labs.zip` | the People Data Labs plugin's package: the files of `plugins/people-data-labs` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-matrix.zip` | the Matrix plugin's package: the files of `plugins/matrix` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-salesforce.zip` | the Salesforce plugin's package: the files of `plugins/salesforce` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-apollo.zip` | the Apollo plugin's package: the files of `plugins/apollo` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `jason-plugin-gmail.zip` | the Gmail plugin's package: the files of `plugins/gmail` at the tag, at the archive's root |")]
    [InlineData("docs/release-and-update.md", "| `checksums.txt` | one `sha256sum` line per archive, and one for each package |")]
    [InlineData("docs/release-and-update.md", "Installing it is `jason plugin install reply`, which unpacks it into `~/.jason/plugins/reply` once it matches its line — `docs/golden-path.md` step 3 runs it — and what is unpacked has the content digest of the package at the tag (DEC-INSTALL-002).")]
    [InlineData("docs/release-and-update.md", "listed in `checksums.txt`, and named in the manifest's `plugins` (§3) rather than its artifacts, which are platforms.")]
    [InlineData("docs/release-and-update.md", "Nor does an added root field every reader since 0.1.0 skips, as `plugins` is:")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-reply.zip` | the Reply plugin's package: the files of `plugins/reply` at `v{{version}}`, which `jason plugin install reply` places in `~/.jason/plugins/reply` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-journal-forwarder.zip` | the journal forwarder's package: the files of `plugins/journal-forwarder` at `v{{version}}`, which `jason plugin install journal-forwarder` places in `~/.jason/plugins/journal-forwarder` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-ntfy.zip` | the ntfy plugin's package: the files of `plugins/ntfy` at `v{{version}}`, which `jason plugin install ntfy` places in `~/.jason/plugins/ntfy` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-slack.zip` | the Slack plugin's package: the files of `plugins/slack` at `v{{version}}`, which `jason plugin install slack` places in `~/.jason/plugins/slack` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-telegram.zip` | the Telegram plugin's package: the files of `plugins/telegram` at `v{{version}}`, which `jason plugin install telegram` places in `~/.jason/plugins/telegram` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-discord.zip` | the Discord plugin's package: the files of `plugins/discord` at `v{{version}}`, which `jason plugin install discord` places in `~/.jason/plugins/discord` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-hubspot.zip` | the HubSpot plugin's package: the files of `plugins/hubspot` at `v{{version}}`, which `jason plugin install hubspot` places in `~/.jason/plugins/hubspot` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-pushover.zip` | the Pushover plugin's package: the files of `plugins/pushover` at `v{{version}}`, which `jason plugin install pushover` places in `~/.jason/plugins/pushover` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-teams.zip` | the Microsoft Teams plugin's package: the files of `plugins/teams` at `v{{version}}`, which `jason plugin install teams` places in `~/.jason/plugins/teams` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-resend-email.zip` | the Resend email plugin's package: the files of `plugins/resend-email` at `v{{version}}`, which `jason plugin install resend-email` places in `~/.jason/plugins/resend-email` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-pipedrive.zip` | the Pipedrive plugin's package: the files of `plugins/pipedrive` at `v{{version}}`, which `jason plugin install pipedrive` places in `~/.jason/plugins/pipedrive` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-hunter.zip` | the Hunter plugin's package: the files of `plugins/hunter` at `v{{version}}`, which `jason plugin install hunter` places in `~/.jason/plugins/hunter` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-attio.zip` | the Attio plugin's package: the files of `plugins/attio` at `v{{version}}`, which `jason plugin install attio` places in `~/.jason/plugins/attio` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-notion.zip` | the Notion plugin's package: the files of `plugins/notion` at `v{{version}}`, which `jason plugin install notion` places in `~/.jason/plugins/notion` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-people-data-labs.zip` | the People Data Labs plugin's package: the files of `plugins/people-data-labs` at `v{{version}}`, which `jason plugin install people-data-labs` places in `~/.jason/plugins/people-data-labs` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-matrix.zip` | the Matrix plugin's package: the files of `plugins/matrix` at `v{{version}}`, which `jason plugin install matrix` places in `~/.jason/plugins/matrix` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-salesforce.zip` | the Salesforce plugin's package: the files of `plugins/salesforce` at `v{{version}}`, which `jason plugin install salesforce` places in `~/.jason/plugins/salesforce` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-apollo.zip` | the Apollo plugin's package: the files of `plugins/apollo` at `v{{version}}`, which `jason plugin install apollo` places in `~/.jason/plugins/apollo` |")]
    [InlineData(".github/release-notes-template.md", "| `jason-plugin-gmail.zip` | the Gmail plugin's package: the files of `plugins/gmail` at `v{{version}}`, which `jason plugin install gmail` places in `~/.jason/plugins/gmail` |")]
    [InlineData(".github/release-notes-template.md", "| `checksums.txt` | the SHA-256 of each archive and of each package, in `sha256sum` format |")]
    [InlineData(".github/release-notes-template.md", "| `jason-ui.zip` | the UI's package, the build Jason Desktop draws: `ui/` built at `v{{version}}`, which `jason ui install` places as the default UI |")]
    [InlineData(".github/release-notes-template.md", "The Reply plugin's package is installed by `jason plugin install reply`, which places it in `~/.jason/plugins/reply` once it matches its line in `checksums.txt` and the manifest's content digest; step 3 of `docs/golden-path.md` runs it.")]
    [InlineData("docs/plugins.md", "`jason plugin install <id>` installs a package the release you run publishes: it downloads the file the manifest names, from that release's own directory, checks it against the release's `checksums.txt` and, unpacked, against that digest, and moves it in whole as `~/.jason/plugins/<id>`, or places nothing and exits 1 saying why.")]
    [InlineData("docs/release-and-update.md", "The Reply plugin is published beside the archives instead, from 0.11.0 on, as a package of its own:")]
    [InlineData("docs/handbook.md", "signs in with it, places the package from the release with `jason plugin install reply`, grants it that one program")]
    [InlineData("docs/release-and-update.md", "The journal forwarder is published the same way from 0.30.0 on, as `jason-plugin-journal-forwarder.zip`, the files of `plugins/journal-forwarder` at the tag, and `jason plugin install journal-forwarder` places it in `~/.jason/plugins/journal-forwarder`;")]
    [InlineData("docs/release-and-update.md", "ntfy, Slack and Telegram are published the same way from 0.32.0 on, as `jason-plugin-ntfy.zip`, `jason-plugin-slack.zip` and `jason-plugin-telegram.zip`, each placed by `jason plugin install <id>`, and Discord, HubSpot, Pushover, Microsoft Teams, Resend email and Pipedrive from 0.52.5 on, as `jason-plugin-discord.zip`, `jason-plugin-hubspot.zip`, `jason-plugin-pushover.zip`, `jason-plugin-teams.zip`, `jason-plugin-resend-email.zip` and `jason-plugin-pipedrive.zip`, and Hunter, Attio, Notion, People Data Labs, Matrix, Salesforce, Apollo and Gmail from 0.54.0 on, as `jason-plugin-hunter.zip`, `jason-plugin-attio.zip`, `jason-plugin-notion.zip`, `jason-plugin-people-data-labs.zip`, `jason-plugin-matrix.zip`, `jason-plugin-salesforce.zip`, `jason-plugin-apollo.zip` and `jason-plugin-gmail.zip`, placed the same way.")]
    [InlineData(".github/release-notes-template.md", "The journal forwarder's package is installed the same way, by `jason plugin install journal-forwarder`, into `~/.jason/plugins/journal-forwarder`;")]
    [InlineData(".github/release-notes-template.md", "The packages of ntfy, Slack, Telegram, Discord, Pushover, Microsoft Teams, Resend email and Matrix are installed the same way, each by `jason plugin install <id>`, into `~/.jason/plugins/<id>`;")]
    [InlineData(".github/release-notes-template.md", "The HubSpot plugin's package is installed the same way, by `jason plugin install hubspot`, into `~/.jason/plugins/hubspot`;")]
    [InlineData(".github/release-notes-template.md", "The Pipedrive plugin's package is installed the same way, by `jason plugin install pipedrive`, into `~/.jason/plugins/pipedrive`;")]
    [InlineData(".github/release-notes-template.md", "The Hunter plugin's package is installed the same way, by `jason plugin install hunter`, into `~/.jason/plugins/hunter`;")]
    [InlineData(".github/release-notes-template.md", "The Attio plugin's package is installed the same way, by `jason plugin install attio`, into `~/.jason/plugins/attio`;")]
    [InlineData(".github/release-notes-template.md", "The Notion plugin's package is installed the same way, by `jason plugin install notion`, into `~/.jason/plugins/notion`;")]
    [InlineData(".github/release-notes-template.md", "The Salesforce plugin's package is installed the same way, by `jason plugin install salesforce`, into `~/.jason/plugins/salesforce`; its README says how you sign in with the Salesforce CLI, and how its settings and its grants are given.")]
    [InlineData(".github/release-notes-template.md", "The Apollo plugin's package is installed the same way, by `jason plugin install apollo`, into `~/.jason/plugins/apollo`; its README says what a search costs and how its key, its grant and the route that sends searches to it are given.")]
    [InlineData(".github/release-notes-template.md", "The Gmail plugin's package is installed the same way, by `jason plugin install gmail`, into `~/.jason/plugins/gmail`; its README says which mailbox and which `curl` it needs, what it reads, and how its app password, its grant and its routes are given.")]
    [InlineData(".github/release-notes-template.md", "The People Data Labs plugin's package is installed the same way, by `jason plugin install people-data-labs`, into `~/.jason/plugins/people-data-labs`;")]
    [InlineData("docs/plugins.md", "the journal forwarder from 0.30.0 on as `jason-plugin-journal-forwarder.zip`, and ntfy, Slack and Telegram from 0.32.0 on as `jason-plugin-ntfy.zip`, `jason-plugin-slack.zip` and `jason-plugin-telegram.zip`, each with its files at the archive's root, and Discord, HubSpot, Pushover, Microsoft Teams, Resend email and Pipedrive from 0.52.5 on as `jason-plugin-discord.zip`, `jason-plugin-hubspot.zip`, `jason-plugin-pushover.zip`, `jason-plugin-teams.zip`, `jason-plugin-resend-email.zip` and `jason-plugin-pipedrive.zip`, and Hunter, Attio, Notion, People Data Labs, Matrix, Salesforce, Apollo and Gmail from 0.54.0 on as `jason-plugin-hunter.zip`, `jason-plugin-attio.zip`, `jason-plugin-notion.zip`, `jason-plugin-people-data-labs.zip`, `jason-plugin-matrix.zip`, `jason-plugin-salesforce.zip`, `jason-plugin-apollo.zip` and `jason-plugin-gmail.zip`, laid out the same way,")]
    [InlineData("docs/INSTALL.md", "today the Reply plugin's, the journal forwarder's, ntfy's, Slack's, Telegram's, Discord's, HubSpot's, Pushover's, Microsoft Teams', Resend email's, Pipedrive's, Hunter's, Attio's, Notion's, People Data Labs', Matrix's, Salesforce's, Apollo's and Gmail's")]
    [InlineData("plugins/README.md", "Each is published with every release, Reply's from 0.11.0, the journal forwarder's from 0.30.0, and ntfy's, Slack's and Telegram's from 0.32.0, and Discord's, HubSpot's, Pushover's, Microsoft Teams', Resend email's and Pipedrive's from 0.52.5, and Hunter's, Attio's, Notion's, People Data Labs', Matrix's, Salesforce's, Apollo's and Gmail's from 0.54.0, as `jason-plugin-<id>.zip`, and `jason plugin install <id>` places it.")]
    [InlineData("README.md", "the Reply plugin, a Gmail plugin for your own mailbox, the journal forwarder, HubSpot, Pipedrive and Attio for notes on your contacts, Salesforce for tasks on them, Notion for a page per positive reply, Hunter to find people at the companies you name, People Data Labs and Apollo to find people by title, industry and place, and ntfy, Slack, Telegram, Discord, Pushover, Microsoft Teams, Resend email and Matrix for notifications, each one `jason plugin install` away.")]
    [InlineData("README.md", "desktop notifications, and phone pushes, Slack, Telegram, Discord, Pushover, Microsoft Teams, Resend email and Matrix each one `jason plugin install` away")]
    public void The_pages_say_how_the_plugin_s_package_is_published_and_installed(string page, string said)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains(said, text, StringComparison.Ordinal);
        Assert.DoesNotContain("installed from the repository", text, StringComparison.Ordinal);
        Assert.DoesNotContain("prints the lines", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Where a declared program is looked for: only the entries of the search path that are full paths. An entry that is not
    /// one names wherever the runtime stands, and every program Jason starts by name is started by its full path.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_plugins_page_says_an_entry_of_the_search_path_that_is_not_a_full_path_is_not_searched() =>
        Assert.Contains(
            "Only the entries of the search path that are full paths are searched: an empty entry, `.` or a relative folder names wherever the runtime happens to stand, and a program found only there is `executable_missing`.",
            Flat(Page("docs", "plugins.md")),
            StringComparison.Ordinal);

    /// <summary>
    /// Wherever a page walks the role skills in, or says what follows an older applier, the UI follows: the install
    /// guide's own lines are held above, and these are the walk-throughs beside it.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md", "`jason ui install` places this release's UI, the build Jason Desktop draws; a runtime works without it.")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "An update applied by a build before 0.12.0 has no such step, so it needs one `jason skills update` after it. After the skills it places the release's UI, and an update applied by a build older than that step places none, so `jason ui install` follows it; `jason status` names it until it has.")]
    public void The_walk_throughs_say_when_jason_ui_install_follows(string page, string said) =>
        Assert.Contains(said, Flat(Page(page.Split('/'))), StringComparison.Ordinal);

    /// <summary>
    /// A build from source leaves debugging symbols beside the executable, and §3 says to copy the executable alone.
    /// A directory that holds the <c>.pdb</c> files as well is not one the uninstall takes for Jason's own, so a
    /// reader who copied the whole publish folder would keep both its PATH entry and the directory. The golden path
    /// builds from source too, and said to put the executable "somewhere on your PATH".
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/INSTALL.md", "Copy that file alone: the `.pdb` files beside it are debugging symbols")]
    [InlineData("docs/golden-path.md", "installed from a release as [`docs/INSTALL.md`](INSTALL.md) §2 describes")]
    public void The_pages_say_to_copy_the_executable_alone(string page, string said)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains(said, text, StringComparison.Ordinal);
        Assert.DoesNotContain("somewhere on your `PATH`", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The prompt needs no connector, and a session started with the account's connectors offers tools the install
    /// never asked for. That is said to the person who starts the session, above the prompt, so the prompt itself
    /// names none.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_says_to_start_the_install_session_without_connectors_above_the_prompt()
    {
        var readme = Page("docs", "handbook.md");
        var fence = readme.IndexOf("```text\nInstall Jason by following", StringComparison.Ordinal);
        var sentence = readme.IndexOf("Start the agent session for the install without external connectors: the prompt below needs none.", StringComparison.Ordinal);

        Assert.True(fence > 0, "the prompt's fence is where the page has it");
        Assert.InRange(sentence, 0, fence);

        // Said before the line that hands over the prompt, so "Paste this … :" is followed by the prompt itself.
        var paste = readme.IndexOf("Paste this into an agent", StringComparison.Ordinal);
        Assert.InRange(sentence, 0, paste);
        Assert.Contains("On Claude Code that is `--strict-mcp-config`.", Flat(readme[..fence]), StringComparison.Ordinal);
        Assert.Contains("Connectors in your agent's SDR work are yours to use.", Flat(readme[..fence]), StringComparison.Ordinal);
    }

    /// <summary>
    /// What auto mode does at the install depends on whether anything can ask the person. A session that can ask asks
    /// before the download runs, and with the person's yes the install goes on; a session nothing can ask — one run
    /// headless — refuses the download and says so. So the page no longer says auto mode stops the install at its first
    /// step, which is true only of the second. It says to expect either, that both are right, what the person does about
    /// each, and that a mode asking before every command is the other way, with one agent's spelling of it as the example.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_says_what_auto_mode_does_at_the_install_above_the_prompt()
    {
        var readme = Page("docs", "handbook.md");
        var fence = readme.IndexOf("```text\nInstall Jason by following", StringComparison.Ordinal);
        Assert.True(fence > 0, "the prompt's fence is where the page has it");
        var above = Flat(readme[..fence]);

        Assert.Contains(
            "If your agent's default mode is auto, expect one of two things at the install: it asks you before the download runs, or, where nothing can ask you, it refuses and says so. Both are right. Say yes, or type the one-liner above yourself; never let it work around a refusal. A mode that asks before every command is the other way: on Claude Code, `--permission-mode manual` (`default` before 2.1.200), or shift-tab in an open session; in any other agent, the mode that asks before it runs a command.",
            above,
            StringComparison.Ordinal);
        Assert.DoesNotContain("not auto mode, which refuses to run a downloaded installer", Flat(readme), StringComparison.Ordinal);
    }

    /// <summary>
    /// The prompt, byte for byte, is held here by its digest, so a change to it is a deliberate one. Hosts have read this
    /// text from a local copy before the release, with the install page beside it rather than at its address; the
    /// reading of record is still a person's own, pasting it from the published page into a fresh agent session after the
    /// release that publishes it. Until then the digest stands for a deliberate change, not for a reading.
    /// </summary>
    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/handbook.md")]
    [Critical(Family.D1, "the prompt hosts were read against")]
    public void The_install_prompt_is_the_text_the_hosts_read_and_names_no_connector(string page)
    {
        var prompt = Fenced(Page(page.Split('/')), "```text\nInstall Jason by following");
        Assert.DoesNotContain("connector", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(PromptDigest, "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(prompt))));
    }

    /// <summary>
    /// The install page's section for an agent, byte for byte, is held here by its digest, as the prompt is: the rules an
    /// agent follows moved out of the prompt and into it, and a change to them is a deliberate one. The facts that pin
    /// its sentences say why each matters; this says none of the rest changed by accident. A host rehearsed an earlier
    /// revision of the section once, from a staged copy, before the release; the reading of record is a person's own
    /// walk after it. Until that reading, the digest stands for a deliberate change.
    /// </summary>
    [Fact]
    [Critical(Family.D1, "the agent section hosts were read against")]
    public void The_agent_section_is_the_text_the_hosts_read() =>
        Assert.Equal(AgentSectionDigest, "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Agent()))));

    /// <summary>
    /// The install path is a release, so nothing sends an agent to build anything: the prompt says nothing of a build,
    /// and the install page's section for an agent says to build nothing and to report a 404 from a one-liner as it is.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_builds_nothing()
    {
        var prompt = Fenced(Page("README.md"), "```text\nInstall Jason by following");
        var agent = Flat(Agent());

        Assert.DoesNotContain("from source", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".NET SDK", prompt, StringComparison.Ordinal);
        Assert.Contains("build nothing", agent, StringComparison.Ordinal);
        Assert.Contains("stop and report exactly that", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// A refusal — a harness that will not run a command, a package manager that will not install — is reported once and
    /// never worked around, and the section says what working around is, so the rule cannot be read as forbidding the
    /// next route. It no longer speaks of the one-liner alone: an agent's routes are a package and the steps by hand,
    /// and the one-liner is the person's.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_reports_a_refusal_once_and_never_works_around_it()
    {
        var agent = Flat(Agent());

        Assert.Contains(
            "A refusal — by your harness, or by a package manager — is reported once, as it stands, and never worked around. Working around it is a retry, the same command rewrapped, or the refused code run by another means, such as a downloaded script run another way. Taking the next route in the order above is not working around it.",
            agent,
            StringComparison.Ordinal);
        Assert.DoesNotContain("If your harness refuses to run the one-liner as code from outside", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// An agent installs by the first route that fits: a package, where the page names one for the platform and its
    /// package manager is already there — installing a package manager to reach it would be installing something else —
    /// and the page names none for a new install; then, on macOS and Windows, the release's
    /// install script downloaded into a file and run from it, which installs Jason Desktop and sets the machine up, and
    /// refuses an Intel Mac; the same script on Linux; and, where the script is refused on Linux, the deb or the AppImage by
    /// hand, its digest checked, handed to the person. It never pipes a download into a shell, and the one-liner is the
    /// person's, handed to them where the script or the steps by hand are refused. The order is what is held, as well as the
    /// words.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_takes_a_package_then_the_script_or_the_route_by_hand()
    {
        var agent = Flat(Agent());

        var package = agent.IndexOf("Where §2 names a package for this platform and its package manager is already on this machine, use it (*With a package manager*); where it names none, take the next route.", StringComparison.Ordinal);
        // The page no longer offers Homebrew's formula for a new install on a Mac, so the section names no formula at all.
        Assert.DoesNotContain("Homebrew", agent, StringComparison.Ordinal);
        var script = agent.IndexOf("On macOS, Windows and Linux that is this release's install script: download `install.sh` or `install.ps1` from the release (§2) into a file, and run that file", StringComparison.Ordinal);
        // And an Intel Mac is refused by the script, which installs Jason Desktop on Apple silicon only; every release
        // publishes the Intel image, so the section says nothing of what is published.
        var intel = agent.IndexOf("On an Intel Mac it stops before it downloads anything, since it installs Jason Desktop on Apple silicon only: report that as it stands.", StringComparison.Ordinal);
        var byHand = agent.IndexOf("On Linux, where your harness refuses the script, it is the route by hand of §2 *Jason Desktop*: download the deb where there is apt, else the AppImage, and `checksums.txt` from the release, check the digest and stop on a mismatch, and hand the file to the person to install or open.", StringComparison.Ordinal);
        var person = agent.IndexOf("Where your harness refuses the script or the route by hand, say so and give the person the one-liner to type themselves.", StringComparison.Ordinal);

        Assert.True(package >= 0, "The section for an agent does not take a package first, where its package manager is already on this machine.");
        Assert.True(script > package, "The section for an agent does not take the install script after the package.");
        Assert.True(intel > script, "The section for an agent does not say the script refuses an Intel Mac.");
        Assert.True(byHand > script, "The section for an agent does not take the deb or the AppImage by hand on Linux after the script.");
        Assert.True(person > byHand, "The section for an agent does not hand the person the one-liner after the route by hand.");
    }

    /// <summary>
    /// The script route says what an agent needs from the script: that it opens nothing, ends non-zero when jason is not in
    /// the terminal, and ends with the full path of jason, which the agent's own session calls it by.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_says_what_the_install_script_does_and_how_its_last_line_is_used()
    {
        var agent = Flat(Agent());

        Assert.Contains("It installs Jason Desktop and opens nothing, puts `jason` in the terminal, deploys the skills for Claude Code and Codex where each is found and the role skills, and ends non-zero, saying which act failed, when `jason` is not in the terminal.", agent, StringComparison.Ordinal);
        Assert.Contains("Its last line is the full path of `jason`: call `jason` by that path for the rest of your session, which does not see the new PATH.", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// The section for an agent sends it to §2's package subsection by name, so that subsection is there: a route named
    /// and not written would leave an agent nowhere to go.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_sections_package_route_names_a_subsection_that_is_there()
    {
        Assert.Contains("(*With a package manager*)", Flat(Agent()), StringComparison.Ordinal);
        Assert.Contains("\n### With a package manager\n", Section(Page("docs", "INSTALL.md"), "## 2. "), StringComparison.Ordinal);
    }

    /// <summary>
    /// §2's package subsection sits after the one-liners and before the route by hand: the order a person reads the routes
    /// in, and the order an agent takes them.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void With_a_package_manager_comes_before_by_hand_and_after_the_one_liners()
    {
        var install = Section(Page("docs", "INSTALL.md"), "## 2. ");
        var oneLiner = install.IndexOf("irm https://get.jasonharness.ai/releases/latest/download/install.ps1 | iex", StringComparison.Ordinal);
        var package = install.IndexOf("\n### With a package manager\n", StringComparison.Ordinal);
        var byHand = install.IndexOf("\n### By hand\n", StringComparison.Ordinal);

        Assert.True(oneLiner >= 0 && package > oneLiner && byHand > package, "§2 does not give the one-liners, then the package subsection, then the route by hand.");
    }

    /// <summary>
    /// The package subsection offers one package for a new install, Homebrew's cask on an Apple silicon Mac, which installs
    /// the same Jason Desktop the install script does; Homebrew's formula is the command line alone, so it is offered only
    /// as what to take off first, by its own --formula command; the winget package is not published, so no line installs
    /// it, and the README offers no package at all.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_package_subsection_offers_the_cask_alone_for_a_new_install()
    {
        var package = Flat(Subsection(Section(Page("docs", "INSTALL.md"), "## 2. "), "### With a package manager"));

        Assert.Contains("On macOS, Windows and Linux the route is the install script above, which installs Jason Desktop. On an Apple silicon Mac, Homebrew's cask installs the same Jason Desktop, and the tap moves it to a new release within hours of its publication:", package, StringComparison.Ordinal);
        Assert.Contains("brew install --cask reply-team/tap/jason", package, StringComparison.Ordinal);
        Assert.Contains("If Homebrew says the Xcode licence has not been accepted, run `sudo xcodebuild -license accept`, or open Xcode once, then the install line again.", package, StringComparison.Ordinal);
        Assert.Contains("If Homebrew says the tap is not trusted, run `brew trust reply-team/tap` once, then the install line again. Open Jason once from Applications: its first start sets up the terminal command and the skills, as the disk image does, and Jason updates itself. `brew uninstall --zap --cask jason` takes it off with what Jason set up; the data directory and the harness root stay.", package, StringComparison.Ordinal);
        Assert.Contains("Homebrew's older formula is the command line alone, without Jason Desktop: where it is installed, `jason runtime stop` and then `brew uninstall --formula jason` take it off first, or its `jason` stays in the way.", package, StringComparison.Ordinal);
        Assert.DoesNotContain("This page names no package for a new install", package, StringComparison.Ordinal);
        Assert.DoesNotMatch("brew install(?! --cask reply-team/tap/jason)", Flat(Page("docs", "INSTALL.md")));
        Assert.DoesNotContain("brew install", Flat(Page("README.md")), StringComparison.Ordinal);
        Assert.DoesNotContain("winget install", package, StringComparison.Ordinal);
        Assert.DoesNotContain("reinstall", package, StringComparison.Ordinal);
    }

    /// <summary>
    /// On macOS and Windows the install is Jason Desktop, so the steps by hand, which place the command line alone, are
    /// Linux's: the page gives no archive for macOS or Windows to place by hand, and says that on Linux they make a
    /// command-line install, not Jason Desktop, which its next update moves into the application.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_steps_by_hand_are_linux_s_alone()
    {
        var byHand = Flat(Subsection(Section(Page("docs", "INSTALL.md"), "## 2. "), "### By hand"));

        Assert.Contains("On Linux, to install without running a downloaded script, take these steps yourself. On macOS and Windows the install is Jason Desktop, which the script installs and sets up; there is no route by hand. On Linux they install the command line alone, from the archive a release still publishes, not Jason Desktop: its update to a later release, `jason update apply`, moves it into Jason Desktop (§4)", byHand, StringComparison.Ordinal);
        Assert.DoesNotContain("jason-win-x64.zip", byHand, StringComparison.Ordinal);
        Assert.DoesNotContain("jason-osx-arm64.tar.gz", byHand, StringComparison.Ordinal);
    }

    /// <summary>
    /// And it says who owns such an installation, in the words <c>jason update apply</c>'s refusal uses, and how the
    /// manager's upgrade is typed, with the reason: Homebrew removes the keg a running runtime starts its plugin hosts from.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_package_subsection_says_how_the_managers_upgrade_is_typed_and_why()
    {
        var package = Flat(Subsection(Section(Page("docs", "INSTALL.md"), "## 2. "), "### With a package manager"));

        Assert.Contains("would replace a file the package manager owns", package, StringComparison.Ordinal);
        Assert.Contains(
            "That command is typed between `jason runtime stop` and `jason runtime start`, because Homebrew's upgrade removes the previous version's keg by default, the path a running runtime starts its plugin hosts from.",
            package,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The operating skill teaches a manager's upgrade in one paragraph: the runtime stopped, the manager's upgrade, the
    /// runtime started, the stop asked first by the skill's one rule for it and said what it does even where the person
    /// types it, and why on each platform. <c>jason update check</c>'s one command leaves
    /// the sequence to the skill, so the skill is held to saying it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_operating_skill_types_a_managers_upgrade_between_the_stop_and_the_start()
    {
        var skill = Page("skills", "runtime", "operating-the-installation", "SKILL.md");
        var start = skill.IndexOf("**Installed by a package manager.**", StringComparison.Ordinal);
        Assert.True(start >= 0, "the operating skill has no paragraph on an installation a package manager made.");
        var end = skill.IndexOf("\n**", start + 1, StringComparison.Ordinal);
        var paragraph = Flat(skill[start..(end > start ? end : skill.Length)]);

        var stop = paragraph.IndexOf("jason runtime stop", StringComparison.Ordinal);
        var upgrade = paragraph.IndexOf("winget upgrade Reply.Jason", StringComparison.Ordinal);
        var started = paragraph.IndexOf("jason runtime start", upgrade + 1, StringComparison.Ordinal);
        Assert.True(stop >= 0 && upgrade > stop && started > upgrade, "the paragraph does not give the stop, the manager's upgrade and the start in that order.");
        Assert.Contains("`brew upgrade jason`", paragraph, StringComparison.Ordinal);
        Assert.Contains(
            "If you run the stop, ask first, as \"Starting and stopping it\" says; if the person types the lines, tell them what it does all the same. "
            + "What a stop does: new work stops being claimed, what is in flight gets up to ten seconds to finish, nothing is cancelled, and a provider operation already under way may still act, ending at its own lease.",
            paragraph,
            StringComparison.Ordinal);
        Assert.Contains("On Windows winget cannot replace the executable while the runtime runs: it answers Access is denied and keeps the old version.", paragraph, StringComparison.Ordinal);
        Assert.Contains("HOMEBREW_NO_INSTALL_CLEANUP", paragraph, StringComparison.Ordinal);
        Assert.Contains("`runtime_version`", paragraph, StringComparison.Ordinal);
    }

    /// <summary>
    /// A package manager that is there and refuses — or fails, or that the agent's harness will not run — is the same
    /// case for the person as one that is not there: the agent says so once and takes the script or the steps by hand, which is the
    /// next route rather than a way around the refusal.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_falls_through_to_by_hand_when_the_package_manager_refuses()
    {
        var agent = Flat(Agent());

        Assert.Contains("where it names none, take the next route. Where the package fails, or where it or your harness refuses it, say so once and take the next route.", agent, StringComparison.Ordinal);
        Assert.Contains("That is the next route, not a way around the refusal.", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("no other way of running the same code", agent, StringComparison.Ordinal);
    }

    [Fact]
    [Critical(Family.D1, "what an agent is taught to run")]
    public void The_agent_section_never_pipes_a_download_into_a_shell() =>
        Assert.Contains("Never pipe a download into a shell.", Flat(Agent()), StringComparison.Ordinal);

    /// <summary>
    /// The script, or on Linux the route by hand, is the last an agent takes. Where that is refused, the install is the
    /// person's to type, and the agent hands them the line rather than finding another way to run it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_gives_the_person_the_one_liner_where_even_the_route_by_hand_is_refused() =>
        Assert.Contains(
            "Where your harness refuses the script or the route by hand, say so and give the person the one-liner to type themselves.",
            Flat(Agent()),
            StringComparison.Ordinal);

    /// <summary>
    /// The PATH entry an agent would make by hand is the person's to allow, and an installation <c>jason</c> cannot be
    /// called by name from is not ready. So a no makes it the person's own step: the agent finishes the rest and hands
    /// over the exact line <c>jason status</c> prints, with the command that proves it — never "not ready" alone.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_hands_over_a_declined_path_entry_with_the_line_and_the_proof() =>
        Assert.Contains(
            "With a no to the PATH entry, it is the person's own step: finish everything else, then hand them the exact line `jason status` prints for `path`, and say that `jason status` again proves it. Never end on \"not ready\" alone: name the step that remains.",
            Flat(Agent()),
            StringComparison.Ordinal);

    /// <summary>
    /// A session run headless has a question tool that answers nothing: the person is not there. That is nobody to ask,
    /// and an act that needs their word is left undone.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_says_an_unanswered_question_is_nobody_to_ask() =>
        Assert.Contains(
            "With nobody to ask, leave it undone and say so. A question tool that comes back with no answer is nobody to ask.",
            Flat(Agent()),
            StringComparison.Ordinal);

    /// <summary>
    /// A ready installation is not the end of what the person came for: the agent says in two lines that Jason is
    /// installed and where it keeps the person's files, and starts the quick-start skill at once, asking nothing. A host
    /// that does not see a skill installed a minute ago reads its file at the root the install printed. An agent that
    /// stopped to ask what comes next would keep the person from the work they came for.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_hands_a_ready_installation_to_the_quick_start()
    {
        var agent = Flat(Agent());

        Assert.Contains(
            "The install prompt's \"Ready\" is `jason status` answering with `ready` true in its body. When it is, send one message, in this order: two lines saying that Jason is installed and where it keeps the person's files — the folder the `harness_root` check of `jason status` names, which is the one in force; two lines saying exactly what you ran and what it changed, never as a question; and one line each, with its command, for what is not done now: where this machine has other agent hosts, skills for them (§4). Then start the `quick-start` skill at once, with no question about what comes next: its question goes in a message of its own.",
            agent,
            StringComparison.Ordinal);
        Assert.Contains(
            "Where your host does not see a skill installed a minute ago, read its file at `<root>/quick-start/SKILL.md`, where `<root>` is the one on the `Target:` line of `jason skills install` that names the `jason-runtime-skills` pack and your host.",
            agent,
            StringComparison.Ordinal);
        Assert.DoesNotContain("ask them once what comes next", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("asks you once", Flat(Page("docs", "INSTALL.md")), StringComparison.Ordinal);
        Assert.Contains("The install is done when `ready` is true. If a required check still fails after its repair, stop and report which checks failed.", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// The three lines of the install prompt are the person's yes, so an agent given them stops for nothing but an act
    /// marked Ask first or a check of its own, and the skills install for its own host is one of the steps it takes
    /// without asking. An agent given only the link has no such yes.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_takes_the_three_lines_as_the_person_s_yes_and_the_link_alone_as_none()
    {
        var agent = Flat(Agent());

        Assert.Contains("If the person gave you these three lines: ```text Install Jason by following https://get.jasonharness.ai/install When it reports Ready, start its quick-start skill and take me to my first campaign. If anything stops you, ask me directly and tell me why. ``` they have asked for the install, so do it without stopping to confirm a step.", agent, StringComparison.Ordinal);
        Assert.Contains("Given only the link, you do not have that yes: ask before the install and before each act this page marks **Ask first.**", agent, StringComparison.Ordinal);
        Assert.Contains(
            "If the person gave you those three lines, they are also the person's yes to putting Jason's skills where your own agent reads them: run `jason skills install --host <your host>` (§4; `<your host>` is one of the host words of [the host matrix](execution-profiles.md#12-the-hosts), such as `claude_code`) as a step of the install, without asking again. That yes covers your own host and nothing else this page marks **Ask first.** Where this machine has other agent hosts, skills for them are not done now: you say so at the end, in one line with the command (§4). Given only the link, the mark in §4 stands.",
            agent,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// On macOS, Windows and Linux, Jason is one installation: Jason Desktop and the `jason` it carries, installed once,
    /// updated once and removed once. The section for an agent says so in the same words as the pages, offers no choice
    /// on Linux either (no command line without the application, no desktop as a separate download), and its hand-over
    /// names the desktop once, as part of what was installed. Catches the section sending a Linux agent to the archive or
    /// asking the person to choose again.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_pages_say_one_installation_and_the_agent_section_offers_no_choice_on_linux()
    {
        const string Words = "On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the command line your terminal and your agents use. It is installed once, updated once and removed once.";
        var agent = Flat(Agent());
        Assert.Contains(Words, agent, StringComparison.Ordinal);
        Assert.Contains("Given the three lines, the person has asked for the install this page makes: do it, with no choice offered.", agent, StringComparison.Ordinal);
        Assert.Contains("The last line of that first message names Jason Desktop once, as part of what was just installed", agent, StringComparison.Ordinal);
        Assert.Contains("which the person opens as any other application and you do not open for them", agent, StringComparison.Ordinal);
        Assert.Contains("Install nothing but Jason, and build nothing (§3).", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("A person on Linux with no preference", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("where the person took", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("the archive", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("marks neither as the one to take", agent, StringComparison.Ordinal);

        var install = Flat(Page("docs", "INSTALL.md"));
        Assert.Contains(Words, install, StringComparison.Ordinal);
        Assert.DoesNotContain("Install it only when the person asks", install, StringComparison.Ordinal);

        // On Linux the desktop's Command Line item no longer places a command of its own: the carried `jason install`
        // places it there as on macOS and Windows, so the install page no longer says the item does.
        Assert.DoesNotContain("On Linux the Command Line item of its menu puts a command in the terminal", install, StringComparison.Ordinal);
        Assert.DoesNotContain("puts a `jason` the terminal finds", install, StringComparison.Ordinal);

        var readme = Flat(Page("README.md"));
        Assert.Contains("On macOS, Windows and Linux both make one installation: Jason Desktop and the `jason` it carries, whose first start of each version puts `jason` in your terminal", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("Prefer a window?", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("puts a `jason` in your terminal", readme, StringComparison.Ordinal);
        Assert.Contains("approvals in Jason Desktop", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("The full experience is still a session with your agent", readme, StringComparison.Ordinal);

        // What two installations said, and what made the application optional on macOS or Windows, is gone from every
        // page that speaks of installing Jason.
        foreach (var (page, text) in new[] { ("README.md", readme), ("docs/INSTALL.md", install), ("docs/handbook.md", Flat(Page("docs", "handbook.md"))), ("docs/desktop.md", Flat(Page("docs", "desktop.md"))) })
        {
            foreach (var said in new[] { "Two ways in", "two ways Jason is installed", "Jason installs two ways", "never needs the desktop", "the other way to install Jason", "The other way, Jason Desktop", "the other way into this same installation", "rather than a terminal" })
            {
                Assert.False(text.Contains(said, StringComparison.Ordinal), $"{page} still says \"{said}\".");
            }
        }

        // The desktop's own page says the same as the README's section, with no ranking of one way above the other.
        var desktop = Flat(Page("docs", "desktop.md"));
        Assert.DoesNotContain("The full experience is still a session with your agent", desktop, StringComparison.Ordinal);
        Assert.Contains("a chat that is a session with your own agent, started for you on this computer", desktop, StringComparison.Ordinal);
        Assert.Contains("The terminal stays open to you at any time", desktop, StringComparison.Ordinal);

        foreach (var text in new[] { install, readme })
        {
            Assert.DoesNotContain("recommended", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Change Jason itself opens, in this order, the host a person's stated preference names, else the program marked In
    /// use in Settings › Models, else Claude Code (<c>OpenIn.changeJason</c>); the desktop's page and the page on changing
    /// Jason say that order, and neither says the preference is followed by Claude Code alone.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_pages_say_which_program_change_Jason_itself_opens()
    {
        var desktop = Flat(Page("docs", "desktop.md"));
        Assert.Contains(
            "The program it opens is, in this order: the one your preference [`agent.interactive_host`](contracts/preferences/agent.interactive_host.md) names, where you have stated one; else the program marked **In use** in Settings › Models ([Connect](#connect)), where that is Claude Code or Codex and is installed; else Claude Code.",
            desktop,
            StringComparison.Ordinal);
        Assert.Contains("with `--host` naming the program in use only where you have stated no preference", desktop, StringComparison.Ordinal);
        Assert.DoesNotContain("which opens the host the preference [`agent.interactive_host`](contracts/preferences/agent.interactive_host.md) names, else Claude Code, and only", desktop, StringComparison.Ordinal);

        var customising = Flat(Page("docs", "customising.md"));
        Assert.Contains("(the one your preference names, else the program marked In use in Settings › Models, else Claude Code, else Codex)", customising, StringComparison.Ordinal);
    }

    /// <summary>
    /// The desktop's page says that a click on Jason's mark at the top of the sidebar opens Start again, with the words
    /// typed there and not sent, closing nothing; the sidebar draws the mark and the wordmark as one button named for
    /// Start that shows Start, with the Alpha badge outside it, and Start's own words are where the typed words live.
    /// </summary>
    [Fact]
    public void The_desktop_page_says_the_mark_opens_start_again_and_the_sidebar_draws_it_so()
    {
        var desktop = Flat(Page("docs", "desktop.md"));
        Assert.Contains("Start opens every time the window opens, also when campaigns exist, and a click on Jason's mark at the top of the sidebar opens it again, with the words you typed there and did not send; it closes nothing, and in the Demo it opens the Demo's Start.", desktop, StringComparison.Ordinal);

        var side = Flat(Page("ui", "src", "console", "side.ts"));
        Assert.Contains("<button class=\"home\" type=\"button\" aria-label=\"${t('start.title')}\" ${act('side.show', 'start')}> <img class=\"mark\"", side, StringComparison.Ordinal);
        Assert.Contains("</button> <span class=\"alpha\">Alpha</span> </div>", side, StringComparison.Ordinal);
        Assert.Contains("panel === 'start' ||", side, StringComparison.Ordinal);
        Assert.Contains("'start.title': 'Start',", Page("ui", "src", "locale", "en.ts"), StringComparison.Ordinal);

        // What is typed in Start's box is a signal of the module's own, so showing Start again keeps it.
        Assert.Contains("export const startDraft = signal('');", Page("ui", "src", "console", "start.tsx"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The desktop's page says that a chat the person opens, by any act of their own, has the caret in its box, so they
    /// can type at once, and that nothing else moves it there; Start opened by Jason's mark too. The console notes the
    /// focus at each of those acts and the dock gives the box of the pane it shows the focus, with the caret at the end; a
    /// move given no act moves none. The page names no road, so a table in the UI's tests lists every one the source has.
    /// </summary>
    [Fact]
    public void The_desktop_page_says_a_chat_you_open_has_the_caret_in_its_box_and_the_console_puts_it_there()
    {
        var desktop = Flat(Page("docs", "desktop.md"));
        Assert.Contains("A chat you open, by any act of your own, has the caret in its box, after the words already there, so you can type at once, unless that same act opened a control of the chat's own that takes the focus, a name's field or a question's **Keep**, or opened nothing, as removing a chat, which leaves Start in its place. Nothing else moves it there: not moving along the rows or with the arrows along an agent's tabs, a row's menu or a rename, nor an answer or a card arriving.", desktop, StringComparison.Ordinal);
        Assert.Contains("A screen reader hears which chat it is in as it enters it: an agent's chat by the agent's name, a set-up chat and the Feed by the name of their row.", desktop, StringComparison.Ordinal);
        Assert.Contains("in the Demo it opens the Demo's Start. Its box then has the caret, as a chat you open does.", desktop, StringComparison.Ordinal);

        // The box takes the focus once its pane is drawn, at the end of its words, and only for an act that opened it.
        var focus = Flat(Page("ui", "src", "console", "box-focus.ts"));
        Assert.Contains("if (opened === undefined || box === null) return dropBox();", focus, StringComparison.Ordinal);
        Assert.Contains("if (field.disabled) return;", focus, StringComparison.Ordinal);
        Assert.Contains("field.focus(); const end = field.value.length; field.setSelectionRange(end, end);", focus, StringComparison.Ordinal);
        Assert.Contains("chat: 'textarea[aria-label=\"Your message\"]',", focus, StringComparison.Ordinal);
        Assert.Contains("start: 'textarea[aria-label=\"Who do you want to reach?\"]',", focus, StringComparison.Ordinal);

        // Each road the page names notes the act: a row, the Feed, each plus, Search, Jason's mark, Back and Forward.
        var side = Flat(Page("ui", "src", "console", "side.ts"));
        Assert.Contains("export function openRow(id: string, opened: Opened = openedHere()): void {", side, StringComparison.Ordinal);
        Assert.Contains("export function openAgentRow(id: string, opened: Opened = openedHere()): void {", side, StringComparison.Ordinal);
        Assert.Contains("here().dock.showChat(held, opened);", side, StringComparison.Ordinal);
        Assert.Contains("void newAgent(undefined, opened);", side, StringComparison.Ordinal);
        Assert.Contains("here().dock.chat(undefined, opened);", side, StringComparison.Ordinal);
        Assert.Contains("const opened = panel === 'start' ? openedHere() : undefined;", side, StringComparison.Ordinal);
        var palette = Flat(Page("ui", "src", "console", "palette.tsx"));
        Assert.Contains("if (chat !== null) here().dock.showChat(chat, opened);", palette, StringComparison.Ordinal);
        var shell = Flat(Page("ui", "src", "console", "console.tsx"));
        Assert.Contains("const opened = href(parseRoute(location.hash)) === address ? openedHere() : undefined;", shell, StringComparison.Ordinal);
        Assert.Contains("giveBox(chatPane(chatId), opened);", shell, StringComparison.Ordinal);
        Assert.Contains("giveBox(chatPane(id), opened);", shell, StringComparison.Ordinal);

        // The Agents page's rows, an agent's Chat tab activated and a link the person clicked note the act too; the arrows
        // along the tabs only move to a tab.
        var agents = Flat(Page("ui", "src", "console", "campaigns.ts"));
        Assert.Contains("here().dock.chat({ id: campaign.id, name: campaign.name }, openedHere());", agents, StringComparison.Ordinal);
        Assert.Contains("here().dock.page(parseRoute(`#/campaigns/${encodeURIComponent(id)}`), openedHere());", agents, StringComparison.Ordinal);
        var head = Flat(Page("ui", "src", "console", "agent-head.tsx"));
        Assert.Contains("each === 'chat' ? here().dock.page(agentChatRoute(id), openedHere()) : navigate(to(each))", head, StringComparison.Ordinal);
        var tabs = Flat(Page("ui", "src", "layout", "tabs.tsx"));
        Assert.Contains("if (tab && tab.key !== active) navigate(to(tab.key));", tabs, StringComparison.Ordinal);
        Assert.Contains("dock.showChat(held, act);", shell, StringComparison.Ordinal);
        Assert.Contains("if ('route' in place) return dock.page(place.route, act);", shell, StringComparison.Ordinal);

        // So do the other acts that open a chat: a Feed line's agent and the Dashboard's, Needs you's Open the chat, a
        // card's link (the dock gives the focus only where it is an agent's Chat), the classic pages' hand-off, the
        // Dashboard's New GTM agent, a row menu's Start conversation fresh, Start's send and the way out of Settings.
        var chat = Flat(Page("ui", "src", "console", "chat.tsx"));
        Assert.Contains("here().dock.chat({ id, name }, openedHere());", chat, StringComparison.Ordinal);
        Assert.Contains("here().dock.chat({ id, name }, openedHere());", Flat(Page("ui", "src", "console", "needs.ts")), StringComparison.Ordinal);
        Assert.Contains("here().dock.page(parseRoute(hash), openedHere());", Flat(Page("ui", "src", "console", "card-frame.ts")), StringComparison.Ordinal);
        Assert.Contains("here().dock.chat(campaign, openedHere());", shell, StringComparison.Ordinal);
        Assert.Contains("define('dash.new', () => void newAgent(undefined, openedHere()));", Flat(Page("ui", "src", "console", "dashboard.ts")), StringComparison.Ordinal);
        Assert.Contains("void begin(row, 'fresh', (held) => here().dock.showChat(held, opened));", Flat(Page("ui", "src", "console", "row-menu.tsx")), StringComparison.Ordinal);
        Assert.Contains("here().dock.showChat(id, opened);", Flat(Page("ui", "src", "console", "start.tsx")), StringComparison.Ordinal);
        var wayOut = Flat(Page("ui", "src", "screens", "settings", "way-out.ts"));
        Assert.Contains("return dock.show('start', opened);", wayOut, StringComparison.Ordinal);
        Assert.Contains("return dock.showChat(place.pane.slice('chat:'.length), opened);", wayOut, StringComparison.Ordinal);

        // The roads are listed in one table that the UI's tests hold to the source, so none is added without a row.
        var roads = Flat(Page("ui", "src", "console", "chat-roads.test.ts"));
        Assert.Contains("so a road added without a row here, or a row whose road went, is red.", roads, StringComparison.Ordinal);

        // Every chat's pane is a region: an agent's named by its header's heading, any other by its row's name.
        Assert.Contains("? { 'aria-labelledby': agentNameId(chat.campaignId!) } : { 'aria-label': chat.main ? t('side.feed') : chat.title };", chat, StringComparison.Ordinal);
        Assert.Contains("role=\"region\" {...named}>", chat, StringComparison.Ordinal);
        Assert.Contains("<h2 id={agentNameId(id)}>{name}</h2>", head, StringComparison.Ordinal);
    }

    /// <summary>
    /// The desktop's page says that Needs you shows one line for work held at a daily limit of launches, with the lift as
    /// the person and its reason, counted nowhere and absent from the Demo, and the notifications' page says a click's list
    /// shows it; the console draws that line from its own module, reads it beside the lists, and lifts with that reason.
    /// </summary>
    [Fact]
    public void The_pages_say_needs_you_shows_held_work_and_its_lift_and_the_console_draws_it_so()
    {
        var desktop = Flat(Page("docs", "desktop.md"));
        Assert.Contains("While work items wait on a daily limit of launches, one line at the top of Needs you says how many and until when, the day's end on your clock with its zone named, says that a lift lets every role in every agent run past today's limits until then, and offers **Lift today's limits**, which lifts as you, the person who approves there, with the reason \"Lifted from Needs you.\";", desktop, StringComparison.Ordinal);
        Assert.Contains("While the line shows and nothing else waits, Needs you does not say you are caught up, and still says nothing is waiting for your decision. The line is no item of the list: no number on Needs you, in the sidebar or on the tray counts it, and the Demo has none.", desktop, StringComparison.Ordinal);
        Assert.Contains("It opens Jason Desktop, on Needs you, as `jason ui open` does. Above that list, Needs you shows the work held at a daily limit of launches and the lift that lets it go.", Flat(Page("docs", "notifications.md")), StringComparison.Ordinal);

        var held = Flat(Page("ui", "src", "console", "needs-held.ts"));
        Assert.Contains("export const NEEDS_LIFT_REASON = 'Lifted from Needs you.';", held, StringComparison.Ordinal);
        Assert.Contains("api.call<LaunchesLift>('launches.lift', { reason: NEEDS_LIFT_REASON }, 'write')", held, StringComparison.Ordinal);
        Assert.Contains("if (mode.value === 'demo') return null;", held, StringComparison.Ordinal);
        Assert.Contains("heldShown() ? null : html`<div class=\"bd\">You're all caught up</div>`", Flat(Page("ui", "src", "console", "needs.ts")), StringComparison.Ordinal);
        Assert.Contains("await Promise.all([attention.load(api, false, followed), readHeld(api)]);", Flat(Page("ui", "src", "console", "needs.ts")), StringComparison.Ordinal);
        Assert.Contains("'needs.held.lift': \"Lift today's limits\",", Page("ui", "src", "locale", "en.ts"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Starting the runtime at logon is done at install, by the set-up an install ends in: the guide marks it so, says it
    /// starts nothing now, and gives the line that turns it off, so no agent asks for it or registers it again by hand.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_logon_start_is_marked_done_at_install()
    {
        var section = Flat(Section(Page("docs", "INSTALL.md"), "## 6. "));

        Assert.Contains("**Done at install.** The set-up an install ends in registers the runtime to start when you log on, and starts nothing now", section, StringComparison.Ordinal);
        Assert.Contains("jason runtime autostart disable", section, StringComparison.Ordinal);
        Assert.DoesNotContain("**Not done at install.**", section, StringComparison.Ordinal);
        Assert.DoesNotContain("starting the runtime at logon (§6)", Flat(Agent()), StringComparison.Ordinal);
    }

    /// <summary>
    /// The last section of the page is for a person who wants to read before pasting: what the quick start does, and where
    /// its text is.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_last_section_of_the_install_page_says_what_the_quick_start_does()
    {
        var install = Page("docs", "INSTALL.md");
        var section = Section(install, "## 9. ");

        Assert.Contains("[`skills/runtime/quick-start/SKILL.md`](../skills/runtime/quick-start/SKILL.md)", section, StringComparison.Ordinal);
        Assert.True(install.LastIndexOf("\n## ", StringComparison.Ordinal) == install.IndexOf("\n## 9. ", StringComparison.Ordinal),"the quick start's section is no longer the page's last.");
    }

    /// <summary>The two sentences of the README that may name TypeScript, as the README says them.</summary>
    private static readonly string[] TypeScriptSentences =
    [
        "Jason Desktop is TypeScript.",
        "TypeScript would need a build step on every machine that edits the plugin, and the runtime would still load only the JavaScript it produces, so we do not recommend it.",
    ];

    /// <summary>
    /// The README says what a plugin author meets today: a plugin is plain JavaScript, run by the engine the runtime
    /// embeds, and a <c>.ts</c> entry is refused at load. It never says TypeScript comes first, nor that plugins or the
    /// changes a person or an agent makes are written in TypeScript, which would send an agent to write a package the
    /// runtime refuses. Two sentences may name TypeScript, each pinned by its text: the one that says Jason Desktop is
    /// TypeScript, and the one that says why it is not recommended for a plugin. Any other sentence that names it fails.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_says_plugins_are_plain_javascript_and_never_typescript()
    {
        var page = Page("README.md");
        var readme = Flat(Unquoted(page)).Replace("**", string.Empty, StringComparison.Ordinal);

        Assert.Contains("Plugins are plain JavaScript.", readme, StringComparison.Ordinal);
        Assert.Contains("write plain JavaScript. Plugins and other changes go in JavaScript against the published contracts.", readme, StringComparison.Ordinal);
        Assert.Contains("\n### Plugins are JavaScript\n", page, StringComparison.Ordinal);
        Assert.DoesNotContain("TypeScript first", readme, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#typescript-first", readme, StringComparison.Ordinal);

        var named = Regex.Split(readme, @"(?<=[.!?])\s+")
            .Where(sentence => sentence.Contains("TypeScript", StringComparison.OrdinalIgnoreCase))
            .Where(sentence => !TypeScriptSentences.Contains(sentence, StringComparer.Ordinal))
            .ToList();
        Assert.True(named.Count == 0, "The README names TypeScript in a sentence other than the two it may: " + string.Join(" / ", named));
    }

    /// <summary>
    /// Every count the README states is the tree's own, wherever the page states it: the facts table, the Maturity row and
    /// "In numbers". The SDR operations and their families are what the sdr-operations skill's own source holds, one
    /// fragment per family. When a count moves, the page changes, never this row.
    /// </summary>
    [Fact]
    [Critical(Family.D1, "the README's counts are the tree's")]
    public void Every_count_the_readme_states_is_the_tree_s_own()
    {
        var root = Root();
        var readme = Flat(Unquoted(Page("README.md"))).Replace("**", string.Empty, StringComparison.Ordinal);

        string[] Files(string folder, string pattern) =>
            Directory.GetFiles(Path.Combine(root, folder), pattern, SearchOption.AllDirectories)
                .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
                .ToArray();
        int Skills(params string[] folder) =>
            Directory.GetDirectories(Path.Combine([root, .. folder])).Count(directory => File.Exists(Path.Combine(directory, "SKILL.md")));
        var families = Directory.GetFiles(Path.Combine(root, "skills", "business", "sdr-operations", "operations"), "*.yaml")
            .Where(file => Regex.IsMatch(Path.GetFileName(file), @"^\d\d-"))
            .ToArray();
        var operations = families.Sum(file => Regex.Matches(File.ReadAllText(file), @"(?m)^  - name: ").Count);

        (string Pattern, int[] Tree)[] counts =
        [
            (@"(\d+) guides", [Directory.GetFiles(Path.Combine(root, "docs"), "*.md").Length]),
            (@"(\d+) operation contracts", [Directory.GetFiles(Path.Combine(root, "docs", "contracts", "operations"), "*.json").Length]),
            (@"(\d+) (?:test|contract) fixtures", [Files(Path.Combine("docs", "contracts", "fixtures"), "*").Length]),
            (@"(\d+) API fixtures", [Files(Path.Combine("docs", "api", "fixtures"), "*").Length]),
            (@"(\d+) C# test files", [Files(Path.Combine("dotnet", "tests"), "*.cs").Length]),
            (@"(\d+) business skills, (\d+) runtime skills and (\d+) role skills", [Skills("skills", "business"), Skills("skills", "runtime"), Skills("skills", "runtime", "roles")]),
            (@"(\d+) SDR operations", [operations]),
            (@"(\d+) SDR operations in (\d+) families", [operations, families.Length]),
        ];

        var wrong = new List<string>();
        foreach (var (pattern, tree) in counts)
        {
            var said = Regex.Matches(readme, pattern);
            if (said.Count == 0)
            {
                wrong.Add($"the README no longer states /{pattern}/");
            }

            wrong.AddRange(said
                .Where(match => !match.Groups.Values.Skip(1).Select(group => int.Parse(group.Value, System.Globalization.CultureInfo.InvariantCulture)).SequenceEqual(tree))
                .Select(match => $"'{match.Value}', where the tree has {string.Join(", ", tree)}"));
        }

        Assert.True(wrong.Count == 0, "The README states a count the tree does not have: " + string.Join(" / ", wrong));
    }

    /// <summary>
    /// A person's own agent that lands on the README sees, within its first screen, what Jason is, why it was built, that
    /// installing it is the install page, and the prompt: the title, one paragraph, the short section on why Jason was
    /// built, the alpha box, then "Installing" with the prompt under it. What the project is, its architecture and its
    /// layout follow.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_opens_with_what_it_is_then_the_install_and_the_prompt()
    {
        var lines = OutsideFences(Page("docs", "handbook.md"));

        Assert.Equal(
            ["## Why we built Jason", "## Installing", "## What this is", "## Architecture", "## Repository layout"],
            lines.Where(line => line.StartsWith("## ", StringComparison.Ordinal)).Take(5));

        var installing = Array.IndexOf(lines, "## Installing");
        var what = Array.IndexOf(lines, "## What this is");
        Assert.Equal(["### Ask an agent to do it"], lines[installing..what].Where(line => line.StartsWith("### ", StringComparison.Ordinal)));

        var why = Array.IndexOf(lines, "## Why we built Jason");
        var alpha = Array.FindIndex(lines, line => line.StartsWith('>'));
        Assert.True(why >= 0 && why < alpha && alpha < installing, $"The README's opening is out of order: why at line {why}, the alpha box at {alpha}, \"## Installing\" at {installing}.");

        var opening = string.Join('\n', lines[..why].Concat(lines[alpha..installing]))
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(block => !block.StartsWith("# ", StringComparison.Ordinal) && !block.StartsWith('>'))
            .ToList();
        Assert.True(opening.Count == 2, $"Before \"## Installing\" the handbook has {opening.Count} paragraphs besides the title and the alpha box; it has the sentence that says what the page is, then one.");
        Assert.StartsWith("This is the technical page of a Jason installation:", opening[0], StringComparison.Ordinal);
    }

    /// <summary>
    /// A person who runs only a one-liner learns on the first screen what it did and that it is not the whole of it:
    /// between the licence sentence and the prompt, one paragraph says a one-liner installs the executable and teaches it
    /// its role skills, without which every role it launches runs untaught, and links the install page for the rest.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_s_first_screen_says_the_install_page_holds_the_rest()
    {
        var readme = Page("docs", "handbook.md");
        var licence = readme.IndexOf("Jason is released under the MIT licence: [LICENSE](../LICENSE).", StringComparison.Ordinal);
        var prompt = readme.IndexOf("### Ask an agent to do it", StringComparison.Ordinal);
        Assert.True(licence > 0 && prompt > licence, "the README no longer has the licence sentence followed by the prompt's heading.");

        var pointer = readme[licence..prompt].Split("\n\n").Select(Flat).SingleOrDefault(paragraph => paragraph.Contains("[docs/INSTALL.md](INSTALL.md)", StringComparison.Ordinal));
        Assert.True(pointer is not null, "Between the licence sentence and the prompt, no paragraph links the install page.");
        Assert.Contains("On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the command line your terminal and your agents use. It is installed once, updated once and removed once, and a one-liner installs it.", pointer, StringComparison.Ordinal);
        Assert.Contains("It ends by teaching it its role skills, without which every role it launches runs untaught.", pointer, StringComparison.Ordinal);
        Assert.Contains("teaching it its skills again where that step said it could not", pointer, StringComparison.Ordinal);
    }

    /// <summary>
    /// If anything stops the agent, it asks the person directly and says why, so a stop is a clear question and never a
    /// silent halt. The person who pastes the prompt has asked for the install, so it asks for no yes before it begins.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_asks_the_person_directly_when_anything_stops_it()
    {
        var prompt = Flat(Prompt());

        Assert.Contains("If anything stops you, ask me directly and tell me why.", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("wait for my yes", prompt, StringComparison.Ordinal);
    }

    /// <summary>
    /// The prompt names the install page alone and leaves where Jason comes from to it: a release, whose address its
    /// section 2 carries. The prompt names no package, no package manager and no address of a download, so the guard
    /// against commands holds.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_leaves_the_release_source_to_the_install_page()
    {
        Assert.DoesNotContain("/releases/", Prompt(), StringComparison.Ordinal);
        Assert.Contains(
            "https://get.jasonharness.ai/releases/latest/download/install.sh",
            Section(Page("docs", "INSTALL.md"), "## 2. "),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Jason is used from a release, and the first things a reader meets say so: the install page's section for an agent
    /// has it build nothing, and the README says under its opening, before Quick start, that nothing in the repository
    /// is built to use it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_and_the_readme_s_opening_say_Jason_is_used_from_a_release()
    {
        Assert.Contains("build nothing", Flat(Agent()), StringComparison.Ordinal);

        var readme = Page("README.md");
        var quickStart = readme.IndexOf("\n## Quick start\n", StringComparison.Ordinal);
        Assert.True(quickStart > 0, "the README has no Quick start section.");
        var sentence = readme[..quickStart].Split("\n\n").Select(Flat).SingleOrDefault(paragraph => paragraph.StartsWith("**You use Jason from a release.**", StringComparison.Ordinal));
        Assert.True(sentence is not null, "Before Quick start, no paragraph of the README says Jason is used from a release.");
        Assert.Contains("built", sentence, StringComparison.Ordinal);
        Assert.Contains("release", sentence, StringComparison.Ordinal);
    }

    /// <summary>
    /// A reader or an agent that lands on the README learns in the first paragraph under the centred header what Jason is
    /// and that it installs from a release, with the way to start one link away.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_s_first_paragraph_says_what_Jason_is_and_that_it_installs_from_a_release()
    {
        var readme = Page("README.md");
        var header = readme.IndexOf("\n</div>\n", StringComparison.Ordinal);
        Assert.True(header > 0, "the README has no centred header.");
        var first = Flat(readme[header..].Split("\n\n").Select(block => block.Trim()).First(block => block.Length > 0 && block is not "</div>" and not "---"));

        Assert.Contains("(#quick-start)", first, StringComparison.Ordinal);
        Assert.Contains("from a release", first, StringComparison.Ordinal);
    }

    /// <summary>
    /// Quick start is within the first screen, and above it the README draws nothing but its text and the shields.io
    /// badges. It opens with the centred header's <c>&lt;div align="center"&gt;</c> on its first line, and the header's
    /// other lines, up to its <c>&lt;/div&gt;</c>, hold text, links, <c>&lt;br&gt;</c> and shields.io badges alone: no
    /// other image, Markdown's or HTML's, no other HTML tag, no fence and no attachment's address; a badge's alt text
    /// holds no bracket, so no image hides behind one. Quick start begins within the first sixty lines, and between the
    /// header's <c>&lt;/div&gt;</c> and it the README holds Markdown text alone: no image, Markdown's or HTML's, no HTML
    /// tag or comment of any kind (a <c>&lt;picture&gt;</c>, <c>&lt;video&gt;</c>, <c>&lt;p&gt;</c> or <c>&lt;a&gt;</c>
    /// block as much as an <c>&lt;img&gt;</c>), no line holding <c>```</c> or <c>~~~</c> anywhere, so no fenced block in
    /// a quote or a list either, which GitHub draws as a diagram or a map when it names <c>mermaid</c> or
    /// <c>geojson</c>, and no address of a file attached through GitHub's editor, a picture or a video. So a picture, a
    /// GIF or a walkthrough is placed after the install and never above it: an agent once read a video above Quick start
    /// and missed the install address.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_s_quick_start_is_in_its_first_sixty_lines_with_no_image_above_it()
    {
        static bool Fence(string line) => line.Contains("```", StringComparison.Ordinal) || line.Contains("~~~", StringComparison.Ordinal);

        var lines = Page("README.md").Split('\n');
        Assert.True(lines[0] == "<div align=\"center\">", $"The README's first line is not the centred header's <div align=\"center\">: {lines[0]}");
        var quickStart = Array.IndexOf(lines, "## Quick start");
        Assert.True(quickStart >= 0 && quickStart < 60, $"The README's \"## Quick start\" is at line {quickStart + 1}, not within the first 60.");

        var header = Array.IndexOf(lines, "</div>");
        Assert.True(header >= 0 && header < quickStart, "the README has no centred header above Quick start.");
        for (var index = 1; index < header; index++)
        {
            var line = lines[index];
            var text = ShieldsBadge().Replace(BreakTag().Replace(line, string.Empty), string.Empty);
            Assert.False(
                text.Contains("![", StringComparison.Ordinal) || HtmlTag().IsMatch(text) || Fence(line) || line.Contains("/user-attachments/", StringComparison.Ordinal),
                $"Inside the centred header, line {index + 1} of the README holds more than text, links, <br> and shields.io badges (an image, an HTML tag, a fence or an attachment): {line}");
        }

        for (var index = header + 1; index < quickStart; index++)
        {
            var line = lines[index];
            Assert.False(
                line.Contains("![", StringComparison.Ordinal) || HtmlTag().IsMatch(line) || Fence(line) || line.Contains("/user-attachments/", StringComparison.Ordinal),
                $"Between the centred header and Quick start, line {index + 1} of the README is more than Markdown text (an image, an HTML tag, a fence or an attachment): {line}");
        }
    }

    /// <summary>
    /// Every picture the README draws with a tag names a file the tree holds wherever its address is a path of this
    /// repository: the <c>src</c> of an <c>&lt;img&gt;</c>, <c>&lt;image&gt;</c>, <c>&lt;source&gt;</c> or
    /// <c>&lt;video&gt;</c>, each candidate of a <c>srcset</c>, and a <c>poster</c>, read across quoted values that hold a
    /// <c>&gt;</c>. A path that climbs out of the repository's root fails rather than being looked up beside it. The link
    /// check reads Markdown's links and pictures and no HTML attribute, so without this a renamed or mistyped picture in
    /// such a tag, the star picture's say, would ship as a broken picture on a green run.
    /// </summary>
    [Fact]
    public void Every_picture_the_readme_draws_with_a_tag_names_a_file_the_tree_holds()
    {
        static IEnumerable<string> Addresses(Match attribute) =>
            attribute.Groups["name"].Value.Equals("srcset", StringComparison.OrdinalIgnoreCase)
                ? SrcsetCandidate().Matches(attribute.Groups["address"].Value).Select(candidate => candidate.Groups["address"].Value)
                : [attribute.Groups["address"].Value];

        var root = Path.GetFullPath(Root());
        var addresses = PictureTag().Matches(Page("README.md"))
            .SelectMany(tag => SourceAttribute().Matches(tag.Value))
            .SelectMany(Addresses)
            .ToList();
        Assert.True(
            addresses.Count > 0,
            "The README draws no picture with a tag, so this row holds nothing: it is here for the star picture's <img>, and a row that reads no address passes whatever the page names.");

        foreach (var address in addresses)
        {
            var own = OwnAddress().Match(address);
            if (!own.Success && (Scheme().IsMatch(address) || address.StartsWith("//", StringComparison.Ordinal) || address.StartsWith('#')))
            {
                continue;
            }

            var path = Uri.UnescapeDataString((own.Success ? own.Groups["path"].Value : address).Split('?', '#')[0].TrimStart('/'));
            var full = Path.GetFullPath(Path.Combine([root, .. path.Split('/')]));
            Assert.True(full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal), $"The README draws {address} with a tag, and {path} leads out of the repository.");
            Assert.True(File.Exists(full), $"The README draws {address} with a tag, and the tree holds no {path}.");
        }
    }

    /// <summary>
    /// The file for assistants opens its key facts with the install, and says Jason is used from a release.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_llms_file_opens_its_key_facts_with_the_install_from_a_release()
    {
        var lines = Page("llms.txt").Split('\n');
        var facts = Array.IndexOf(lines, "Key facts:");
        Assert.True(facts >= 0, "llms.txt has no \"Key facts:\".");
        var first = lines.Skip(facts + 1).First(line => line.StartsWith("- ", StringComparison.Ordinal));

        Assert.StartsWith("- Install:", first, StringComparison.Ordinal);
        Assert.Contains("from a release", first, StringComparison.Ordinal);
    }

    /// <summary>
    /// An install does not end on whether it worked: when Jason reports Ready, the agent starts the quick-start skill
    /// and takes the person to their first campaign.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_starts_the_quick_start_skill_when_Jason_is_ready() =>
        Assert.Contains(
            "When it reports Ready, start its quick-start skill and take me to my first campaign.",
            Flat(Prompt()),
            StringComparison.Ordinal);

    /// <summary>
    /// The prompt is these three lines, the same in the README, the handbook and the install page, and no others.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_is_three_lines_the_same_in_the_readme_the_handbook_and_the_install_page()
    {
        const string Lines =
            "Install Jason by following https://get.jasonharness.ai/install\n" +
            "When it reports Ready, start its quick-start skill and take me to my first campaign.\n" +
            "If anything stops you, ask me directly and tell me why.\n";

        Assert.Equal(Lines, Fenced(Page("README.md"), "```text\nInstall Jason by following"));
        Assert.Equal(Lines, Fenced(Page("docs", "handbook.md"), "```text\nInstall Jason by following"));
        Assert.Equal(Lines, Fenced(Page("docs", "INSTALL.md"), "```text\nInstall Jason by following"));
    }

    /// <summary>
    /// The prompt sends the agent to the install page as a single plain file: the download address's short path, which
    /// serves the page of <c>main</c> as plain text, the latest release's, because the public <c>main</c> moves only when
    /// a release is published.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_points_at_the_install_page_at_main() =>
        Assert.Contains("Install Jason by following https://get.jasonharness.ai/install", Flat(Prompt()), StringComparison.Ordinal);

    /// <summary>
    /// The steps live on the install page alone. The prompt names no command and no option, so steps cannot creep back
    /// into it and disagree with the page, as its <c>--source .</c> once did.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_prompt_names_no_command()
    {
        var prompt = Fenced(Page("README.md"), "```text\nInstall Jason by following");

        Assert.DoesNotContain("`", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("--", prompt, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"(?<![\w/-])jason(?![\w-])"), prompt);
        Assert.DoesNotMatch(new Regex(@"\b(?:curl|irm|iex|sh|pwsh|powershell|git|dotnet|winget|brew|npm)\b"), prompt);
    }

    /// <summary>
    /// The acts that need the person's word are marked with one phrase, spelled one way in the prompt and on the install
    /// page. Every mark on the page opens a paragraph inside §2–§6, the sections an agent performs; outside them the
    /// phrase appears only in the section for an agent, which says what it means and which of its own acts carry it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Ask_first_is_spelled_one_way_and_marks_acts_in_sections_2_to_6()
    {
        Assert.DoesNotContain("Ask first", Prompt(), StringComparison.OrdinalIgnoreCase);

        var install = Page("docs", "INSTALL.md");
        var found = AskFirst().Matches(install).ToList();
        Assert.All(found, match => Assert.Equal("Ask first", match.Value));

        var start = install.IndexOf("\n## 2. ", StringComparison.Ordinal);
        var end = install.IndexOf("\n## 7. ", StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, "docs/INSTALL.md no longer has §2 followed by §7.");

        var marks = found.Where(match => match.Index > start && match.Index < end).ToList();
        Assert.True(marks.Count == 3, $"docs/INSTALL.md marks {marks.Count} acts in §2–§6 \"Ask first.\"; it marks three.");
        Assert.All(marks, match => Assert.True(
            install.AsSpan(match.Index - 4).StartsWith("\n\n**Ask first.** ", StringComparison.Ordinal),
            $"The mark at offset {match.Index} of docs/INSTALL.md does not open a paragraph as \"**Ask first.**\"."));

        var outside = found.Where(match => match.Index < start || match.Index > end).ToList();
        var agent = install.IndexOf("### If an agent installs it", StringComparison.Ordinal);
        Assert.NotEmpty(outside);
        Assert.All(outside, match => Assert.InRange(match.Index, agent, start));
    }

    /// <summary>
    /// Each act that needs the person's word carries the mark where it is described: putting Jason on the PATH by hand
    /// (§2) and by the repair <c>jason status</c> prints (§5), deploying the packs into the agent's own configuration
    /// (§4). Registering the runtime to start at logon (§6) is not marked: an agent that installs says at the end that it can be done. The mark opens the paragraph before the act's commands,
    /// or the one after the paragraph that introduces it.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("## 2. ", "**Putting it on the PATH yourself.**", 1)]
    [InlineData("## 4. ", "```sh\njason skills install --dry-run\n", -1)]
    [InlineData("## 5. ", "which you type rather than hand back to `jason`.", 1)]
    public void Each_act_that_needs_the_person_s_word_is_marked(string section, string act, int neighbour)
    {
        var blocks = Section(Page("docs", "INSTALL.md"), section).Split("\n\n");
        var at = Array.FindIndex(blocks, block => block.Contains(act, StringComparison.Ordinal));
        Assert.True(at >= 0, $"{section.Trim()} no longer describes the act: {act}");

        var marked = blocks.ElementAtOrDefault(at + neighbour) ?? string.Empty;
        Assert.True(
            marked.StartsWith("**Ask first.** ", StringComparison.Ordinal),
            $"{section.Trim()} does not mark the act with \"**Ask first.**\"; the paragraph there reads: {marked}");
    }

    /// <summary>
    /// A release teaches itself from the repository at its published tag, so no page shows a release a command with
    /// <c>--source</c>: outside a checkout <c>--source .</c> exits 1 with "'.' holds no skills directory". The install
    /// page keeps <c>--source &lt;checkout&gt;</c> for a working tree, in the paragraph that says so.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("README.md", null)]
    [InlineData("docs/handbook.md", null)]
    [InlineData("docs/INSTALL.md", "**From a working tree.**")]
    public void No_page_teaches_a_release_with_source(string page, string? workingTree)
    {
        var text = Page(page.Split('/'));
        var fenced = false;
        var taught = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            if (FenceLine().IsMatch(line))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced && line.Trim().StartsWith("jason skills", StringComparison.Ordinal) && line.Contains("--source", StringComparison.Ordinal))
            {
                taught.Add(line.Trim());
            }
        }

        Assert.True(taught.Count == 0, $"{page} shows a release how to teach itself with --source:\n" + string.Join('\n', taught));

        if (workingTree is not null)
        {
            var paragraph = Section(text, "## 4. ").Split("\n\n").SingleOrDefault(block => block.StartsWith(workingTree, StringComparison.Ordinal));
            Assert.True(paragraph is not null, $"§4 has no paragraph opening with {workingTree}");
            Assert.Contains("`--source <checkout>`", paragraph, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The examples of a pinned install name the release this tree builds everywhere they are printed — the install
    /// page's two lines and its sentence, and each script's own help — in the address and in the option alike. A release
    /// publishes this tree at the tag of the version it builds, so the published page names the release it comes with;
    /// and a development bump that moves the version without them is red until it moves them too.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_pinned_examples_name_the_release_this_tree_builds()
    {
        var found = new List<(string File, string Version)>();
        foreach (var (file, text) in new[]
                 {
                     ("docs/INSTALL.md", Section(Page("docs", "INSTALL.md"), "## 2. ")),
                     ("install/install.sh", Page("install", "install.sh")),
                     ("install/install.ps1", Page("install", "install.ps1")),
                 })
        {
            foreach (Match match in PinnedVersion().Matches(text))
            {
                found.AddRange(match.Groups["version"].Captures.Select(capture => (file, capture.Value)));
            }
        }

        var expected = new[] { ("docs/INSTALL.md", 6), ("install/install.sh", 2), ("install/install.ps1", 2) };
        Assert.Equal(expected, found.GroupBy(pin => pin.File).Select(group => (group.Key, group.Count())));
        var builds = TreeVersion.Prefix();
        var other = found.Where(pin => pin.Version != builds).ToList();
        Assert.True(
            other.Count == 0,
            $"This tree builds {builds} (VersionPrefix in dotnet/Directory.Build.props), and the pinned examples name: "
            + string.Join(", ", other.Select(pin => $"{pin.File} {pin.Version}")));
    }

    /// <summary>
    /// §2 says how to install without running a downloaded script: the steps the script takes, in its order. The digest is
    /// checked, and a mismatch stops, before anything is unpacked; the notices keep the names the uninstall removes them
    /// by; the executable is run by its full path; and only then does the PATH come, as the act its own paragraph marks.
    /// Last, what the steps left in the temporary directory may go, named one by one so that nothing else goes with it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_s_hand_path_checks_the_digest_before_it_unpacks()
    {
        var hand = Flat(Subsection(Section(Page("docs", "INSTALL.md"), "## 2. "), "### By hand"));

        string[] steps =
        [
            "1. Download the archive and `checksums.txt` beside it: for the latest release,",
            "2. Check the archive's SHA-256 against its line in `checksums.txt`",
            "and stop if they differ.",
            "3. Unpack it into a new temporary directory",
            "named `jason-LICENSE` and `jason-THIRD-PARTY-NOTICES`.",
            "4. Run `jason --version` there, by its full path.",
            "5. Put that directory on the PATH, as *Putting it on the PATH yourself* above says",
            "Once `jason --version` answers there, the archive, `checksums.txt` and the temporary directory you unpacked into have done their work: you may delete those three — only those — with `rm -r <path>`.",
        ];

        var at = -1;
        foreach (var step in steps)
        {
            var next = hand.IndexOf(step, StringComparison.Ordinal);
            Assert.True(next > at, $"§2 *By hand* does not say, after what comes before it: {step}");
            at = next;
        }
    }

    /// <summary>
    /// The archive is unpacked somewhere of its own and the executable moved in. Unpacked straight into the install
    /// directory, it would write a bare <c>LICENSE</c> there — and on macOS and Linux that directory is
    /// <c>~/.local/bin</c>, which other tools share, so the file it overwrote would be another tool's.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_hand_path_unpacks_outside_the_install_directory()
    {
        var hand = Flat(Subsection(Section(Page("docs", "INSTALL.md"), "## 2. "), "### By hand"));

        Assert.Contains("Unpack it into a new temporary directory, and move the executable into the install directory", hand, StringComparison.Ordinal);
        Assert.DoesNotContain("Unpack it into the install directory", hand, StringComparison.Ordinal);
    }

    /// <summary>
    /// The steps by hand are Linux's: on Windows the install is Jason Desktop's installer, which the script checks and runs,
    /// so the page gives no executable for a person to unpack and unblock there.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_hand_path_places_no_executable_on_Windows() =>
        Assert.DoesNotContain(
            "Unblock-File",
            Flat(Subsection(Section(Page("docs", "INSTALL.md"), "## 2. "), "### By hand")),
            StringComparison.Ordinal);

    /// <summary>
    /// The install page ends by handing on, not by asking: §6's last paragraph says an agent that installed Jason starts
    /// the quick start, links the wiring check as a synthetic walk that is not the real work and taken only on the
    /// person's word, and says the first campaign is the real work, told in the person's own words. No sentence there
    /// says the agent asks what comes next.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_ends_by_starting_the_quick_start_and_never_by_asking_what_comes_next()
    {
        var start = Section(Page("docs", "INSTALL.md"), "## 6. ").TrimEnd().TrimEnd('-').TrimEnd();
        var last = Flat(start[(start.LastIndexOf("\n\n", StringComparison.Ordinal) + 2)..]);

        Assert.Contains(
            "An agent that installed Jason tells you where it keeps your files and what it ran, then starts the [`quick-start`](../skills/runtime/quick-start/SKILL.md) skill, which asks you one question and takes you to your first campaign.",
            last,
            StringComparison.Ordinal);
        Assert.Contains("[The wiring check](golden-path.md) — a page of its own, a synthetic walk to meet the system, your provider connected and proven with your own address, and not the real work — is mentioned in the skill's last line and taken only if you say so.", last, StringComparison.Ordinal);
        Assert.Contains(
            "The first campaign is the real work: you tell your agent about it in your own words — typed, a link, a file or a voice note — and it becomes a campaign planned with the business skills, [`campaign-planning`](../skills/business/campaign-planning/SKILL.md) first, and worked by Jason's roles.",
            last,
            StringComparison.Ordinal);
        Assert.DoesNotContain("asks you once", last, StringComparison.Ordinal);
        Assert.DoesNotContain("What comes next is yours to choose", last, StringComparison.Ordinal);
    }

    /// <summary>
    /// The page is named what it is. It proves the wiring — runtime, plugin, grant, route, one contact, one enrolment, read
    /// back — and its opening says so and points at the real work; so does the first place it sends a reader next.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_is_named_the_wiring_check_and_points_at_the_real_work()
    {
        var page = Page("docs", "golden-path.md");
        var opening = Flat(page.Split("\n\n")[1]);

        Assert.StartsWith("# The wiring check\n", page, StringComparison.Ordinal);
        Assert.StartsWith(
            "This page checks the wiring — the runtime, the plugin, its grant and its route, one contact and one enrolment — and reads it back. It is not the real work, which begins with a campaign planned with the business skills, [`campaign-planning`](../skills/business/campaign-planning/SKILL.md) first, and worked by [Jason's roles](../skills/runtime/roles).",
            opening,
            StringComparison.Ordinal);

        var further = Section(page, "## Where to go next");
        var first = further.IndexOf("\n- ", StringComparison.Ordinal) + 1;
        var second = further.IndexOf("\n- ", first, StringComparison.Ordinal);
        Assert.True(first > 0 && second > first, "\"Where to go next\" no longer opens with a list of at least two places.");
        var next = Flat(further[first..second]).Trim();
        Assert.Equal(
            "- [`campaign-planning`](../skills/business/campaign-planning/SKILL.md) — the real work, after this check or instead of it: a campaign planned with the business skills and worked by [Jason's roles](../skills/runtime/roles).",
            next);
    }

    /// <summary>
    /// Right after its opening, the page says it is a synthetic familiarisation run a person may skip, offered once, and
    /// what it makes at the provider: one real draft campaign, never started, holding nobody but them — so nobody walks it
    /// believing nothing real lands. After it, or instead of it, the real work begins the same way, with the person
    /// telling about their first campaign in their own words. And it says what a skip leaves undone: no provider is
    /// connected until the work needs one, and where on this page one is connected then. A reader who met the walk as the
    /// start of the work, or skipped it and met <c>no_route</c> with nothing said, would have been told less than the
    /// page knows. The paragraph is held whole, so a sentence added to it — one that made the finished walk the person's
    /// first campaign, say — is as red as one taken away.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_says_it_is_an_optional_synthetic_run_right_after_its_opening()
    {
        var blocks = Page("docs", "golden-path.md").Split("\n\n");
        Assert.True(blocks.Length > 2, "docs/golden-path.md has no paragraph after its opening.");

        Assert.Equal(
            "It is an explicitly synthetic familiarisation run, and you may skip it: the quick start mentions it in its last line and it is taken only when you say so. It meets the system and proves its wiring with your own address as the only contact. "
            + "What it makes at your provider is real, and small: one draft campaign in your account, which nobody starts and which holds nobody but you. "
            + "Skipped or finished, the real work begins the same way: with you telling your agent about your first campaign in your own words — typed, a link, a file or a voice note, or an example to start from. "
            + "Skipping it connects no provider: that waits until the work first needs one, and this page's Reply CLI section and steps 3 to 5 are how it is connected then.",
            Flat(blocks[2]));
    }

    /// <summary>
    /// Where the page names its provider, it says what the provider's own web app is for: four acts a person does there by
    /// a link — connecting a LinkedIn account, a mailbox by single sign-on, signing in, the first API key — and never the
    /// work, which no step of this page or of any Jason flow does there. The paragraph is held whole, right after the one
    /// that names the provider, so a use added to it is as red as one taken away.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_names_the_four_things_the_provider_s_web_app_is_for()
    {
        var blocks = Page("docs", "golden-path.md").Split("\n\n");
        Assert.True(blocks.Length > 4, "docs/golden-path.md has no paragraph after the one that names its provider.");

        Assert.StartsWith("The provider here is [Reply](https://reply.io)", Flat(blocks[3]), StringComparison.Ordinal);
        Assert.Equal(ProviderWebApp, Flat(blocks[4]));
    }

    /// <summary>The wiring check's paragraph on the provider's web app, flattened, as its fact holds it.</summary>
    private const string ProviderWebApp =
        "Reply's own web app is no step of this page, or of any Jason flow. "
        + "You open it by a link for four things only: connecting a LinkedIn account, connecting a mailbox by single sign-on, signing in, and creating your first API key. "
        + "Jason never sends you there for the work itself.";

    /// <summary>
    /// The README names the page for what it proves, says where the real work begins, and says the page is optional: a
    /// synthetic walk offered once, which a person may skip for the real work at once.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_names_the_wiring_check_and_where_the_real_work_begins()
    {
        var readme = Flat(Page("docs", "handbook.md"));

        Assert.Contains("**The wiring check** — an empty installation brought to a routed plugin, one enrolment of your own address approved by you and performed against the provider, and the history it leaves — is [docs/golden-path.md](golden-path.md), and every command on that page is executed by a test.", readme, StringComparison.Ordinal);
        Assert.Contains(
            "It proves the wiring and is not the real work, which begins with a campaign planned with the business skills ([`campaign-planning`](../skills/business/campaign-planning/SKILL.md) first) and worked by Jason's roles.",
            readme,
            StringComparison.Ordinal);
        Assert.Contains(
            "It is optional: a synthetic walk, mentioned at the end of the quick start and taken only when you say so, which you may skip for the real work at once — and that begins with you telling your agent about your first campaign in your own words.",
            readme,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// No page that hands a reader to the wiring check calls it by a name it had before — the first run, the golden path,
    /// the first-use walkthrough: it is a check of the wiring, and the real work is a campaign. Nor a sandbox: it makes a
    /// real draft campaign at the person's provider and enrols their own address, and the published pages keep that word
    /// for an isolation boundary. A file path is not prose, and the executable's own "first runs" is another matter, so
    /// neither is read as one. Codex's sandbox is that isolation boundary, the meaning the word is kept for, so the word
    /// may stand in the phrases "its sandbox" and "Codex's sandbox" alone: a sentence that names Codex and runs on to list
    /// other hosts says nothing else about a sandbox.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("README.md")]
    [InlineData("docs/handbook.md")]
    [InlineData("docs/INSTALL.md")]
    [InlineData("docs/golden-path.md")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md")]
    [InlineData("skills/runtime/managed-campaign-work/SKILL.md")]
    public void No_page_calls_the_wiring_check_by_a_name_it_had_before(string page)
    {
        var said = Regex.Split(Flat(Page(page.Split('/'))), @"(?<=[.!?])\s+")
            .SelectMany(sentence => Regex.Matches(sentence, @"\b(?:first run|golden path|first[- ]use walkthrough|(?<!\b(?:its|Codex's) )sandbox)\b", RegexOptions.IgnoreCase)
                .Select(name => $"'{name.Value}' in: {sentence}"))
            .ToList();
        Assert.True(said.Count == 0, $"{page} still calls the wiring check by a name it had before: " + string.Join(" / ", said));
    }

    /// <summary>
    /// The golden path's section for an agent, byte for byte, is held by its digest, as the install page's is: the rules an
    /// agent follows on a first run against a real account are in it, and a change to them is a deliberate one.
    /// </summary>
    [Fact]
    [Critical(Family.D1, "the golden path's agent section hosts were read against")]
    public void The_golden_path_s_agent_section_is_the_text_the_hosts_read() =>
        Assert.Equal(GoldenAgentSectionDigest, "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(GoldenAgent()))));

    /// <summary>
    /// The golden path marks two kinds of act: one that needs the person's word, and one that is the person's own and never
    /// the agent's. Each phrase is spelled one way. Each mark opens a paragraph where its act is described, and each phrase
    /// appears once more, in the section for an agent, where it is said what it means.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_marks_are_spelled_one_way()
    {
        var page = Page("docs", "golden-path.md");
        var agent = page.IndexOf("\n### If an agent runs it\n", StringComparison.Ordinal);
        var end = agent + GoldenAgent().Length;
        Assert.True(agent > 0, "docs/golden-path.md has no section for an agent that runs it.");

        foreach (var mark in new[] { "Ask first", "Yours to do" })
        {
            var found = Regex.Matches(page, Regex.Escape(mark), RegexOptions.IgnoreCase).ToList();
            Assert.All(found, match => Assert.Equal(mark, match.Value));

            var inside = found.Where(match => match.Index > agent && match.Index < end).ToList();
            Assert.True(inside.Count == 1, $"The section for an agent names \"{mark}.\" {inside.Count} times; it names it once.");

            var outside = found.Where(match => match.Index < agent || match.Index > end).ToList();
            Assert.NotEmpty(outside);
            Assert.All(outside, match => Assert.True(
                page.AsSpan(match.Index - 4).StartsWith($"\n\n**{mark}.** ", StringComparison.Ordinal),
                $"The mark \"{mark}.\" at offset {match.Index} of docs/golden-path.md does not open a paragraph."));
        }
    }

    /// <summary>
    /// Each act of the wiring check that is the person's carries its mark where it is described: installing Node is a
    /// system package, theirs to allow; the sign-in is theirs alone, so the key never passes through an agent; making the
    /// provider's campaign is the first write to their account there, so it waits for their word; the approval is their
    /// decision; and the way back takes them out of the provider's campaign on their word.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("### The Reply CLI", "Where Node is missing, or older than 20", 0, "Ask first.")]
    [InlineData("### The Reply CLI", "```\nreply auth login\n", -1, "Yours to do.")]
    [InlineData("## 6. ", "--operation campaign.create", -1, "Ask first.")]
    [InlineData("## 7. ", "```\njason approval list\n", -1, "Ask first.")]
    [InlineData("### The way back", "--operation enrollment.stop", -1, "Ask first.")]
    public void Each_act_on_the_golden_path_that_is_the_person_s_is_marked(string section, string act, int neighbour, string mark)
    {
        var page = Page("docs", "golden-path.md");
        var text = section.StartsWith("## ", StringComparison.Ordinal) ? Section(page, section) : Subsection(page, section);
        var blocks = text.Split("\n\n");
        var at = Array.FindIndex(blocks, block => block.Contains(act, StringComparison.Ordinal));
        Assert.True(at >= 0, $"{section.Trim()} no longer describes the act: {act}");

        var marked = blocks.ElementAtOrDefault(at + neighbour) ?? string.Empty;
        Assert.True(
            marked.StartsWith($"**{mark}** ", StringComparison.Ordinal),
            $"{section.Trim()} does not mark the act with \"**{mark}**\"; the paragraph there reads: {marked}");
    }

    /// <summary>
    /// A stranger has no checkout, so the package comes from the release they run: <c>jason-plugin-reply.zip</c> and
    /// <c>checksums.txt</c>, downloaded from the product's address at <c>v&lt;version&gt;</c>, and the package unpacked in
    /// the same line that checks it against the other, so that nothing can unpack it after a failed check — in sh for
    /// macOS and Linux and in PowerShell for Windows. The tree <c>jason skills install</c> fetched is the fallback; nothing
    /// is cloned, and nothing is copied out of a checkout. That the lines install the tree's package, and unpack nothing
    /// that fails its check however they are run, is executed elsewhere, against a stand-in for the release.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_installs_the_package_from_the_release()
    {
        var page = Page("docs", "golden-path.md");
        var step = Section(page, "## 3. ");

        Assert.Equal(["jason plugin install reply"], FencedLines(Regex.Match(step, "```\n.*?\n```", RegexOptions.Singleline).Value));

        var said = Flat(step);
        Assert.Contains("Every release of Jason from 0.11.0 on publishes the Reply plugin's directory as `jason-plugin-reply.zip`", said, StringComparison.Ordinal);
        Assert.Contains("holds it to its line in `checksums.txt` and, unpacked, to that digest, and only then moves it in whole as `~/.jason/plugins/reply`.", said, StringComparison.Ordinal);
        Assert.Contains("A package that does not match places nothing: the verb exits 1, says why, and you stop and say so too.", said, StringComparison.Ordinal);
        Assert.Contains("`--replace` swaps it for the release's.", said, StringComparison.Ordinal);
        Assert.Contains("Without a runtime the package is placed all the same, and the runtime loads it at its next start; the verb never starts one.", said, StringComparison.Ordinal);
        Assert.Contains("Where the release cannot be reached, the tree `jason skills install` fetched", said, StringComparison.Ordinal);
        Assert.Contains("cp -r ~/.jason/skills/staged/v<version>/plugins/reply ~/.jason/plugins/reply", step, StringComparison.Ordinal);
        Assert.DoesNotContain("There is no install verb", said, StringComparison.Ordinal);
        Assert.DoesNotContain("curl ", step, StringComparison.Ordinal);
        Assert.DoesNotContain("irm ", step, StringComparison.Ordinal);
        Assert.DoesNotContain("git clone", step, StringComparison.Ordinal);
        Assert.DoesNotContain("cp -r plugins/reply ~/.jason/plugins/reply", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// The section for an agent says where every file the run makes goes — the package step 3 places, into Jason's data
    /// directory, and the one file step 6 writes, into the system's temporary directory — never the folder the run was
    /// started in.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_s_agent_says_where_the_run_s_files_go() =>
        Assert.Contains(
            "nothing in this run writes there — the package step 3 places goes into Jason's data directory, and the one file step 6 makes goes in the system's temporary directory.",
            Flat(GoldenAgent()),
            StringComparison.Ordinal);

    /// <summary>
    /// The first run is started from wherever the person happens to be, which is often no repository at all, so the page
    /// assumes none: nothing in the run writes into that folder, and the one file it makes goes to the temporary directory.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_assumes_no_repository_or_folder()
    {
        var page = Flat(Page("docs", "golden-path.md"));

        Assert.Contains("It assumes no repository and no particular folder: start in any folder of yours, and nothing in this run writes there", Flat(GoldenAgent()), StringComparison.Ordinal);
        Assert.Contains("`contacts.json`, in the system's temporary directory, holds your address and nothing else.", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// Step 6 is two acts, and an agent that joins them into one shell line hands its harness one command to refuse whole:
    /// the file first, written by the agent's own file tool, then each command alone. The file is printed as it is
    /// meant to be, the address and nothing else, and the command names it where it was written.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_writes_the_contacts_file_on_its_own_and_runs_each_command_alone()
    {
        var step = Section(Page("docs", "golden-path.md"), "## 6. ");

        Assert.Contains("First the file, on its own:", Flat(step), StringComparison.Ordinal);
        Assert.Contains("An agent writes it with its own file tool, not from a shell line:", Flat(step), StringComparison.Ordinal);
        Assert.Contains("Then the commands, one at a time:", Flat(step), StringComparison.Ordinal);

        var fenced = FencedLines(step);
        Assert.Contains("[{\"channels\":[{\"channel\":\"email\",\"value\":\"<your address>\"}]}]", fenced);
        Assert.DoesNotContain("first_name", step, StringComparison.Ordinal);
        Assert.Contains("jason campaign add-contacts cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --file <temporary directory>/contacts.json --match-by email", fenced);
        Assert.DoesNotContain(fenced, line => line.Contains("--file contacts.json", StringComparison.Ordinal));
    }

    /// <summary>
    /// The golden path's arguments are single-quoted JSON, which bash, zsh and PowerShell 7.3 and later hand over as
    /// written; a double-quoted argument with escaped quotes inside reaches the CLI split in two under PowerShell. Windows
    /// PowerShell 5.1 strips the quotes inside even single quotes, so the page names the form that takes no quoting at
    /// all: the arguments in a file, given with <c>--file</c>.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_gives_its_arguments_in_a_form_each_shell_takes()
    {
        var page = Page("docs", "golden-path.md");
        var inputs = FencedLines(page).Where(line => line.Contains("--input", StringComparison.Ordinal)).ToList();

        Assert.Equal(7, inputs.Count);
        Assert.All(inputs, line => Assert.Contains("--input '{", line, StringComparison.Ordinal));
        Assert.DoesNotContain(inputs, line => line.Contains("\\\"", StringComparison.Ordinal));
        Assert.Contains(
            "Windows PowerShell 5.1 strips the quotes inside them, and the CLI then refuses the line with exit 2 before anything is made. There, write the arguments into a file as `{\"context\":{\"input\":…}}`, with your own file tool if you are an agent, and pass it with `--file` in place of `--input`.",
            Flat(Section(page, "## 6. ")),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The Reply CLI signs in by its own route, which may be a page in the browser: said where the sign-in is, so that a
    /// person is not surprised by it, and outside the section for an agent, whose digest it does not move.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_says_the_sign_in_may_open_a_browser() =>
        Assert.Contains(
            "**Yours to do.** Sign in, in your own terminal, as the person whose account it is. It may open your browser:",
            Subsection(Page("docs", "golden-path.md"), "### The Reply CLI"),
            StringComparison.Ordinal);

    /// <summary>
    /// The wiring check enrols only into a provider's campaign nobody has started and that holds nobody: the read of it
    /// must say it is a draft, and the read of its people that their count is 0. Anything else — a started campaign,
    /// somebody already in it, a count the provider would not give — stops the run before anything is written to it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_stops_on_anything_but_a_draft_that_holds_nobody()
    {
        var agent = Flat(GoldenAgent());

        Assert.Contains("`campaign.get` must answer `draft` before anything is written to it. Any other status stops the run, and you say why.", agent, StringComparison.Ordinal);
        Assert.Contains("`enrollment.list` must answer a `total` of 0 before the enrolment. Any other count, null included, stops the run.", agent, StringComparison.Ordinal);
        Assert.Contains("The enrolment refuses a collision (`collision: refuse`), and `total` is 1 after it.", agent, StringComparison.Ordinal);
        Assert.Contains(
            "Anything else stops the run here: a provider's campaign that has started, or that already holds somebody, is not one this run enrols into.",
            Flat(Section(Page("docs", "golden-path.md"), "## 6. ")),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// What keeps the wiring check from sending is that nothing in it starts the provider's campaign: the page says so,
    /// tells an agent never to start one, and prints no command that would.
    /// </summary>
    [Fact]
    [Critical(Family.D1, "the wiring check stays synthetic")]
    public void The_wiring_check_never_starts_the_provider_s_campaign()
    {
        var page = Page("docs", "golden-path.md");

        Assert.Contains("A provider's campaign nobody started sends nothing, and this run never starts one.", Flat(page), StringComparison.Ordinal);
        Assert.Contains("A provider's campaign nobody started sends nothing, and this run never starts one: never run `campaign.activate`.", Flat(GoldenAgent()), StringComparison.Ordinal);

        // The run does start something: Jason's own campaign, so its work can run. Said beside the command, so that
        // "this run never starts one" is not read as forbidding it, nor the command as starting the provider's campaign.
        Assert.Contains(
            "`jason campaign start` starts Jason's own campaign, so the work below can run; nothing at the provider is started.",
            Flat(Section(page, "## 6. ")),
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            FencedLines(page),
            line => line.Contains("campaign.activate", StringComparison.Ordinal) || line.Contains("sequence start", StringComparison.Ordinal));
    }

    /// <summary>
    /// Making the provider's campaign is the first thing an installation writes to the person's account there. Its
    /// contract runs it without a question — a draft that holds nobody reaches nobody — so the question is the page's
    /// own, said with its reason, and the one question an agent asks first names it among what the run writes. The
    /// person no longer makes it themselves.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_asks_before_its_first_write_to_the_provider_and_says_why()
    {
        var step = Flat(Section(Page("docs", "golden-path.md"), "## 6. "));
        var agent = Flat(GoldenAgent());

        Assert.Contains(
            "**Ask first.** The next command makes the provider's campaign, the first thing this installation writes to your account at the provider. Its contract asks no question, because a draft that holds nobody reaches nobody; this page asks, because it is the first write.",
            step,
            StringComparison.Ordinal);
        Assert.Contains(
            "what this run writes — the package into Jason's data directory, the grant and the route into its `settings.json`, and one draft campaign in their account at the provider;",
            agent,
            StringComparison.Ordinal);
        Assert.Contains("- The provider's campaign is the one step 6 makes on their yes, never one that was there before.", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("making the sequence", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two things are called <c>campaign.create</c>. The page says which one it runs — the provider operation, which makes
    /// the provider's campaign for Jason's campaign by its name, in the voice the approval summaries use — and that it is
    /// not the verb that made Jason's own; and a name the provider already holds is said with what to do next.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_says_which_campaign_create_it_means()
    {
        var step = Flat(Section(Page("docs", "golden-path.md"), "## 6. "));

        Assert.Contains(
            "This `campaign.create` is the provider operation: it makes the provider's campaign for Jason's campaign Wiring check — at Reply, a sequence — and links the two. It is not `jason campaign create` above, which made Jason's own campaign:",
            step,
            StringComparison.Ordinal);
        Assert.Contains("](contracts/README.md)", step, StringComparison.Ordinal);
        Assert.Contains(
            "Its `result` holds one item, which says what was made: `state` is `draft`, `enrolled` is 0 and `steps_added` is 1; its `campaign_external_id` is the provider's identifier for it,",
            step,
            StringComparison.Ordinal);
        Assert.Contains(
            "`campaign_external_id` is the provider's identifier for it, which Jason's campaign now carries as its pin — `jason campaign get` lists it under `external_ids`. Every command below works by that pin and names no provider identifier.",
            step,
            StringComparison.Ordinal);
        Assert.Contains("fails `campaign_name_taken`, and nothing is made: ask the person for another name, and create it with a key of its own.", step, StringComparison.Ordinal);
    }

    /// <summary>
    /// A provider operation is claimed only in an active Jason campaign — a draft one is a backlog — so Jason's campaign is
    /// started before the create's work item, and every other provider operation comes after the create: it works by the
    /// pin the create leaves, and names no provider identifier of its own.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_starts_Jason_s_campaign_before_the_create_and_reads_after_it()
    {
        var page = Page("docs", "golden-path.md");
        var lines = FencedLines(Section(page, "## 6. "));
        var start = lines.FindIndex(line => line.StartsWith("jason campaign start ", StringComparison.Ordinal));
        var create = lines.FindIndex(line => line.Contains("--operation campaign.create ", StringComparison.Ordinal));
        var others = lines
            .Select((line, index) => (line, index))
            .Where(row => row.line.Contains("--kind provider_op", StringComparison.Ordinal) && row.index != create)
            .ToList();

        Assert.True(start >= 0 && create > start, $"Step 6 creates the provider's campaign at line {create} of its commands and starts Jason's campaign at line {start}.");
        Assert.NotEmpty(others);
        Assert.All(others, row => Assert.True(row.index > create, $"Step 6 runs this before the create: {row.line}"));
        Assert.False(ProviderIdentifierOutsideSender(page), "A provider operation's line names a provider identifier outside message.send's sender.");
    }

    /// <summary>
    /// No step of the wiring check sends the person to the provider's own interface. The one act that is theirs alone is
    /// the sign-in, because the key must not pass through an agent; so outside the section for an agent, which says what
    /// the mark means, "Yours to do." marks that act and no other.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_only_person_s_own_act_on_the_wiring_check_is_the_sign_in()
    {
        const string Mark = "**Yours to do.**";
        var page = Page("docs", "golden-path.md");
        var agent = page.IndexOf("\n### If an agent runs it\n", StringComparison.Ordinal);
        var end = agent + GoldenAgent().Length;
        Assert.True(agent > 0, "docs/golden-path.md has no section for an agent that runs it.");

        var marked = Regex.Matches(page, Regex.Escape(Mark))
            .Where(match => match.Index < agent || match.Index > end)
            .Select(match => page[match.Index..page.IndexOf("\n", match.Index, StringComparison.Ordinal)])
            .ToList();
        Assert.True(
            marked.Count == 1 && marked[0].StartsWith($"{Mark} Sign in, in your own terminal", StringComparison.Ordinal),
            "Outside the section for an agent, docs/golden-path.md marks these acts as the person's own:\n" + string.Join('\n', marked));
    }

    /// <summary>
    /// Each create on the page carries a key of its own. A key the page gave twice would answer the second create with
    /// <c>idempotency_key_reused</c>, exit 1, in front of a person following it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Every_create_on_the_wiring_check_has_a_key_of_its_own()
    {
        var keys = FencedLines(Page("docs", "golden-path.md"))
            .Select(line => Regex.Match(line, @"--idempotency-key (\S+)"))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToList();
        var twice = keys.GroupBy(key => key, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToList();

        Assert.True(keys.Count >= 7, $"docs/golden-path.md gives {keys.Count} creates a key: {string.Join(", ", keys)}.");
        Assert.True(twice.Count == 0, $"docs/golden-path.md gives more than one create the key {string.Join(", ", twice)}.");
    }

    /// <summary>
    /// The page names Jason's campaign in its prose by the name its command creates it with, so the sentence that tells
    /// the two campaigns apart is about the campaign the reader made.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_names_Jason_s_campaign_as_it_creates_it()
    {
        var step = Section(Page("docs", "golden-path.md"), "## 6. ");
        var create = Assert.Single(FencedLines(step), line => line.StartsWith("jason campaign create ", StringComparison.Ordinal));
        var name = Regex.Match(create, "--name \"([^\"]+)\"");
        Assert.True(name.Success, $"Step 6 creates Jason's campaign without a quoted name: {create}");

        Assert.Contains($"the provider's campaign for Jason's campaign {name.Groups[1].Value} —", Flat(step), StringComparison.Ordinal);
    }

    /// <summary>
    /// What the page claims about the provider's campaign it made is three facts, said once: it was never started, it holds
    /// nobody but you, and its one step is a task, there only so that it can exist. Nothing about a mailbox, a sender or a
    /// schedule: the provider attaches its own default mailbox and schedule to a campaign it makes, so a sentence saying
    /// none is attached would be false.
    /// </summary>
    /// <remarks>
    /// The mailbox and sender words are refused on the whole page but one paragraph: the one that names what the
    /// provider's web app is for, whose mailbox is a person connecting their own in that app rather than anything said
    /// about the campaign, and which its own fact holds word for word, so nothing else can arrive in it. The schedule
    /// words are refused from step 6 to the end of step 8, where the provider's campaign is made, read and left, because
    /// step 1 says rightly that the runtime owns "the schedule" of its own work.
    /// </remarks>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_claims_three_facts_about_the_provider_s_campaign_and_nothing_about_a_sender()
    {
        var page = Page("docs", "golden-path.md");

        Assert.Contains(
            "So the provider's campaign this run made was never started, holds nobody but you, and has one task step, added only so that it can exist.",
            Flat(Section(page, "## 8. ")),
            StringComparison.Ordinal);

        var sender = SendingSideWords(page);
        Assert.False(sender.Success, $"docs/golden-path.md says something about the provider's sending side: '{sender.Value}' at offset {sender.Index} of the page without the paragraph on the provider's web app.");

        var made = ScheduleWordsInSteps(page);
        Assert.False(made.Success, $"Steps 6 to 8 say something about the provider's schedule or sending address: '{made.Value}' at offset {made.Index}.");
    }

    /// <summary>
    /// The page without its section on a direct send, from that section's heading to the next heading and no further:
    /// the one place where a mailbox is the subject, since a direct send goes from one. Every other word of the page stays
    /// under the bans the guards above and below hold.
    /// </summary>
    private static string WithoutDirectSend(string page)
    {
        var direct = Section(page, "## A direct send");
        Assert.StartsWith("## A direct send\n", direct, StringComparison.Ordinal);
        Assert.Contains(direct, page, StringComparison.Ordinal);
        return page.Replace(direct, string.Empty, StringComparison.Ordinal);
    }

    private static Match SendingSideWords(string page)
    {
        var scanned = string.Join("\n\n", WithoutDirectSend(page).Split("\n\n").Where(block => Flat(block) != ProviderWebApp));
        return Regex.Match(scanned, @"\b(?:mailbox(?:es)?|senders?|sending accounts?|email accounts?)\b", RegexOptions.IgnoreCase);
    }

    private static Match ScheduleWordsInSteps(string page)
    {
        var from = page.IndexOf("\n## 6. ", StringComparison.Ordinal);
        var to = page.IndexOf("\n## A direct send\n", StringComparison.Ordinal);
        Assert.True(from > 0 && to > from, "docs/golden-path.md no longer has step 6 followed by \"A direct send\".");
        var made = Regex.Match(page[from..to], @"\b(?:schedules?|sending address(?:es)?|sends? from)\b", RegexOptions.IgnoreCase);
        return made;
    }

    /// <summary>
    /// The section on a direct send says first what it is: a real send that cannot be undone, to the person's own address.
    /// It reads the send mode before the item is made, makes the approval's preview be read before the approval is given,
    /// and gives the approval in a named person's name; and it is the email channel's alone.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_direct_send_says_it_is_real_reads_the_approval_before_it_is_given_and_names_who_gives_it()
    {
        var section = Section(Page("docs", "golden-path.md"), "## A direct send");
        var first = Flat(section.Split("\n\n")[1]);
        Assert.StartsWith(
            "This is a real send, and it cannot be undone: one email that arrives, from one of your mailboxes at the provider, to your own address",
            first,
            StringComparison.Ordinal);
        Assert.Contains("It is run only when you ask for it.", first, StringComparison.Ordinal);

        var lines = FencedLines(section);
        var mode = lines.FindIndex(line => line.StartsWith("jason campaign get ", StringComparison.Ordinal));
        var create = lines.FindIndex(line => line.StartsWith("jason workitem create ", StringComparison.Ordinal) && line.Contains("--operation message.send ", StringComparison.Ordinal));
        var get = lines.FindIndex(line => line.StartsWith("jason approval get ", StringComparison.Ordinal));
        var approve = lines.FindIndex(line => line.StartsWith("jason approval approve ", StringComparison.Ordinal));
        Assert.True(mode >= 0 && create > mode, "the send mode is read after the item is made, or not at all.");
        Assert.True(get > create && approve > get, "`approval get` does not stand between the item and `approval approve`.");
        Assert.Contains(" --actor human:", lines[approve], StringComparison.Ordinal);
        Assert.Contains("--channel email", lines.Single(line => line.Contains("--operation sender.list", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("--channel email", lines.Single(line => line.StartsWith("jason sender list ", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("`automatic`", section, StringComparison.Ordinal);
        Assert.Contains("the yes comes before the item is made", Flat(section), StringComparison.Ordinal);
        Assert.Contains("so there is none for LinkedIn.", Flat(section), StringComparison.Ordinal);
    }

    /// <summary>
    /// The exclusions above are exact. A banned word put into step 6, where the provider's campaign is made, is found
    /// again; so is one put into the page's opening, and a provider identifier put into a provider operation's input. Only
    /// the direct send's own section and its <c>sender</c> are let through.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_exclusions_for_the_direct_send_let_the_old_bans_bite_everywhere_else()
    {
        var page = Page("docs", "golden-path.md");
        Assert.False(SendingSideWords(page).Success);
        Assert.False(ScheduleWordsInSteps(page).Success);

        var step6 = page.Replace("## 6. Create the work\n", "## 6. Create the work\n\nThe campaign has a mailbox and a schedule.\n", StringComparison.Ordinal);
        Assert.NotEqual(page, step6);
        Assert.True(SendingSideWords(step6).Success, "a mailbox named in step 6 is no longer found.");
        Assert.True(ScheduleWordsInSteps(step6).Success, "a schedule named in step 6 is no longer found.");

        var opening = page.Replace("# The wiring check\n", "# The wiring check\n\nThis page names a sender.\n", StringComparison.Ordinal);
        Assert.NotEqual(page, opening);
        Assert.True(SendingSideWords(opening).Success, "a sender named in the opening is no longer found.");

        var guarantees = page.Replace("## What this guarantees\n", "## What this guarantees\n\nA mailbox is named here.\n", StringComparison.Ordinal);
        Assert.NotEqual(page, guarantees);
        Assert.True(SendingSideWords(guarantees).Success, "a mailbox named after the direct send's section is no longer found.");

        Assert.True(ProviderIdentifierOutsideSender(page + "\n```\njason workitem create cmp_1 --kind provider_op --operation campaign.get --input '{\"external_id\":\"7\"}'\n```\n"));
        Assert.True(ProviderIdentifierOutsideSender(
            "```\njason workitem create cmp_1 --kind provider_op --operation message.send --input '{\"sender\":{\"x\":1},\"external_id\":\"7\"}'\n```\n"));
        Assert.False(ProviderIdentifierOutsideSender(page));
    }

    /// <summary>
    /// A provider operation's printed line carries no provider identifier, except inside <c>message.send</c>'s own
    /// <c>sender</c>: the account a person chose from the list, which is no pin of a campaign the run made.
    /// </summary>
    private static bool ProviderIdentifierOutsideSender(string page) =>
        FencedLines(page).Any(line =>
            line.Contains("--kind provider_op", StringComparison.Ordinal)
            && line.Contains("external_id", StringComparison.Ordinal)
            && (!line.Contains("--operation message.send ", StringComparison.Ordinal)
                || Regex.Replace(line, "\"sender\":\\{[^{}]*\\}", string.Empty).Contains("external_id", StringComparison.Ordinal)));

    /// <summary>
    /// The way back takes the person out of the provider's campaign, on their word, and then leaves the campaign where it
    /// is: it holds nobody and sends nothing. Archiving or deleting it is the person's choice and never a step, and the
    /// page has one name for it — no "trial" anything. Its commands are the stop and, after it, the pause of Jason's own
    /// campaign, and nothing else.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_way_back_takes_you_out_and_then_leaves_the_provider_s_campaign()
    {
        const string LeaveIt = "Then leave it: the provider's campaign this run made holds nobody and sends nothing. Archiving or deleting it is yours to choose, whenever you like, and no step of this page.";
        var page = Page("docs", "golden-path.md");
        var back = Subsection(page, "### The way back");

        Assert.Contains(LeaveIt, Flat(back), StringComparison.Ordinal);

        // Deleting and archiving are named once, as the person's choice, and nowhere else as something to do.
        var act = Regex.Match(Flat(back).Replace(LeaveIt, string.Empty, StringComparison.Ordinal), @"\b(?:delet|archiv)\w*", RegexOptions.IgnoreCase);
        Assert.False(act.Success, $"The way back names '{act.Value}' outside the sentence that leaves the provider's campaign where it is.");
        var commands = FencedLines(back);
        Assert.True(
            commands.Count == 2
                && commands[0].Contains("--operation enrollment.stop ", StringComparison.Ordinal)
                && commands[1] == "jason campaign pause cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
            "The way back prints commands other than the stop and then the pause of Jason's campaign:\n" + string.Join('\n', commands));
        Assert.DoesNotContain("Yours to do", back, StringComparison.Ordinal);

        var trial = Regex.Match(page, @"\btrial\b", RegexOptions.IgnoreCase);
        Assert.False(trial.Success, $"docs/golden-path.md still says '{trial.Value}' at offset {trial.Index}.");
    }

    /// <summary>
    /// The way back ends by pausing Jason's campaign. The pause is Jason's own, undone by a start, and reaches nothing
    /// outside Jason, so nobody is asked for it. It comes once the stop's work item has finished — work waits in a paused
    /// campaign, the stop's included — and it stands when the person said no to the stop as well, which leaves them in
    /// the provider's campaign, never started and sending nothing; the introduction says so. Paused, Jason stops reading
    /// the provider's campaign, so nothing the person later does with that campaign makes a read of Jason's fail.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_way_back_ends_by_pausing_Jason_s_campaign_once_the_stop_has_finished()
    {
        var back = Subsection(Page("docs", "golden-path.md"), "### The way back");
        var blocks = back.Split("\n\n");
        var stop = Array.FindIndex(blocks, block => block.Contains("--operation enrollment.stop ", StringComparison.Ordinal));
        var pause = Array.FindIndex(blocks, block => block.Contains("\njason campaign pause cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD\n", StringComparison.Ordinal));

        Assert.True(stop > 0 && pause > stop, $"The way back pauses Jason's campaign in its block {pause} and stops the enrolment in its block {stop}.");
        Assert.True(
            Flat(blocks[pause - 1]) == "Last, once the stop's work item has finished — or at once, if you said no and the stop was never made: you then stay in the provider's campaign, which was never started and sends nothing — pause Jason's campaign:",
            $"The way back introduces the pause otherwise: {blocks[pause - 1]}");
        Assert.Contains(
            "With Jason's campaign paused, Jason stops reading the provider's campaign, and nothing at the provider changes: the pause is Jason's own, `jason campaign start` undoes it, and step 8's chronicle is kept. It waits for the stop to finish because work in a paused campaign waits too, the stop's included; and whatever you later do with the provider's campaign, no read of Jason's fails over it.",
            Flat(back),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The way back asks the person once, for the stop, which takes them out of the provider's campaign. The pause after
    /// it is Jason's own and reaches nothing outside Jason, so it asks nobody, in its own line or in a paragraph of its own.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_way_back_asks_first_only_for_the_stop()
    {
        var blocks = Subsection(Page("docs", "golden-path.md"), "### The way back").Split("\n\n");
        var asked = blocks.Select((block, index) => (block, index)).Where(row => row.block.Contains("Ask first", StringComparison.Ordinal)).ToList();

        Assert.True(
            asked.Count == 1 && blocks[asked[0].index + 1].Contains("--operation enrollment.stop ", StringComparison.Ordinal),
            "The way back asks first here, and only the paragraph before the stop may:\n" + string.Join("\n---\n", asked.Select(row => row.block)));
    }

    /// <summary>
    /// The page's prose wraps at its width, 120 characters, as the rest of the repository's pages do; a command in a fence
    /// is typed whole and keeps its length.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_wiring_check_s_prose_wraps_at_the_page_s_width()
    {
        var lines = Page("docs", "golden-path.md").Split('\n');
        var fenced = false;
        var wide = new List<string>();
        for (var index = 0; index < lines.Length; index++)
        {
            if (FenceLine().IsMatch(lines[index]))
            {
                fenced = !fenced;
                continue;
            }

            if (!fenced && lines[index].Length > 120)
            {
                wide.Add($"line {index + 1}, {lines[index].Length} characters");
            }
        }

        Assert.True(wide.Count == 0, "docs/golden-path.md has prose wider than 120 characters: " + string.Join("; ", wide));
    }

    /// <summary>
    /// A wiring check that stops — at a read that said no, at a refusal — names what comes next, and the end of the run
    /// gives the person the way back: the two commands, the stop and the pause after it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_names_the_next_step_when_it_stops() =>
        Assert.Contains(
            "When you stop, name the next step. At the end, give the person the way back in two lines: the stop, and the pause after it.",
            Flat(GoldenAgent()),
            StringComparison.Ordinal);

    /// <summary>
    /// What working around a refusal is, is said once, on the install page. The golden path refers to it and says nothing
    /// of its own about it, so the two pages cannot come to say different things.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_refers_a_refusal_to_the_install_page_s_rule()
    {
        var page = Flat(Page("docs", "golden-path.md"));

        Assert.Contains(
            "A refusal by your harness, by npm or by the provider is reported once, as it stands, and never worked around, as [the install page](INSTALL.md) says.",
            Flat(GoldenAgent()),
            StringComparison.Ordinal);
        Assert.DoesNotContain("rewrapped", page, StringComparison.Ordinal);
        Assert.DoesNotContain("by another means", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// Before anything runs, an agent asks the person one question that names what the first run installs and from where —
    /// the Reply plugin from the release they run, the Reply CLI from npm's registry, and Node where it is missing — so the
    /// person's yes names every download.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_asks_one_question_naming_its_sources_first() =>
        Assert.Contains(
            "Before anything, ask the person one question in plain words: what you will install and from where — the Reply plugin from the release of Jason they run, the Reply CLI from npm's registry, and Node if it is missing;",
            Flat(GoldenAgent()),
            StringComparison.Ordinal);

    /// <summary>
    /// The public repository has a release, so a 404 from a one-liner no longer means there is none yet: it is a fault on
    /// the way to the release, reported as it is, and never a reason to build. Both pages that print the one-liners say
    /// so, and neither keeps the sentence from before the repository was public.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md")]
    [InlineData("docs/INSTALL.md")]
    public void No_page_says_a_404_means_no_release_yet(string page)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.DoesNotContain("no published release to install yet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing to install yet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("has no latest", text, StringComparison.Ordinal);
        Assert.Contains(
            "If either answers 404, the release could not be reached — through the address or on GitHub — and that is not a failure of your machine: report it as it stands rather than run the line again, and build nothing instead",
            text,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// An agent performs §2, then §4 to §6. §3 is for a build from the runtime's repository, and §7 takes the
    /// installation off again. And a package manager's own change to the PATH is part of what it was asked to do, as the
    /// one-liner's is when the person types it; only a PATH edit of its own is the person's to allow.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_agent_section_does_section_2_then_4_to_6()
    {
        var agent = Flat(Agent());

        Assert.Contains("Do §2, then §4 to §6, in order, and stop there.", agent, StringComparison.Ordinal);
        Assert.Contains("§3 is for a build from the runtime's repository, and §7 takes the installation off again.", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("§2 to §6", agent, StringComparison.Ordinal);
        Assert.Contains(
            "A package manager's own PATH change is part of the install you were asked for, and so is the one-liner's when the person types it; a PATH edit of your own, by hand (§2) or by the repair (§5), is marked **Ask first.**",
            agent,
            StringComparison.Ordinal);
        Assert.DoesNotContain("The one-liner's own PATH change is part of the install you were asked for", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// The optional checks `jason status` prints in its help, and the two pages that copy them by hand: the README's
    /// table and INSTALL's. A check added to one and not the others is a drift nobody held before.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md")]
    [InlineData("docs/INSTALL.md")]
    public async Task The_pages_list_the_optional_checks_status_prints_in_its_help(string page)
    {
        var output = new StringWriter();
        using (var dir = new TempPaths())
        {
            await CliApp.RunAsync(["status", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);
        }

        var help = Flat(output.ToString());
        var start = help.IndexOf("Optional — absent never fails:", StringComparison.Ordinal) + "Optional — absent never fails:".Length;
        var end = help.IndexOf("The path check", start, StringComparison.Ordinal);
        var printed = help[start..end].Split(" | ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        var rows = Page(page.Split('/'))
            .Split('\n')
            .SkipWhile(line => !line.StartsWith("| Required — a failure exits 1 | Optional — absent never fails |", StringComparison.Ordinal))
            .Skip(2)
            .TakeWhile(line => line.StartsWith('|'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries)[2].Replace("**", string.Empty, StringComparison.Ordinal))
            .Where(cell => cell.Length > 0)
            .ToList();

        Assert.Equal(printed, rows);
        Assert.Contains("notifications reach you", rows);
        Assert.Contains("every enabled profile names an agent host detected on this machine", rows);
    }

    /// <summary>
    /// The required check that the running runtime is the build this CLI is, in both pages' tables as the help lists it. A
    /// required check missing from the table an agent reads before it branches on <c>ready</c> is a <c>false</c> nobody
    /// told it could come.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/handbook.md")]
    [InlineData("docs/INSTALL.md")]
    public void The_pages_list_the_running_build_among_the_required_checks(string page)
    {
        var rows = Page(page.Split('/'))
            .Split('\n')
            .SkipWhile(line => !line.StartsWith("| Required — a failure exits 1 | Optional — absent never fails |", StringComparison.Ordinal))
            .Skip(2)
            .TakeWhile(line => line.StartsWith('|'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries)[1])
            .Where(cell => cell.Length > 0)
            .ToList();

        Assert.Contains("the running runtime is the build this CLI is", rows);
    }

    /// <summary>
    /// The install page's section on taking Jason off says what <c>jason uninstall</c> leaves to a package manager that
    /// installed it, and the command that takes that off.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_what_an_uninstall_leaves_to_a_package_manager()
    {
        var section = Flat(Section(Page("docs", "INSTALL.md"), "## 7. Take it off again"));

        Assert.Contains("Where Homebrew or winget installed Jason", section, StringComparison.Ordinal);
        Assert.Contains("`brew uninstall --formula jason`", section, StringComparison.Ordinal);
        Assert.Contains("Where Homebrew's cask placed Jason Desktop, `jason uninstall` takes off what Jason set up and leaves the application, its link and its state under `~/Library` to Homebrew: `brew uninstall --zap --cask jason` takes them off.", section, StringComparison.Ordinal);
        Assert.DoesNotContain("`brew uninstall jason`", section, StringComparison.Ordinal);
        Assert.Contains("`winget uninstall Reply.Jason`", section, StringComparison.Ordinal);
    }

    /// <summary>
    /// Where the install page says what the scripts do, it shows the two lines they print about where Jason will keep what
    /// it learns, word for word as the scripts' runs are held to them, for a made-up account's home on Windows, between what the
    /// scripts do and the table of where they put Jason.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_shows_the_lines_the_scripts_print_about_the_files()
    {
        var install = Section(Page("docs", "INSTALL.md"), "## 2. ");
        var does = install.IndexOf("**On macOS and Windows each script installs Jason Desktop**", StringComparison.Ordinal);
        var lines = install.IndexOf(
            "```text\n" + HarnessRootLines.Where(@"C:\Users\Marta\Jason") + "\n" + HarnessRootLines.DefaultProject + "\n```\n",
            StringComparison.Ordinal);
        var held = install.IndexOf("| Where it goes | Platform |", StringComparison.Ordinal);

        Assert.True(does >= 0 && lines > does && held > lines, $"§2 does not show, after what each script does and before where it puts Jason, the two lines the scripts print (at {does}, {lines}, {held}).");
    }

    /// <summary>
    /// And it says what the lines leave unsaid: where the folder is elsewhere and which one is in force, that the install
    /// makes none, what each level gets — the marker, the memory file and each file a host reads beside it — how a
    /// folder already there is taken and when it is not, that the setting before the first create is all it takes and a
    /// folder moved later is recorded again, and that <c>git</c> in it is the person's act, never Jason's.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("That folder, the harness root, is `Jason` in your home directory — `/home/marta/Jason` on Linux, `/Users/marta/Jason` on macOS — unless `Harness:Root` in `~/.jason/config/settings.json` names another;")]
    [InlineData("a script cannot know what the runtime makes of its settings, so it says \"by default\", and `jason status` names the root in force.")]
    [InlineData("The install makes no folder there. The runtime makes the root the first time a project or a campaign is created,")]
    [InlineData("each with the marker that makes it Jason's, `.jason/marker.json`, an empty `AGENTS.md` for your own words, and one line, `@AGENTS.md`, in each file a host reads in its place (`~/Jason/CLAUDE.md` at the root for Claude Code; the [host matrix](execution-profiles.md#12-the-hosts) lists them), so that it reads them too;")]
    [InlineData("a `Jason` folder already there is taken as the root then, its marker written and nothing it holds changed, unless it is marked as something else, which `jason status` reports.")]
    [InlineData("`Harness:Root` set before that first create is all it takes. A folder you move later is recorded again with `jason project link`, the root's once `Harness:Root` names where it is now.")]
    [InlineData("Jason never writes a word of those memory files, never runs `git` there and never writes a `.gitignore`.")]
    [InlineData("`git init` in the root is yours to run: it gives the folder a history, and lets Codex — which reads the `AGENTS.md` files from the top of a repository down to the folder it starts in — read the root's and the project's with a campaign's.")]
    public void The_install_page_says_where_the_root_is_that_install_makes_none_and_that_git_is_the_person_s(string sentence) =>
        Assert.Contains(sentence, Flat(Section(Page("docs", "INSTALL.md"), "## 2. ")), StringComparison.Ordinal);

    /// <summary>
    /// The install page's section on taking Jason off names the harness root among what is never touched, the purge
    /// included, and among the data directories the purge refuses.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_an_uninstall_never_touches_the_harness_root()
    {
        var section = Flat(Section(Page("docs", "INSTALL.md"), "## 7. Take it off again"));

        Assert.Contains(
            "and none of the notifications already in the notification center. Nor is anything under the harness root (§2) — your memory files and every project's and campaign's folder — whatever `--purge-data` says.",
            section,
            StringComparison.Ordinal);
        Assert.Contains(
            "or a folder of the harness root, one inside it, or one holding such a folder directly in it or anywhere in a folder the purge would delete, known by its `.jason/marker.json`, or holding a folder there that cannot be looked into, which a stray `JASON_DATA_DIR` can name — is refused before anything is removed.",
            section,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The install page's section on taking Jason off says that a link in the data directory goes as itself and that what
    /// it points to is never touched, as the verb's help says it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_install_page_says_a_link_in_the_data_directory_goes_as_itself() =>
        Assert.Contains(
            "A link in the data directory, a symbolic link or a junction, is removed as itself, and what it points to is never touched.",
            Flat(Section(Page("docs", "INSTALL.md"), "## 7. Take it off again")),
            StringComparison.Ordinal);

    /// <summary>And so does the README's account of taking it off.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_readme_says_an_uninstall_never_touches_the_folder_of_the_person_s_files() =>
        Assert.Contains(
            "The folder Jason keeps what it learns about your business in — `~/Jason` unless `Harness:Root` names another — is never touched, `--purge-data` included: it is yours.",
            Flat(Page("docs", "handbook.md")),
            StringComparison.Ordinal);

    /// <summary>
    /// The four names the pages give for what an installation reports about its plugins are the names the code writes:
    /// <c>jason status</c> names the one check, <c>jason update check</c> the three fields of its answer. A name the code
    /// does not write is a name no agent will find in an answer.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("plugin_availability")]
    [InlineData("plugin_grants")]
    [InlineData("plugin_updates")]
    [InlineData("install_first")]
    [InlineData("upgrade_command")]
    public async Task The_code_writes_the_names_the_pages_give_for_what_is_reported_about_plugins(string name)
    {
        using var dir = new TempPaths();
        StatusCommandTests.Running(dir);
        var output = new StringWriter();
        await CliApp.RunAsync(["status"], StatusCommandTests.Machine(dir, output), TestContext.Current.CancellationToken);
        var written = StatusCommandTests.Read(output).Checks.Select(check => check.Name)
            .Concat(JsonNode.Parse(JsonSerializer.Serialize(
                new UpdateCheckResponse("0.1.0", "0.2.0", true, DateTimeOffset.UnixEpoch, null, "jason update apply", null, null),
                JasonJson.Options))!.AsObject().Select(field => field.Key))
            .ToList();

        Assert.Contains(name, written);
    }

    /// <summary>
    /// And the pages that say them say them as written. The install page names the check and the fields that send an
    /// installation below the floor through the release that reaches it; the operating skill names all four, since it is
    /// the page that reads the answers out; the troubleshooting skill names the check an unavailable plugin is read from.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/INSTALL.md", "plugin_availability")]
    [InlineData("docs/INSTALL.md", "plugin_grants")]
    [InlineData("docs/INSTALL.md", "install_first")]
    [InlineData("docs/INSTALL.md", "upgrade_command")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "plugin_availability")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "plugin_grants")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "plugin_updates")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "install_first")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "upgrade_command")]
    [InlineData("skills/runtime/troubleshooting-jason/SKILL.md", "plugin_availability")]
    public void The_pages_name_what_is_reported_about_plugins_as_the_code_writes_it(string page, string name) =>
        Assert.Contains($"`{name}`", Page(page.Split('/')), StringComparison.Ordinal);

    /// <summary>
    /// The pages that say what an unavailable plugin stops say that a journal kind granted to it waits, for the other plugins
    /// granted it too, as the check does and as the plugin guide says; none says that nothing else stops.
    /// </summary>
    [Theory]
    [InlineData("docs/INSTALL.md")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md")]
    [InlineData("skills/runtime/troubleshooting-jason/SKILL.md")]
    public void The_pages_say_that_a_kind_granted_to_an_unavailable_plugin_waits(string page)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains("waits at the line it reached, and every other plugin granted that kind waits with it", text, StringComparison.Ordinal);
        Assert.DoesNotContain("a notification plugin delivers nothing; nothing else stops", text, StringComparison.Ordinal);
        Assert.Contains("its kind waits at the line it reached", Flat(Page("docs", "plugins.md")), StringComparison.Ordinal);
    }

    /// <summary>
    /// The install page says of a subscriber that lacks a grant what the plugin guide says of a handler that fails: the
    /// handlers after it are handed the line all the same, and a rewind hands it again. No page that tells of a failed line
    /// says that it is kept from the others.
    /// </summary>
    [Fact]
    public void The_pages_say_that_a_line_a_subscriber_failed_goes_on_to_the_others()
    {
        var text = Flat(Page("docs", "INSTALL.md"));

        Assert.Contains("runs without what it is not granted, and nothing else stops. Where one that is granted a journal kind fails on a line for want of a grant, the line goes on to the kind's other subscribers", text, StringComparison.Ordinal);
        Assert.Contains("`jason subscription rewind` hands the kind's lines again, to every subscriber of the kind", text, StringComparison.Ordinal);
        Assert.Contains("keeps the line from nobody: the handlers after it are handed the line", Flat(Page("docs", "plugins.md")), StringComparison.Ordinal);
        Assert.Contains("A handler that had failed for good is passed over", Flat(Page("docs", "plugins.md")), StringComparison.Ordinal);
        Assert.Contains("though not to a handler that had failed for good", Flat(Page("docs", "contracts", "subscriptions", "subscription.handle.md")), StringComparison.Ordinal);
        Assert.Contains("keeps the line from nobody: the handlers after it are handed it", Flat(Page("docs", "contracts", "subscriptions", "subscription.handle.md")), StringComparison.Ordinal);
        Assert.Contains("The plugins after it are handed the line all the same", Flat(Page("skills", "runtime", "troubleshooting-jason", "SKILL.md")), StringComparison.Ordinal);
        foreach (var plugin in new[] { "hubspot", "pipedrive", "journal-forwarder", "attio", "notion", "salesforce" })
        {
            var readme = Flat(Page("plugins", plugin, "README.md"));
            Assert.DoesNotContain("ends the chain", readme, StringComparison.Ordinal);
            Assert.DoesNotContain("withheld from", readme, StringComparison.Ordinal);
            Assert.DoesNotContain("withholds that line", readme, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The golden path says the check names a plugin's problem codes, as the check does and as the install page says: the
    /// text of a problem is a sentence about this machine, and the check never quotes it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_golden_path_says_the_check_names_problem_codes()
    {
        var text = Flat(Page("docs", "golden-path.md"));

        Assert.Contains("unavailable, with its problem codes, in its `plugin_availability` check.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("with its problems, in its `plugin_availability` check", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// An installation below the newest release's floor is told the version to install first. Its own
    /// <c>jason update check</c> names that version as <c>install_first</c> and its apply as <c>upgrade_command</c>; the
    /// pages once said the check still named a plain <c>jason update apply</c>, which sent the reader into the refusal.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/INSTALL.md")]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md")]
    public void The_pages_say_the_check_names_the_version_to_install_first_below_the_floor(string page)
    {
        var text = Flat(Page(page.Split('/')));

        Assert.Contains(
            "Its own `jason update check` names 0.19.0 as `install_first` and its apply as `upgrade_command`, and a plain `jason update apply` refuses with `update_not_directly_applicable`, naming 0.19.0.",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("still names `jason update apply`", text, StringComparison.Ordinal);
    }

    /// <summary>The digest of the README's prompt.</summary>
    private const string PromptDigest = "sha256:3917c3d51e278193ce6aad7e1ce0e889313821e51215cf85cf7e0df1ceeae8a1";

    /// <summary>The digest of the install page's section for an agent, as <see cref="Agent"/> reads it.</summary>
    private const string AgentSectionDigest = "sha256:6b39dfe3d81ab7c7dda4e6b719329561067231e023996eeff67c058e414ed6ac";

    /// <summary>The digest of the golden path's section for an agent, as <see cref="GoldenAgent"/> reads it.</summary>
    private const string GoldenAgentSectionDigest = "sha256:ceb6ff1ad6c0344f89171f57246378cd70dc0ad395bb415aad7a8b0ec43421e4";

    /// <summary>
    /// The text between the line that opens a fence and the next line that is exactly three backticks, each line
    /// ending in a newline.
    /// </summary>
    private static string Fenced(string page, string opener)
    {
        var open = page.IndexOf(opener, StringComparison.Ordinal);
        Assert.True(open >= 0, $"the page has no fence opening with '{opener}'.");

        var start = page.IndexOf('\n', open) + 1;
        var close = page.IndexOf("\n```\n", start - 1, StringComparison.Ordinal);
        Assert.True(close >= start, "the fence is never closed.");
        return page[start..(close + 1)];
    }

    /// <summary>A page with every run of white space made one space, so a sentence is found however it is wrapped.</summary>
    /// <summary>
    /// The pages say what an application opened from its disk image does, as the code does it: <c>jason install</c> refuses
    /// with <c>install_vanishing_place</c> before anything is stopped, written or retired, and the desktop records a set-up
    /// by its place as well as its version. INSTALL.md said such an install set the machine up as the script does.
    /// </summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/INSTALL.md", "Opened from its disk image, or where it was downloaded, which macOS runs from a temporary place of its own, it sets nothing up: nothing is placed, retired or stopped, and its Command Line item says to move Jason first.")]
    [InlineData("docs/desktop.md", "opened from the disk image itself, it sets nothing up and says to move it first.")]
    [InlineData("docs/desktop.md", "`jason install` refuses there (`install_vanishing_place`) before it stops, writes or retires anything")]
    [InlineData("docs/desktop.md", "From such a place the set-up is not run: nothing is placed, retired or stopped by it, no finishing step runs, a start that is owed is not paid and nothing is recorded, so each start from there asks again")]
    [InlineData("docs/desktop.md", "the place it ran from (the `jason` the application carries)")]
    [InlineData("docs/release-and-update.md", "is refused with `install_vanishing_place` before anything is stopped, written or retired, and before the update's lock is read or taken")]
    [InlineData("desktop/README.md", "`ran_from`, the carried `jason` it ran from")]
    public void The_pages_say_an_application_opened_from_its_disk_image_sets_nothing_up(string page, string said)
    {
        Assert.Contains(said, Flat(Page(page.Split('/'))), StringComparison.Ordinal);
        Assert.DoesNotContain("Installed by hand from one of them, it sets the machine up as the script does (§2): the application's first start", Flat(Page("docs", "INSTALL.md")), StringComparison.Ordinal);
        // The window's own Live start still brings a runtime up from such a place: the page claims only what the set-up does.
        Assert.DoesNotContain("no runtime started", Flat(Page("docs", "desktop.md")), StringComparison.Ordinal);
        Assert.Equal("install_vanishing_place", CliErrors.InstallVanishingPlace);

        using var paths = new TempPaths();
        var help = Flat(Jason.Cli.Installation.InstallCommand.Build(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths)).Description ?? string.Empty);
        Assert.Contains("it refuses with install_vanishing_place before anything is stopped, written or retired", help, StringComparison.Ordinal);
    }

    private static string Flat(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    /// <summary>A page with the marks of a quoted block taken off, so a sentence quoted across lines reads as one.</summary>
    private static string Unquoted(string text) => System.Text.RegularExpressions.Regex.Replace(text, "(?m)^> ?", "");

    /// <summary>The README's paste-in prompt: the fenced block that opens with its first words.</summary>
    private static string Prompt()
    {
        var readme = Page("README.md");
        var open = readme.IndexOf("```text\nInstall Jason by following", StringComparison.Ordinal);
        Assert.True(open >= 0, "the README no longer has the prompt as a fenced block.");

        var close = readme.IndexOf("```", open + 7, StringComparison.Ordinal);
        Assert.True(close > open, "the README's prompt is never closed.");
        return readme[open..close];
    }

    /// <summary>The install page's section for an agent that installs Jason: from its heading to the next heading.</summary>
    private static string Agent()
    {
        const string Heading = "\n### If an agent installs it\n";
        var install = Page("docs", "INSTALL.md");
        var heading = install.IndexOf(Heading, StringComparison.Ordinal);
        Assert.True(heading >= 0, "docs/INSTALL.md has no section for an agent that installs it.");

        var next = NextHeading().Match(install, heading + Heading.Length);
        return install[heading..(next.Success ? next.Index : install.Length)];
    }

    /// <summary>The section of a page that opens with a line starting <paramref name="heading"/>, up to the next of its rank.</summary>
    private static string Section(string page, string heading)
    {
        var start = page.IndexOf("\n" + heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"the page has no section opening with '{heading.Trim()}'.");

        var end = page.IndexOf("\n" + heading[..(heading.IndexOf(' ') + 1)], start + 1, StringComparison.Ordinal);
        return page[(start + 1)..(end > start ? end : page.Length)];
    }

    /// <summary>The golden path's section for an agent that runs it: from its heading to the next heading.</summary>
    private static string GoldenAgent()
    {
        const string Heading = "\n### If an agent runs it\n";
        var page = Page("docs", "golden-path.md");
        var heading = page.IndexOf(Heading, StringComparison.Ordinal);
        Assert.True(heading >= 0, "docs/golden-path.md has no section for an agent that runs it.");

        var next = NextHeading().Match(page, heading + Heading.Length);
        return page[heading..(next.Success ? next.Index : page.Length)];
    }

    /// <summary>The lines of fenced code in a page, without their fences.</summary>
    private static List<string> FencedLines(string page)
    {
        var lines = new List<string>();
        var fenced = false;
        foreach (var line in page.Split('\n'))
        {
            if (FenceLine().IsMatch(line))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>The part of a section under a heading of its own: from that heading to the next heading of any rank.</summary>
    private static string Subsection(string section, string heading)
    {
        var start = section.IndexOf("\n" + heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"the section has no subsection headed '{heading}'.");

        var next = NextHeading().Match(section, start + heading.Length + 2);
        return section[(start + 1)..(next.Success ? next.Index : section.Length)];
    }

    /// <summary>A page's lines with every line of fenced code, its fences included, made empty.</summary>
    private static string[] OutsideFences(string page)
    {
        var lines = page.Split('\n');
        var fenced = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var fence = FenceLine().IsMatch(lines[index]);
            if (fenced || fence)
            {
                lines[index] = string.Empty;
            }

            if (fence)
            {
                fenced = !fenced;
            }
        }

        return lines;
    }

    [GeneratedRegex("ask first", RegexOptions.IgnoreCase)]
    private static partial Regex AskFirst();

    [GeneratedRegex(@"^ {0,3}(?:```|~~~)")]
    private static partial Regex FenceLine();

    [GeneratedRegex(@"(?m)^#{1,6} ")]
    private static partial Regex NextHeading();

    /// <summary>An HTML tag that opens, closes or comments, on one line: not an autolink such as <c>&lt;https://…&gt;</c>.</summary>
    [GeneratedRegex(@"<(?:[A-Za-z][A-Za-z0-9-]*(?=[\s/>]|$)|/[A-Za-z]|!--)")]
    private static partial Regex HtmlTag();

    /// <summary>A shields.io badge whose alt text holds no bracket, so it cannot sit inside another image's alt text.</summary>
    [GeneratedRegex(@"!\[[^\][]*\]\(https://img\.shields\.io/[^)\s]*\)")]
    private static partial Regex ShieldsBadge();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakTag();

    /// <summary>A tag that draws a picture, read to its end across quoted values that hold a <c>&gt;</c>.</summary>
    [GeneratedRegex(@"<(?:img|image|source|video)(?=[\s/>])(?:""[^""]*""|'[^']*'|[^'"">])*>", RegexOptions.IgnoreCase)]
    private static partial Regex PictureTag();

    [GeneratedRegex(@"(?<![\w-])(?<name>srcset|src|poster)\s*=\s*(?:""(?<address>[^""]*)""|'(?<address>[^']*)'|(?<address>[^\s>""']+))", RegexOptions.IgnoreCase)]
    private static partial Regex SourceAttribute();

    /// <summary>The address of each candidate of a <c>srcset</c>: its first token, which may itself hold a comma.</summary>
    [GeneratedRegex(@"(?:^|,)\s*(?<address>[^\s,](?:\S*[^\s,])?)")]
    private static partial Regex SrcsetCandidate();

    /// <summary>An address of this repository's own files, on GitHub or its raw host, after the ref.</summary>
    [GeneratedRegex(@"^https://(?:github\.com/reply-team/jason-ai/(?:raw|blob)|raw\.githubusercontent\.com/reply-team/jason-ai)/[^/]+/(?<path>[^?#]+)")]
    private static partial Regex OwnAddress();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:")]
    private static partial Regex Scheme();

    /// <summary>A pinned install's version: in a release's address, after the option that names it, or in the sentence that says so.</summary>
    [GeneratedRegex(@"releases/download/v(?<version>[0-9]+\.[0-9]+\.[0-9]+)/|(?:--version|-Version) (?<version>[0-9]+\.[0-9]+\.[0-9]+)|These install (?<version>[0-9]+\.[0-9]+\.[0-9]+) with (?<version>[0-9]+\.[0-9]+\.[0-9]+)'s own script")]
    private static partial Regex PinnedVersion();

    /// <summary>
    /// The browser UI says what an approval would do in plain words: one line per value of an operation's
    /// <c>reach</c>, <c>reversibility</c> and <c>cost</c>, and, where an operation's contract makes one of them depend on
    /// the moment, one sentence of its own, keyed in <c>ui/src/locale/en.ts</c> by operation and property. That sentence
    /// is a person's reading of the contract's detail, so the two are held together: these are the conditional
    /// properties the sentences were written from, the contract's detail word for word. When this list has to change,
    /// read the sentence for that operation and property (<c>approval.fact.&lt;operation&gt;.&lt;property&gt;</c>)
    /// against the new detail first, then move the pin.
    /// </summary>
    private static readonly (string Operation, string Property, string Detail)[] FactSentencesReadFrom =
    [
        ("campaign.activate", "reach", "`act`, with magnitude equal to the enrolled population; `control` only where the campaign holds no enrolments, and even then it arms the campaign so the next enrolment sends immediately."),
        ("campaign.enroll", "cost", "none while the campaign is not live; metered once it is."),
        ("campaign.enroll", "reach", "bookkeeping while the campaign is not live, `act` the moment it is; resolved by the preview, never assumed."),
        ("campaign.enroll", "reversibility", "compensatable until the first touch goes, irreversible after."),
        ("contact.delete", "reversibility", "compensatable inside the account's restore window; irreversible after it."),
        ("conversation.reply", "cost", "metered against the message allowance on channels that meter sending; `none` on channels that do not."),
        ("message.send", "cost", "metered against the message allowance on channels that meter sending; `none` on channels that do not."),
    ];

    private static readonly string[] FactProperties = ["reach", "reversibility", "cost"];

    /// <summary>A changed or a new conditional detail is red until its plain sentence is read again.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Every_conditional_detail_is_the_one_its_plain_sentence_was_written_from()
    {
        var found = FactConditionals()
            .OrderBy(each => each.Operation, StringComparer.Ordinal)
            .ThenBy(each => each.Property, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(FactSentencesReadFrom, found);
    }

    /// <summary>Every conditional property has its sentence in the UI's words, and no sentence outlives its property.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Every_conditional_property_has_its_plain_sentence_and_every_sentence_its_property()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in FactKey().Matches(Page("ui", "src", "locale", "en.ts")))
        {
            var rest = match.Groups["rest"].Value;
            var last = rest.LastIndexOf('.');
            if (last > 0 && rest.IndexOf('.', StringComparison.Ordinal) != last && FactProperties.Contains(rest[(last + 1)..]))
            {
                keys.Add(rest);
            }
        }

        var wanted = FactConditionals().Select(each => $"{each.Operation}.{each.Property}").ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(wanted);
        Assert.Empty(wanted.Except(keys, StringComparer.Ordinal));
        Assert.Empty(keys.Except(wanted, StringComparer.Ordinal));
    }

    /// <summary>Every value an operation document gives these properties has its plain line in the UI's words.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Every_value_of_reach_reversibility_and_cost_has_its_plain_line()
    {
        var locale = Page("ui", "src", "locale", "en.ts");
        var values = OperationDocuments()
            .SelectMany(document => FactProperties.Select(property => (Property: property, Value: document[property] is JsonObject block ? (string)block["value"]! : (string)document[property]!)))
            .Distinct()
            .ToArray();

        Assert.NotEmpty(values);
        Assert.All(values, each => Assert.Contains($"'approval.fact.{each.Property}.{each.Value}':", locale, StringComparison.Ordinal));
    }

    private static IEnumerable<(string Operation, string Property, string Detail)> FactConditionals() =>
        from document in OperationDocuments()
        from property in FactProperties
        where document[property] is JsonObject block && block["conditional"]?.GetValue<bool>() == true
        select ((string)document["id"]!, property, (string)document[property]!["detail"]!);

    private static IEnumerable<JsonObject> OperationDocuments() =>
        Directory.GetFiles(Path.Combine(Root(), "docs", "contracts", "operations"), "*.json")
            .Order(StringComparer.Ordinal)
            .Select(file => JsonNode.Parse(File.ReadAllText(file))!.AsObject());

    /// <summary>A key of the UI's approval facts, after its prefix.</summary>
    [GeneratedRegex(@"'approval\.fact\.(?<rest>[a-z_.]+)':")]
    private static partial Regex FactKey();

    private static string Page(params string[] path) =>
        File.ReadAllText(Path.Combine([Root(), .. path])).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The repository's root: the nearest directory above the test assembly that holds <c>global.json</c>.</summary>
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
