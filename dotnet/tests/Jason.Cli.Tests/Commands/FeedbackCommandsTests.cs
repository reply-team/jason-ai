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
        {"mark":"fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD","kind":"problem","title":"Contact-1's enrolment failed","description":"Enrolling Contact-1 failed.\n\nIn the person's words:\n> it broke\n\nJason 0.53.0 | linux-x64 | plugin reply 1.4.0","masked":{"machine":1,"contacts":2,"companies":1,"emails":0,"phones":0,"linkedin_addresses":2,"secrets":1},"facts":{"jason_version":"0.53.0","platform":"linux-x64","plugin":"reply","plugin_version":"1.4.0","host":null},"account":{"plugin":"reply","plugin_name":"Reply","plugin_version":"1.4.0","binding":{"profile":"work"},"binding_identity":"sha256:00"},"accounts":[],"hand_over":null,"expires_at":"2026-12-03T12:00:00Z"}
        """;

    private const string HandedOver = """
        {"mark":"fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD","outcome":"handed_over","request":null,"account":null,"hand_over":{"reason":"no_account","title":"A dark theme","description":"A dark theme for the desktop.\n\nJason 0.53.0 | linux-x64","place":"discussions","link":"https://example.com/discussions","public":true,"asks_for_doctor_file":false,"notes":["This place is public: anyone can read what is posted there."]}}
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
    /// Catches a preview a person cannot read as it would go — the description cut, what was masked unsaid or read under
    /// another name than the runtime publishes — or one that does not say how to send it; and a hand-over that does not say
    /// where to post or that the place is public.
    /// </summary>
    [Fact]
    public async Task For_a_person_the_preview_shows_the_item_whole_and_a_hand_over_says_where_and_that_it_is_public()
    {
        using var preview = new CliRun(Previewed);
        using var handed = new CliRun(HandedOver);

        await preview.RunAsync("feedback", "preview", "--kind", "problem", "--title", "t", "--text", "x", "--human");
        await handed.RunAsync("feedback", "send", "fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD", "--human");

        foreach (var shown in new[]
        {
            "Title:       Contact-1's enrolment failed", "  Enrolling Contact-1 failed.", "  > it broke", "  Jason 0.53.0 | linux-x64 | plugin reply 1.4.0",
            "Masked:      1 name or folder of this machine, 2 contacts, 1 company, 2 LinkedIn addresses, 1 secret", "Account:     reply 1.4.0 {\"profile\":\"work\"}",
            "jason feedback send fbk_01JB6K8TQ2W9V4MZ0C3Y7H5NRD",
        })
        {
            Assert.Contains(shown, preview.Text, StringComparison.Ordinal);
        }

        foreach (var shown in new[]
        {
            "Title:       A dark theme", "  A dark theme for the desktop.", "Not sent: no connected account sends feedback.",
            "Post it yourself at https://example.com/discussions", FeedbackHandOver.PublicNote,
        })
        {
            Assert.Contains(shown, handed.Text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Catches help an agent cannot act on: a preview's that does not say it sends nothing, what it masks, to show the
    /// person the item, that the hand-over's place is public, that whatever the person wrote goes on standard input, never
    /// on a command line another process may read, that a preview may be refused with no mark, and which hosts --host takes;
    /// a send's that does not say it waits for the person's word, what a repeat does, that an item whose request may have
    /// been made goes no more and is not previewed again to be sent, since a new preview's mark would make a second request,
    /// that a restart's new preview excepts it, and that its answer comes by email, or that it is refused from inside a run.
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
            "Jason's own ids, codes, commands and versions stay", "Show the person the title and the description whole",
            "the place is public", "Any text the person wrote goes as a JSON object on standard input, --file -",
            "other processes on this machine can read a command line", "problem, idea or question",
            "is refused with feedback_unmasked and gives no mark: word the item otherwise", AgentHosts.Vocabulary,
        })
        {
            Assert.Contains(said, Flat(preview.Text), StringComparison.Ordinal);
        }

        foreach (var said in new[]
        {
            "Run it only once the person has read the item and said to send it", "Sending a mark again makes no second request",
            "feedback_outcome_unknown",
            "do not preview the same item again to send it either, since a new preview is a new mark and would make a second request",
            "its answer comes by the provider's email",
            "after a restart, preview again, but never an item whose send ended in feedback_outcome_unknown, request_timed_out or runtime_unreachable, since it may have gone",
            "the send still runs to its end",
            Flat(ActorOption.RefusedInsideARun), Flat(ConfinedVerbs.Help),
        })
        {
            Assert.Contains(said, Flat(send.Text), StringComparison.Ordinal);
        }
    }

    private static string Flat(string text) => Regex.Replace(text, @"\s+", " ");
}
