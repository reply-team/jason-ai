using System.Text.RegularExpressions;
using Jason.Cli;
using Jason.Cli.Http;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Hosts;

namespace Jason.Cli.Tests.Commands;

/// <summary>
/// The verbs a person's feedback goes through, from the side they are typed on: what each sends, how long a send is waited
/// for, what a person reads back, and what each one's help says it does.
/// </summary>
public class FeedbackCommandsTests
{
    private const string Previewed = """
        {"mark":"fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD","kind":"problem","title":"Contact-1's enrolment failed","description":"Enrolling Contact-1 failed.\n\nIn the person's words:\n> it broke\n\nJason 0.53.0 | linux-x64 | plugin reply 1.4.0","masked":{"machine":1,"contacts":2,"companies":1,"emails":0,"phones":0,"linkedin_addresses":2,"secrets":1},"facts":{"jason_version":"0.53.0","platform":"linux-x64","plugin":"reply","plugin_version":"1.4.0","host":null},"account":{"plugin":"reply","plugin_name":"Reply","plugin_version":"1.4.0","binding":{"profile":"work"},"binding_identity":"sha256:00"},"accounts":[{"plugin":"reply","plugin_name":"Reply","plugin_version":"1.4.0","binding":{"profile":"work"},"binding_identity":"sha256:00"},{"plugin":"reply","plugin_name":"Reply","plugin_version":"1.4.0","binding":{"profile":"personal"},"binding_identity":"sha256:01"}],"hand_over":null,"expires_at":"2026-12-03T12:00:00Z","files":[{"name":"campaign.log","size":2048}],"files_masked":false}
        """;

    private const string HandedOver = """
        {"mark":"fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD","outcome":"handed_over","request":null,"account":null,"hand_over":{"reason":"no_account","title":"A dark theme","description":"A dark theme for the desktop.\n\nJason 0.53.0 | linux-x64","place":"discussions","link":"https://example.com/discussions","public":true,"asks_for_doctor_file":false,"notes":["This place is public: anyone can read what is posted there.","The item's files were never masked: read each one before you add it there, and never add a file jason doctor --include-journal wrote."]},"files":[{"name":"mockup.png","size":12,"outcome":"not_attached"}]}
        """;

    private const string Sent = """
        {"mark":"fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD","outcome":"sent","request":{"id":"FB-5","status":"new","created_at":"2026-12-02T10:15:00Z"},"account":{"plugin":"reply","plugin_name":"Reply","plugin_version":"1.4.0","binding":{"profile":"work"},"binding_identity":"sha256:00"},"hand_over":null,"files":[{"name":"campaign.log","size":5,"outcome":"attached"},{"name":"screen.png","size":3145728,"outcome":"not_attached"},{"name":"trace.zip","size":1,"outcome":"unknown"}]}
        """;

    /// <summary>Catches a preview that drops a field the agent wrote, or lets the file win over an option typed beside it.</summary>
    [Fact]
    public async Task Preview_sends_the_item_with_the_options_laid_over_a_body_on_standard_input()
    {
        using var cli = new CliRun(Previewed, standardInput: """{"kind":"idea","title":"from the file","text":"Line one.\nLine two.","words":"it broke"}""");

        var exit = await cli.RunAsync("feedback", "preview", "--file", "-", "--kind", "problem", "--host", "claude_code", "--plugin", "reply", "--binding", "{\"profile\":\"work\"}");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.FeedbackPreview,
            "{\"kind\":\"problem\",\"title\":\"from the file\",\"text\":\"Line one.\\nLine two.\",\"words\":\"it broke\",\"host\":\"claude_code\",\"plugin\":\"reply\",\"binding\":{\"profile\":\"work\"}}");
    }

    /// <summary>
    /// Catches a file sent by a relative path, which the runtime would refuse or read against a folder of its own: each
    /// path, given by --attach or in the object's files, goes absolute, made from the folder the command runs in; an
    /// --attach that does not win over the object's files, as every option wins over the object; and a path holding a NUL,
    /// from which no path can be made, failing the command rather than going as given for the runtime to refuse.
    /// </summary>
    [Fact]
    public async Task A_file_goes_by_its_absolute_path_made_from_the_folder_the_command_runs_in()
    {
        var folder = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "quillon-work"));
        var elsewhere = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "elsewhere", "trace.zip"));
        var body = new System.Text.Json.Nodes.JsonObject { ["kind"] = "problem", ["title"] = "t", ["text"] = "x", ["files"] = new System.Text.Json.Nodes.JsonArray("logs/run.log", elsewhere, "notes\0.txt") };
        using var given = new CliRun(Previewed, standardInput: body.ToJsonString(), workingDirectory: folder);
        using var attached = new CliRun(Previewed, standardInput: body.ToJsonString(), workingDirectory: folder);
        using var nowhere = new CliRun(Previewed);

        await given.RunAsync("feedback", "preview", "--file", "-");
        await attached.RunAsync("feedback", "preview", "--file", "-", "--attach", "shot.png", "--attach", elsewhere);
        var refused = await nowhere.RunAsync("feedback", "preview", "--kind", "problem", "--title", "t", "--text", "x", "--attach", "shot.png");

        body["files"] = new System.Text.Json.Nodes.JsonArray(Path.GetFullPath("logs/run.log", folder), elsewhere, "notes\0.txt");
        given.AssertPosted(Operations.FeedbackPreview, body.ToJsonString());
        body["files"] = new System.Text.Json.Nodes.JsonArray(Path.Combine(folder, "shot.png"), elsewhere);
        attached.AssertPosted(Operations.FeedbackPreview, body.ToJsonString());
        Assert.Equal(ExitCodes.Usage, refused);
        Assert.Equal(0, nowhere.Requests);
    }

    /// <summary>
    /// Catches a send that leaves the person out, which the runtime refuses, or one waited for an ordinary request's budget,
    /// which gives up before the provider's own time is out.
    /// </summary>
    [Fact]
    public async Task Send_names_the_mark_and_the_account_s_person_and_waits_the_contract_s_own_time()
    {
        using var cli = new CliRun(HandedOver, accountName: "quillon");

        var exit = await cli.RunAsync("feedback", "send", "fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", "--reason", "the person said send it");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(
            Operations.FeedbackSend,
            "{\"mark\":\"fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD\",\"reason\":\"the person said send it\",\"actor\":{\"type\":\"human\",\"id\":\"quillon\"}}");
        Assert.Equal(
            TimeSpan.FromMilliseconds(FeedbackCatalog.Find(Operations.FeedbackSend)!.TimeoutMs) + RuntimeClient.Margin,
            RuntimeClient.Budget(Operations.FeedbackSend));
    }

    /// <summary>
    /// Catches a preview a person cannot read as it would go — the description cut, what was masked unsaid, read under
    /// another name than the runtime publishes or counted as people where the runtime counts places, the masking's
    /// limit with names unsaid, so a person trusts it with a nickname, a file unnamed or unsaid that it goes unmasked —
    /// or one that does not say how to send it, with the reason every send carries, which other accounts it could go
    /// under, or how to name one, as an example of one, or that lists the chosen one among them; a hand-over that does
    /// not say where to post, that the place is public, or which files to add there; and a send that does not say which
    /// files went and which did not, or that the item is not sent again for one that did not.
    /// </summary>
    [Fact]
    public async Task For_a_person_the_preview_shows_the_item_whole_and_a_hand_over_says_where_and_that_it_is_public()
    {
        using var preview = new CliRun(Previewed);
        using var handed = new CliRun(HandedOver);
        using var sent = new CliRun(Sent);

        await preview.RunAsync("feedback", "preview", "--kind", "problem", "--title", "t", "--text", "x", "--human");
        await handed.RunAsync("feedback", "send", "fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", "--human");
        await sent.RunAsync("feedback", "send", "fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", "--human");

        foreach (var shown in new[]
        {
            "Title:       Contact-1's enrolment failed", "  Enrolling Contact-1 failed.", "  > it broke", "  Jason 0.53.0 | linux-x64 | plugin reply 1.4.0",
            "Masked:      contact x2, company x1, LinkedIn address x2, secret x1, name or folder of this machine x1",
            "             A nickname or a misspelling of a name is not recognised.",
            "Account:     reply 1.4.0 {\"profile\":\"work\"}",
            "Files:", "  campaign.log (2 KB)", "The files go as they are: nothing in them is masked.",
            "Nothing is sent yet. On the person's word: jason feedback send fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --reason 'the person said to send the item shown'",
            "Also:        reply 1.4.0 {\"profile\":\"personal\"}",
            "To send it under another, preview it again naming that account, for example: --plugin reply --binding '{\"profile\":\"personal\"}'",
        })
        {
            Assert.Contains(shown, preview.Text, StringComparison.Ordinal);
        }

        Assert.Equal(1, preview.Text.Split("{\"profile\":\"work\"}").Length - 1);

        foreach (var shown in new[]
        {
            "Title:       A dark theme", "  A dark theme for the desktop.", "Not sent: no connected account sends feedback.",
            "Post it yourself at https://example.com/discussions", FeedbackHandOver.PublicNote, FeedbackHandOver.FilesNote,
            "Add its files there yourself:", "  mockup.png (12 bytes)",
        })
        {
            Assert.Contains(shown, handed.Text, StringComparison.Ordinal);
        }

        foreach (var shown in new[]
        {
            "Request:     FB-5 (new)", "Files:", "  campaign.log (5 bytes): attached", "  screen.png (3 MB): not attached",
            "  trace.zip (1 byte): may have been attached; not tried again",
            "The request stands without what did not go, and the item is not sent again for it.",
        })
        {
            Assert.Contains(shown, sent.Text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Catches help an agent cannot act on: a preview's that does not say it sends nothing, what it masks, a stranger's
    /// numbers only in the forms the masking finds, that Jason's own words stay except where they hold a secret or
    /// stand in a secret's place, to show the person the item, that the hand-over's place is public, that whatever the
    /// person wrote goes on standard input, never on a command line another process may read, that a preview may be
    /// refused with no mark, and which hosts --host takes; that files go unmasked and are named to the person, how many
    /// and how large, that a path may be an option, and that a refusal names no folder; a send's that does not say what
    /// becomes of files, that a request made is never made again for one, what a changed file and a plugin that cannot
    /// add one answer, or that a send with files may take minutes; a send's that does not say it waits for the person's
    /// word, what a repeat does, that an item whose request may have been made goes no more by its mark and is not
    /// previewed again to be sent, since a new preview's mark may make a second request, that a restart's new preview
    /// excepts it, and that its answer comes by email, or that it is refused from inside a run.
    /// </summary>
    [Fact]
    public async Task Each_verb_s_help_says_what_it_does_and_what_it_never_does()
    {
        using var preview = new CliRun();
        using var send = new CliRun();

        await preview.RunAsync("feedback", "preview", "--help");
        await send.RunAsync("feedback", "send", "--help");

        foreach (var said in new[]
        {
            "Nothing is sent and nothing is recorded", "Contact-N and Company-N", "keys, tokens and passwords",
            "anybody else's email and LinkedIn addresses, and phone numbers in international or North American form",
            "Jason's own ids, codes, commands and versions stay", "a value the installation keeps secret is masked inside them",
            "may be masked as a secret",
            "Show the person the title and the description whole",
            "the place is public", "Any text the person wrote goes as a JSON object on standard input, --file -",
            "other processes on this machine can read a command line", "problem, idea or question",
            "is refused with feedback_unmasked and gives no mark: word the item otherwise", AgentHosts.Vocabulary,
            "at most ten, each a file of 1 byte to 25 MB, made absolute here from the folder this command runs in",
            "A file goes as it is: nothing in it is masked", "name each file, before they say to send",
            "A path, unlike the person's words, may be given as an option", "never its folder",
        })
        {
            Assert.Contains(said, Flat(preview.Text), StringComparison.Ordinal);
        }

        foreach (var said in new[]
        {
            "Run it only once the person has read the item and said to send it", "Sending a mark again makes no second request",
            "feedback_outcome_unknown",
            "do not preview the same item again to send it either, since a new preview is a new mark and may make a second request",
            "its answer comes by the provider's email",
            "after a restart, preview again, but never an item whose send ended in feedback_outcome_unknown, request_timed_out or runtime_unreachable, since it may have gone",
            "the send still runs to its end",
            "a request made is sent whatever became of its files, and the item is never sent again for a file that did not go",
            "feedback_file_changed: preview again", "feedback_files_unsupported",
            "With files a send may take minutes: give this command the time where your host lets you set one",
            "or its host stops it, the send still runs to its end; send the mark again to read what it made",
            Flat(ActorOption.RefusedInsideARun), Flat(ConfinedVerbs.Help),
        })
        {
            Assert.Contains(said, Flat(send.Text), StringComparison.Ordinal);
        }
    }

    private static string Flat(string text) => Regex.Replace(text, @"\s+", " ");
}
