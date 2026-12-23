using System.CommandLine;
using System.Reflection;
using Jason.Cli;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Contracts.Harness;
using Jason.Contracts.Hosts;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests;

/// <summary>
/// The desktop's chat drives an agent host that may run <c>jason</c>, fenced by two files. In
/// <c>desktop/chat-deny-list.txt</c>, the listed commands are refused in Plan only by the host's tool fence and by the
/// desktop, and a command naming a listed operation is refused by the desktop; in the other modes the turn's mode decides
/// each (<c>modeFence</c>). <c>desktop/chat-allow-list.txt</c> names the verbs the
/// host runs without asking, and any other jason command goes to the person's card. The deny list is held here to the
/// CLI's own tables and to the Runtime API's names, and the allow list is written here from the CLI's command tree, so a
/// verb that becomes a person's own word, a new verb, or a line taken out of either file is red in this class before an
/// agent can run it.
/// </summary>
public class DesktopDenyListTests
{
    /// <summary>
    /// The verbs that ask the runtime nothing, or only to stop and start (<c>DefaultActorTests.NotRun</c>), which the chat's
    /// agent keeps: reads of this installation that change nothing, and the two reads of the plugin catalog, which in a chat
    /// read only the address the CLI was built with. <c>plugin submit</c> is not among them: it opens a page in the person's
    /// browser, which a turn that only reads and proposes does not do, so the deny list takes it as it takes <c>ui</c> and
    /// <c>session</c>. The reads under <c>runtime</c> and <c>update</c> are not among them either: the deny list takes
    /// those nouns away whole.
    /// </summary>
    private static readonly string[] ReadsTheAgentKeeps = ["status", "logs", "doctor", "plugin search", "plugin info"];

    /// <summary>
    /// The verbs the chat refuses beyond the CLI's table of verbs that take no default actor: adding a role, whose entry
    /// command the dispatcher starts when work names the role, linking a project's folder, which then becomes a working
    /// folder of every chat on the project's campaigns, starting a campaign or resuming one, which is what lets its queued
    /// work run, and archiving one, which no verb undoes: it cancels its open work but a search's stop, with each item's
    /// approval whether still asked or already given, stops its running attempts once the archive is committed, and
    /// cancels its pending questions; asking a campaign's manager for a review; and sending feedback on Jason, which goes
    /// to the team that makes it under the person's own account.
    /// </summary>
    private static readonly string[] TheChatsOwnWord = ["role add", "project link", "campaign start", "campaign archive", "campaign review", "feedback send"];

    /// <summary>
    /// The verbs the deny list leaves to the agent that still go to a person's card at every use: <c>doctor</c> writes its
    /// bundle to any path it is given.
    /// </summary>
    private static readonly string[] AskedEachTime = ["doctor"];

    private const string UpdateVariable = "JASON_UPDATE_FIXTURES";

    private const string AllowListHeader =
        "# The jason commands the desktop's chat runs without asking, one per line: every verb of the CLI that the deny list\n" +
        "# does not cover, but doctor, which writes its bundle to any path and so goes to the person's card at every use.\n" +
        "#\n" +
        "# Written from the CLI's command tree and chat-deny-list.txt by DesktopDenyListTests; a verb added to the CLI is red\n" +
        "# there until JASON_UPDATE_FIXTURES=1 writes this file again. Do not edit it by hand.\n";

    /// <summary>
    /// The allow list is the CLI's verbs, every leaf of its command tree, less what the deny list covers and less the verbs
    /// asked each time: the host lets the agent run these and only these, so a new verb is red here until the file is
    /// written again, and the deny list's word decides whether it is on it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_allow_list_is_every_verb_of_the_cli_the_deny_list_does_not_cover()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var denied = DenyList();

        var allowed = Verbs(root, [])
            .Where(verb => !denied.Any(entry => Covers(entry, verb)) && !AskedEachTime.Contains(verb))
            .Order(StringComparer.Ordinal);
        var text = AllowListHeader + string.Concat(allowed.Select(verb => verb + "\n"));

        var file = Path.Combine(RepositoryRoot(), "desktop", "chat-allow-list.txt");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            File.WriteAllText(file, text);
            return;
        }

        Assert.True(File.Exists(file), $"desktop/chat-allow-list.txt is not there. Rerun this test with {UpdateVariable}=1 and commit the file.");
        Assert.Equal(text, File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>
    /// The allow list's verbs that change nothing: a chat in Plan only runs these and no other jason command. Each verb of
    /// the allow list is declared here or in <see cref="ChangesTheAgentMakes"/>, never both, so a verb added to the CLI is
    /// red until someone says which it is.
    /// </summary>
    private static readonly string[] ReadsOfThePlan =
    [
        "approval get", "approval list", "approval list-standing", "audience availability", "audience filter-values",
        "audience preview", "block get", "block list", "campaign activity", "campaign activity-by-period", "campaign audience",
        "campaign get", "campaign list", "campaign list-contacts", "campaign summary", "contact get", "contact list",
        "contact thread", "contact threads", "decision get", "decision list", "events sources", "journal kinds", "journal list",
        "launches list",
        "logs", "operation describe", "plugin info", "plugin list", "plugin search", "plugin validate", "preference list", "project get", "project list", "reply count", "report get",
        "report list", "role list", "rolenote get", "rolenote list", "route list", "route resolve", "sender list", "status",
        "subscription list", "subscription runs", "suppression list", "workitem count", "workitem get", "workitem list",
        "workitem wait",
    ];

    /// <summary>The allow list's verbs that change something: a chat in Plan only never runs them.</summary>
    private static readonly string[] ChangesTheAgentMakes =
    [
        "campaign add-contacts", "campaign continue-contacts", "campaign create", "campaign finish-contacts", "campaign pause",
        "campaign remove-contacts",
        "campaign update", "campaign update-context", "contact archive", "contact create", "contact update",
        "decision raise", "events backfill", "events signal", "feedback preview", "journal append", "project create", "project update",
        "reply record", "rolenote set", "suppression add", "workitem cancel", "workitem complete", "workitem create",
        "workitem heartbeat", "workitem set-result", "workitem update",
    ];

    private const string PlanListHeader =
        "# The jason commands the desktop's chat runs in Plan only, one per line: the verbs of chat-allow-list.txt that change\n" +
        "# nothing. In Plan only every other jason command is refused.\n" +
        "#\n" +
        "# Written from chat-allow-list.txt by DesktopDenyListTests, where each verb of the allow list is declared a read or a\n" +
        "# change; a verb added to the CLI is red there until it is declared and JASON_UPDATE_FIXTURES=1 writes this file\n" +
        "# again. Do not edit it by hand.\n";

    /// <summary>
    /// Every verb of the allow list is declared a read or a change, exactly once, and every declared verb is on the allow
    /// list; the plan list is the reads, in the allow list's order.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_plan_list_is_the_allow_list_s_verbs_declared_reads()
    {
        var allowed = AllowList();
        var reads = ReadsOfThePlan.ToHashSet(StringComparer.Ordinal);
        var changes = ChangesTheAgentMakes.ToHashSet(StringComparer.Ordinal);

        Assert.Empty(reads.Intersect(changes).ToList());
        Assert.Empty(allowed.Where(verb => !reads.Contains(verb) && !changes.Contains(verb)).ToList());
        Assert.Empty(reads.Concat(changes).Where(verb => !allowed.Contains(verb)).ToList());

        var text = PlanListHeader + string.Concat(allowed.Where(reads.Contains).Select(verb => verb + "\n"));
        var file = Path.Combine(RepositoryRoot(), "desktop", "chat-plan-list.txt");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            File.WriteAllText(file, text);
            return;
        }

        Assert.True(File.Exists(file), $"desktop/chat-plan-list.txt is not there. Rerun this test with {UpdateVariable}=1 and commit the file.");
        Assert.Equal(text, File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>
    /// No verb of the plan list takes a request on standard input: none has an option that <see cref="RequestFile"/>
    /// reads, the one reader of a request's file or of standard input. A redirect into a verb a Plan only turn runs is
    /// then neither stored nor printed back, which is why the desktop's hook, which refuses the installation's settings
    /// file and run file in every other mode, does not ride a Plan only turn.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void No_verb_of_the_plan_list_takes_a_request_on_standard_input()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var planned = File.ReadAllLines(Path.Combine(RepositoryRoot(), "desktop", "chat-plan-list.txt"))
            .Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();

        Assert.NotEmpty(planned);
        Assert.Empty(planned.Where(verb => LeafOf(root, verb).Options.Any(option => option is RequestFileOption)).ToList());
    }

    /// <summary>
    /// The verbs the desktop names as reading a request's content from a file or from standard input
    /// (<c>requestFileVerbs</c> in <c>desktop/src/chat-deny.ts</c>) are exactly the verbs of the CLI's command tree with an
    /// option <see cref="RequestFile"/> reads. Below the floor of Full access no hook rides an Ask first or Auto-edit turn,
    /// and the desktop gives the host no allow rule for a form of one of these verbs, so a redirect into it reaches the
    /// permission tool: a verb that gains such an option is red here until the desktop names it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_desktop_names_every_verb_that_reads_a_request_s_file()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var expected = Verbs(root, []).Where(verb => LeafOf(root, verb).Options.Any(option => option is RequestFileOption)).Order(StringComparer.Ordinal).ToList();

        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-deny.ts"));
        var declaration = Regex.Match(source, @"^export const requestFileVerbs: readonly string\[\] = \[(?<body>[^\]]*)\];", RegexOptions.Multiline);
        Assert.True(declaration.Success, "desktop/src/chat-deny.ts declares no requestFileVerbs.");
        var declared = Regex.Matches(declaration.Groups["body"].Value, "'(?<verb>[^']*)'").Select(match => match.Groups["verb"].Value).Order(StringComparer.Ordinal).ToList();

        Assert.NotEmpty(expected);
        Assert.Equal(expected, declared);
    }

    /// <summary>
    /// The CLI's command tree as the desktop holds it (<c>cliCommandTree</c> in <c>desktop/src/chat-deny.ts</c>): every verb
    /// of the tree but a hidden one, each by its words after <c>jason</c>. Where the hook rides an Ask first or Auto-edit
    /// turn, a jason whose words do not begin with one of them, or with a noun's help, is a card, so a word before the noun
    /// that the parser takes (below) and a mode of the executable that is no verb never run unasked there. A verb added to
    /// the CLI is red here until the desktop names it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_desktop_holds_the_cli_s_command_tree()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var expected = Verbs(root, []).Order(StringComparer.Ordinal).ToList();

        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-deny.ts"));
        var declaration = Regex.Match(source, @"^export const cliCommandTree: readonly string\[\] = \[(?<body>[^\]]*)\];", RegexOptions.Multiline);
        Assert.True(declaration.Success, $"desktop/src/chat-deny.ts declares no cliCommandTree; the CLI's tree is {string.Join(", ", expected.Select(verb => $"'{verb}'"))}");
        var declared = Regex.Matches(declaration.Groups["body"].Value, "'(?<verb>[^']*)'").Select(match => match.Groups["verb"].Value).Order(StringComparer.Ordinal).ToList();

        Assert.NotEmpty(expected);
        Assert.Equal(expected, declared);
    }

    /// <summary>
    /// No verb's words begin with another verb's words: no command of the CLI that runs has a command under it, hidden or
    /// not, and no verb of the desktop's copy of the tree (<c>cliCommandTree</c>) begins with another's. The desktop takes a
    /// jason for the verb its words begin with (<c>namesCliVerb</c>), and the host's allow rule for a verb,
    /// <c>Bash(jason &lt;verb&gt;:*)</c>, runs whatever follows its words, so a newer verb nested under one this desktop
    /// knows would be taken for the older one, a read say, and run with no card. Such a nesting is red here, where it is
    /// made.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void No_verb_begins_with_another_verb_s_words()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var running = Commands(root, []).Where(each => each.Command.Action is not null).ToList();

        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-deny.ts"));
        var declaration = Regex.Match(source, @"^export const cliCommandTree: readonly string\[\] = \[(?<body>[^\]]*)\];", RegexOptions.Multiline);
        Assert.True(declaration.Success, "desktop/src/chat-deny.ts declares no cliCommandTree");
        var declared = Regex.Matches(declaration.Groups["body"].Value, "'(?<verb>[^']*)'").Select(match => match.Groups["verb"].Value).ToList();

        Assert.NotEmpty(running);
        Assert.NotEmpty(declared);
        Assert.Empty(running.Where(each => each.Command.Subcommands.Count > 0)
            .Select(each => $"the CLI: the verb '{each.Words}' has {string.Join(", ", each.Command.Subcommands.Select(sub => $"'{each.Words} {sub.Name}'"))} under it"));
        Assert.Empty(declared.SelectMany(verb => declared.Where(other => other.StartsWith($"{verb} ", StringComparison.Ordinal))
            .Select(other => $"the desktop's cliCommandTree: '{other}' begins with the words of the verb '{verb}'")));
    }

    /// <summary>Every command under this one, hidden or not, each with its words after the root's name.</summary>
    private static IEnumerable<(string Words, Command Command)> Commands(Command command, string[] words)
    {
        foreach (var sub in command.Subcommands)
        {
            string[] path = [.. words, sub.Name];
            yield return (string.Join(' ', path), sub);
            foreach (var nested in Commands(sub, path))
            {
                yield return nested;
            }
        }
    }

    /// <summary>
    /// What the CLI's parser takes before the noun, which is why the desktop judges a jason by the tree it holds
    /// (<c>cliCommandTree</c>) and not by the word in the noun's place: a first word that is the root command's own name,
    /// alone or as a file's name in a folder, and a word in square brackets, a directive, are both taken, and the noun is
    /// the word after them. The root is named for the executable that runs it, jason in a release and the test host here.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_cli_s_parser_takes_its_own_name_and_a_directive_before_the_noun()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));

        Assert.Equal("uninstall", root.Parse([root.Name, "uninstall"]).CommandResult.Command.Name);
        Assert.Equal("uninstall", root.Parse([Path.Combine("folder", root.Name), "uninstall"]).CommandResult.Command.Name);
        Assert.Equal("uninstall", root.Parse(["[a]", "uninstall"]).CommandResult.Command.Name);
    }

    private static Command LeafOf(Command root, string verb) =>
        verb.Split(' ').Aggregate(root, (command, word) => command.Subcommands.Single(sub => sub.Name == word));

    private static List<string> AllowList() =>
        File.ReadAllLines(Path.Combine(RepositoryRoot(), "desktop", "chat-allow-list.txt"))
            .Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();

    /// <summary>
    /// Each verb asked each time is a leaf of the CLI's command tree, as the allow list's walk reads it: one that became a
    /// group, or was renamed, would take nothing out of the allow list, and its verbs would run without asking.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void Each_verb_asked_each_time_is_a_leaf_of_the_cli_s_command_tree()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var verbs = Verbs(root, []).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(AskedEachTime.Where(verb => !verbs.Contains(verb)).ToList());
    }

    /// <summary>
    /// Every leaf of the command tree but a hidden command and what is under it: a hidden verb is on no list, so it goes to
    /// the person's card, the safe side.
    /// </summary>
    private static IEnumerable<string> Verbs(Command command, string[] words)
    {
        foreach (var sub in command.Subcommands.Where(sub => !sub.Hidden))
        {
            string[] path = [.. words, sub.Name];
            if (sub.Subcommands.Count == 0)
            {
                yield return string.Join(' ', path);
            }
            else
            {
                foreach (var verb in Verbs(sub, path))
                {
                    yield return verb;
                }
            }
        }
    }

    private const string DenyListHeader =
        "# The jason commands the desktop's chat never runs in Plan only, one per line.\n" +
        "#\n" +
        "# In Plan only the listed commands are refused by the host's tool fence, and a command that names a listed operation is\n" +
        "# refused by the desktop; there a person runs them, in the page or in a terminal. An operation is told from a command\n" +
        "# by its dot. In Ask first, Auto-edit and Full access the turn's mode decides each instead (modeFence in\n" +
        "# desktop/src/chat-deny.ts).\n" +
        "#\n" +
        "# The command lines below are written from ConfinedVerbs.Table by DesktopDenyListTests, the table the CLI refuses under\n" +
        "# JASON_CONFINED; a line taken out or added here by hand is red there until JASON_UPDATE_FIXTURES=1 writes the file\n" +
        "# again. The operation lines are checked against the Runtime API and the verbs, and are edited by hand.\n";

    private static readonly Dictionary<ConfinedVerbs.Kind, string> DenyListGroups = new()
    {
        [ConfinedVerbs.Kind.PersonsWord] =
            "#\n# The verbs that are a person's own word: an approval approved or rejected, a standing approval, a decision answered, a\n" +
            "# preference, a campaign's send mode, an ended line reopened, a block cleared, work resumed, today's launch limits\n" +
            "# lifted, a send reviewed, a report and a subscription rewound. The CLI gives them no default actor, and gives none to\n" +
            "# twelve verbs further down either.\n",
        [ConfinedVerbs.Kind.Installation] =
            "#\n# The verbs that change the installation, follow it without end, or carry it off the machine:\n",
        [ConfinedVerbs.Kind.Acts] =
            "#\n# The verbs the CLI gives no default actor that change who is reached or what runs: taking someone off the\n" +
            "# do-not-contact register, changing which plugin performs an operation, granting a plugin something or taking a\n" +
            "# grant back, giving a plugin's setting a value or taking it out, changing which profile a role runs on, turning a\n" +
            "# notification channel on or off, naming one with where it delivers, and sending one a test.\n",
        [ConfinedVerbs.Kind.ChatsOwn] =
            "#\n# The verbs the chat refuses beyond the CLI's own table: adding a role, whose entry command the dispatcher starts when\n" +
            "# work names the role, linking a project's folder, which then becomes a working folder of every chat on the\n" +
            "# project's campaigns, starting a campaign or resuming one, which is what lets its queued work run, archiving one,\n" +
            "# which no verb undoes: it cancels its open work but a search's stop, with each item's approval whether still asked\n" +
            "# or already given, stops its running attempts once the archive is committed, and cancels its pending questions,\n" +
            "# asking a campaign's manager for a review, which launches a check-in on the person's word, and sending feedback on\n" +
            "# Jason, which goes to the team that makes it under the person's own account.\n",
    };

    /// <summary>
    /// The deny list's command half is the CLI's table of refused commands, written from it: the file holds exactly the
    /// table's commands in its order, and its operation lines are the ones the file already holds.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_deny_list_s_command_half_is_written_from_the_confined_verbs()
    {
        var text = DenyListHeader;
        foreach (var group in ConfinedVerbs.Table.GroupBy(entry => entry.Kind))
        {
            text += DenyListGroups[group.Key] + string.Concat(group.Select(entry => entry.Command + "\n"));
        }

        text += "#\n# The Runtime API operations the verbs above call, so that a command naming one is refused by the desktop:\n" +
            string.Concat(DeniedOperations().Select(operation => operation + "\n"));
        var file = Path.Combine(RepositoryRoot(), "desktop", "chat-deny-list.txt");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            File.WriteAllText(file, text);
            return;
        }

        Assert.Equal(text, File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>
    /// How the desktop page's "Refused, with no card" bullet says each verb a person reserves: in words, since a person
    /// reads it, where the other groups are named by their commands. A verb added to that group is red here until the page
    /// says it.
    /// </summary>
    private static readonly Dictionary<string, string> PersonsWordOnThePage = new(StringComparer.Ordinal)
    {
        ["approval approve"] = "approving and rejecting",
        ["approval reject"] = "approving and rejecting",
        ["approval set-standing"] = "a standing approval",
        ["approval unset-standing"] = "a standing approval",
        ["decision answer"] = "answering a decision",
        ["preference set"] = "a preference",
        ["preference unset"] = "a preference",
        ["campaign set-send-mode"] = "a campaign's send mode",
        ["campaign reopen-contacts"] = "reopening an ended line",
        ["block clear"] = "clearing a block",
        ["workitem resume"] = "resuming work",
        ["launches lift"] = "lifting today's launch limits",
        ["workitem review"] = "reviewing a send",
        ["report submit"] = "a report",
        ["subscription rewind"] = "rewinding a subscription",
    };

    private static readonly string[] NumberWords =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    /// <summary>
    /// The desktop page's bullet on what the chat refuses with no card is the deny list's command half as a person reads
    /// it: every verb of <see cref="ConfinedVerbs.Table"/> is named there, the installation's and the verbs that change who
    /// is reached or what runs each listed in the table's order, and the number word before a group is that group's size.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    [Pages]
    public void The_desktop_page_names_every_verb_the_chat_refuses_with_no_card()
    {
        var page = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "desktop.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var bullet = Regex.Match(page, @"(?ms)^- \*\*Refused, with no card\.\*\*.*?(?=^- )").Value;
        Assert.False(string.IsNullOrEmpty(bullet), "docs/desktop.md has no \"Refused, with no card\" bullet.");
        var flat = Regex.Replace(bullet, @"\s+", " ");

        string[] Group(ConfinedVerbs.Kind kind) => [.. ConfinedVerbs.Table.Where(entry => entry.Kind == kind).Select(entry => entry.Command)];
        static string[] Named(string list) => [.. Regex.Matches(list, "`(?<verb>[^`]+)`").Select(match => match.Groups["verb"].Value)];

        var unsaid = Group(ConfinedVerbs.Kind.PersonsWord)
            .Where(verb => !PersonsWordOnThePage.TryGetValue(verb, out var words) || !flat.Contains(words, StringComparison.Ordinal))
            .ToList();
        Assert.True(unsaid.Count == 0, $"The bullet does not say these verbs a person reserves: {string.Join(", ", unsaid)}");

        var installation = Regex.Match(flat, @"carries it off the machine \((?<list>[^)]*)\)");
        Assert.True(installation.Success, "The bullet no longer lists the verbs that change the installation.");
        Assert.Equal(Group(ConfinedVerbs.Kind.Installation), Named(installation.Groups["list"].Value));

        var acts = Regex.Match(flat, @"(?<count>[a-z]+) more that decide who is reached or what runs \((?<list>[^)]*)\)");
        Assert.True(acts.Success, "The bullet no longer lists the verbs that decide who is reached or what runs.");
        Assert.Equal(Group(ConfinedVerbs.Kind.Acts), Named(acts.Groups["list"].Value));
        Assert.Equal(NumberWords[Group(ConfinedVerbs.Kind.Acts).Length], acts.Groups["count"].Value);

        var unnamed = Group(ConfinedVerbs.Kind.ChatsOwn).Where(verb => !flat.Contains($"`{verb}`", StringComparison.Ordinal)).ToList();
        Assert.True(unnamed.Count == 0, $"The bullet does not name these verbs the chat refuses beyond the CLI's table: {string.Join(", ", unnamed)}");
    }

    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_allow_list_names_no_verb_that_takes_no_default_actor_and_not_doctor()
    {
        var file = Path.Combine(RepositoryRoot(), "desktop", "chat-allow-list.txt");
        var allowed = File.ReadAllLines(file).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();

        Assert.NotEmpty(allowed);
        Assert.DoesNotContain("doctor", allowed);
        Assert.Empty(allowed.Where(verb => DefaultActorTests.NoDefaultActor.Select(DefaultActorTests.VerbOf).Contains(verb)).ToList());
    }

    /// <summary>
    /// The notification noun is refused verb by verb, not as a whole, so a verb added under it later must be classified
    /// before it is green: every verb the CLI has under the noun is in the confined table and on the deny list in both its
    /// forms, the command and the operation of the same name, and every operation of the noun is denied too. The allow
    /// list names nothing under the noun, so its bare noun and its help go to the person's card.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void Every_verb_under_the_notification_noun_is_confined_and_denied_in_both_forms()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));
        var verbs = Assert.Single(root.Subcommands, command => command.Name == "notification").Subcommands.Select(verb => verb.Name).ToList();
        var operations = typeof(Operations).GetFields()
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(name => name.StartsWith("notification.", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(verbs);
        Assert.Equal(verbs.Select(verb => "notification." + verb.Replace('-', '_')).Order(StringComparer.Ordinal), operations.Order(StringComparer.Ordinal));
        var unclassified = verbs.Select(verb => "notification " + verb)
            .Where(verb => !ConfinedVerbs.Table.Any(entry => entry.Command == verb) || !DenyList().Contains(verb))
            .Concat(operations.Where(operation => !DeniedOperations().Contains(operation)))
            .ToList();
        Assert.True(unclassified.Count == 0, $"Not confined and denied: {string.Join(", ", unclassified)}");

        var file = Path.Combine(RepositoryRoot(), "desktop", "chat-allow-list.txt");
        var allowed = File.ReadAllLines(file).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#'));
        Assert.DoesNotContain(allowed, verb => verb == "notification" || verb.StartsWith("notification ", StringComparison.Ordinal));
    }

    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_deny_list_holds_every_verb_that_takes_no_default_actor()
    {
        var listed = DenyList();

        var missing = DefaultActorTests.NoDefaultActor.Select(DefaultActorTests.VerbOf).Where(verb => !listed.Contains(verb)).ToList();

        Assert.Empty(missing);
    }

    /// <summary>
    /// Every verb that is not an operation the runtime is asked for is in the list, or is one of the reads the agent keeps:
    /// a verb that changes the installation, added later, is red here before it ships.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_deny_list_holds_every_verb_that_is_not_an_operation_but_the_reads_the_agent_keeps()
    {
        var listed = DenyList();

        var missing = DefaultActorTests.NotRun.Keys
            .Where(verb => !ReadsTheAgentKeeps.Contains(verb) && !listed.Any(entry => Covers(entry, verb)))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(missing);
    }

    /// <summary>The reads the agent keeps are exactly that: none of them is one a deny-list entry takes away.</summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void No_read_the_agent_keeps_is_covered_by_the_deny_list()
    {
        var listed = DenyList();

        var covered = ReadsTheAgentKeeps.Where(verb => listed.Any(entry => Covers(entry, verb))).ToList();

        Assert.Empty(covered);
    }

    /// <summary>
    /// Starting a campaign is the person's own act in the chat: the command is off the allow list and on the deny list, and
    /// its operation is a line of the file, so a text that names <c>campaign.start</c> is refused as the others are. The
    /// acts that stop reaching a person stay on the allow list.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void Starting_a_campaign_is_denied_by_command_and_by_operation_and_the_acts_that_stop_reaching_a_person_stay_allowed()
    {
        Assert.Contains("campaign start", DenyList());
        Assert.Contains(Operations.CampaignStart, DeniedOperations());
        var allowed = AllowList();
        Assert.DoesNotContain("campaign start", allowed);
        foreach (var verb in new[] { "campaign pause", "suppression add", "reply record", "workitem cancel" })
        {
            Assert.Contains(verb, allowed);
        }
    }

    /// <summary>
    /// Archiving a campaign is the person's own act in the chat: no verb undoes it, and it cancels the campaign's open work
    /// but a search's stop, with each item's approval whether still asked or already given, stops its running attempts
    /// once the archive is committed, and cancels its pending questions. The command is off the allow list and on the deny
    /// list, and its operation is a line of the file, so a text that names <c>campaign.archive</c> is refused as the others
    /// are; pausing stays the chat's.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void Archiving_a_campaign_is_denied_by_command_and_by_operation_and_pausing_stays_allowed()
    {
        Assert.Contains("campaign archive", DenyList());
        Assert.Contains(Operations.CampaignArchive, DeniedOperations());
        var allowed = AllowList();
        Assert.DoesNotContain("campaign archive", allowed);
        Assert.Contains("campaign pause", allowed);
    }

    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_deny_list_holds_the_verbs_the_chat_refuses_beyond_the_cli_s_table()
    {
        var listed = DenyList();

        var missing = TheChatsOwnWord.Where(verb => !listed.Contains(verb)).ToList();

        Assert.Empty(missing);
    }

    /// <summary>
    /// The desktop spells the confining variable once, in its permission model, and sets it in every host's environment
    /// by that declaration; it is the CLI's own name, so the jason the chat runs is the jason that reads it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_desktop_s_confining_variable_is_the_cli_s()
    {
        var model = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-permission-model.ts"));

        var declared = Regex.Matches(model, @"^export const confinedVariable = '(?<name>[^']*)';\r?$", RegexOptions.Multiline);

        Assert.Equal(Confinement.Variable, Assert.Single(declared).Groups["name"].Value);
    }

    /// <summary>
    /// The desktop spells the chat's variable once, in its permission model, and sets it in every host's environment by
    /// that declaration; it is the CLI's own name, so the jason the chat runs is the jason that reads it.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_desktop_s_chat_turn_variable_is_the_cli_s()
    {
        var model = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-permission-model.ts"));

        var declared = Regex.Matches(model, @"^export const chatTurnVariable = '(?<name>[^']*)';\r?$", RegexOptions.Multiline);

        Assert.Equal(Confinement.ChatTurnVariable, Assert.Single(declared).Groups["name"].Value);
    }

    /// <summary>
    /// The desktop spells the attempt's variable once, in its permission model, and refuses a command that names it by that
    /// declaration; it is the name the CLI reads the attempt from, so the name the chat may not claim is the one that counts.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_desktop_s_attempt_variable_is_the_cli_s()
    {
        var model = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-permission-model.ts"));

        var declared = Regex.Matches(model, @"^export const attemptVariable = '(?<name>[^']*)';\r?$", RegexOptions.Multiline);

        Assert.Equal(ExecutionEnvironment.AttemptIdVariable, Assert.Single(declared).Groups["name"].Value);
    }

    /// <summary>
    /// The files a host in <see cref="AgentHosts.All"/> reads in the folder it runs in that the table of hosts has no
    /// column for: Cursor's rules file and Copilot's instruction file.
    /// </summary>
    private static readonly string[] HostFilesTheTableDoesNotName = [".cursorrules", ".github/copilot-instructions.md"];

    /// <summary>
    /// The files Claude Code reads the MCP servers it starts from: a project's <c>.mcp.json</c> at the folder it runs in,
    /// and the user's and local scopes in <c>.claude.json</c>. A write of either could add a server under a name the
    /// person chose.
    /// </summary>
    private static readonly string[] ServerFiles = [".mcp.json", ".claude.json"];

    /// <summary>
    /// The desktop's permission model guards, as one declaration, the names whose files act on what runs next: a write
    /// under one is a card each time. It holds the names the runtime and the hosts use, read here from their own tables:
    /// the folder a marker lives in, the person's memory file, every instruction file a harness folder holds beside it, the
    /// first folder of every place a host reads a work directory's skills from, the first folder of every host's own
    /// settings, the files the table has no column for, and the files Claude Code reads its MCP servers from. A host or a
    /// file added to those tables is red here until the model guards it too.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void The_desktop_s_guarded_names_hold_the_runtime_s_and_the_hosts_own_names()
    {
        var model = File.ReadAllText(Path.Combine(RepositoryRoot(), "desktop", "src", "chat-permission-model.ts"));
        var declaration = Assert.Single(Regex.Matches(
            model,
            @"^export const guardedNames: [^=\r\n]+= \[\r?$(?<body>.*?)^\];\r?$",
            RegexOptions.Multiline | RegexOptions.Singleline));
        var guarded = Regex.Matches(declaration.Groups["body"].Value, @"name: '(?<name>[^']*)'")
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);

        string[] expected =
        [
            HarnessMarker.Directory,
            AgentHosts.MemoryFile,
            .. AgentHosts.ImportFiles.Select(file => file.FileName),
            .. AgentHosts.All.Select(facts => facts.WorkSkills.Split('/')[0]),
            .. AgentHosts.All.Select(facts => facts.HomeMarker.Split('/')[0]),
            .. HostFilesTheTableDoesNotName,
            .. ServerFiles,
        ];
        var missing = expected.Distinct(StringComparer.Ordinal).Where(name => !guarded.Contains(name)).Order(StringComparer.Ordinal).ToList();

        Assert.True(guarded.Count > 0, "The model's guardedNames declaration names nothing.");
        Assert.True(missing.Count == 0, $"The desktop's guarded names lack: {string.Join(", ", missing)}");
    }

    /// <summary>An entry covers a verb when the entry's words begin the verb's: <c>runtime</c> covers <c>runtime stop</c>.</summary>
    private static bool Covers(string entry, string verb) =>
        verb == entry || verb.StartsWith(entry + " ", StringComparison.Ordinal);

    /// <summary>Every line names a command the CLI has, so a misspelt line is never a fence around nothing.</summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void Every_line_of_the_deny_list_names_a_command_of_the_cli()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));

        var unknown = DenyList().Where(entry => !Names(root, entry.Split(' '))).ToList();

        Assert.Empty(unknown);

        static bool Names(Command command, string[] words)
        {
            foreach (var word in words)
            {
                if (command.Subcommands.FirstOrDefault(sub => sub.Name == word) is not { } next)
                {
                    return false;
                }

                command = next;
            }

            return true;
        }
    }

    /// <summary>Every operation line names an operation the Runtime API has, or its journal stream.</summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public void Every_operation_line_of_the_deny_list_names_an_operation_of_the_runtime_api()
    {
        var known = typeof(Operations).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Append(Streams.Journal)
            .ToHashSet(StringComparer.Ordinal);

        var unknown = DeniedOperations().Where(operation => !known.Contains(operation)).ToList();

        Assert.Empty(unknown);
    }

    /// <summary>
    /// The operations section names, by construction, every operation a denied verb posts that no allowed verb posts: each
    /// verb that reaches the runtime is run against a recording handler, a person's own word with an actor named, and what
    /// the denied ones post, less what the others post, is in the file, with the journal's stream and the runtime's stop,
    /// drain and resume, which the verbs that are not run call, so that a command naming one is refused by the desktop.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "the Desktop chat's fence and the CLI's commands have drifted apart")]
    public async Task The_deny_list_names_every_operation_a_denied_verb_posts_and_no_allowed_verb_posts()
    {
        var denied = DenyList();
        var fromDenied = new HashSet<string>(StringComparer.Ordinal);
        var fromAllowed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var args in DefaultActorTests.Runs)
        {
            var run = await DefaultActorTests.RunEachAsync(args);
            Assert.True(run.Requests.Count > 0, $"'jason {DefaultActorTests.VerbOf(args)}' sent nothing: exit {run.Exit}, saying:{Environment.NewLine}{run.Error}");
            var verb = DefaultActorTests.VerbOf(args);
            (denied.Any(entry => Covers(entry, verb)) ? fromDenied : fromAllowed).UnionWith(run.Requests.Select(request => request.Operation));
        }

        foreach (var args in DefaultActorTests.NoDefaultActor)
        {
            var run = await DefaultActorTests.RunEachAsync(["--actor", "human:ada", .. args]);
            Assert.True(run.Requests.Count > 0, $"'jason {DefaultActorTests.VerbOf(args)}' sent nothing: exit {run.Exit}, saying:{Environment.NewLine}{run.Error}");
            fromDenied.UnionWith(run.Requests.Select(request => request.Operation));
        }

        // status and doctor, which the agent keeps and which are not run here, ask the runtime's own report too.
        fromAllowed.Add(Operations.SystemInfo);
        var expected = fromDenied.Except(fromAllowed)
            .Concat([Streams.Journal, Operations.SystemShutdown, Operations.SystemDrain, Operations.SystemResume]);

        var missing = expected.Where(operation => !DeniedOperations().Contains(operation)).Distinct().Order(StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0, $"The deny list's operations lack: {string.Join(", ", missing)}");
    }

    /// <summary>The file's command lines: an operation line is told by its dot.</summary>
    private static HashSet<string> DenyList() =>
        Lines().Where(line => !line.Contains('.')).ToHashSet(StringComparer.Ordinal);

    private static List<string> DeniedOperations() =>
        [.. Lines().Where(line => line.Contains('.'))];

    private static IEnumerable<string> Lines() =>
        File.ReadAllLines(Path.Combine(RepositoryRoot(), "desktop", "chat-deny-list.txt"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));

    private static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return root.FullName;
    }
}
