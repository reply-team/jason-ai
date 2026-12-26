using System.Globalization;
using System.Text.RegularExpressions;
using Jason.Contracts.Execution;
using Jason.Runtime.Api;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// A request from inside a run, as the pages a reader meets it on say it, held to the runtime: the header the CLI sends,
/// the operations that refuse it, the status and code they refuse it with, and that the rule is a higher bar rather
/// than a boundary. A program of one's own reads the first page, a role's author the second, a person answering a
/// question the third.
/// </summary>
[Pages]
public sealed partial class InsideARunDocTests
{
    private static readonly ForbiddenException Refusal = DomainErrors.DecidedInsideARun("att_x");

    private static string Status => Refusal.StatusCode.ToString(CultureInfo.InvariantCulture);

    /// <summary>The token's section names the header, says what it is not, and gives the refusal by status and code.</summary>
    [Fact]
    public void The_runtime_api_page_names_the_header_beside_the_token_and_the_refusal()
    {
        var page = Page("runtime-api.md");
        var section = Section(page, "## How a program authorises");

        Assert.Contains($"{ExecutionEnvironment.AttemptHeader}: att_...", section, StringComparison.Ordinal);
        var flat = Flat(section);
        Assert.Contains($"in `{ExecutionEnvironment.AttemptIdVariable}` — says so on every request it sends, reads included", flat, StringComparison.Ordinal);
        Assert.Contains("it is not a credential, it opens nothing, and it fences nothing", flat, StringComparison.Ordinal);
        Assert.Contains($"answer it `{Status}` with the code `{Refusal.Code}` before the body is read, and record nothing", flat, StringComparison.Ordinal);
        Assert.Contains(
            "A value that is not all visible ASCII is not sent: `jason` says so in one line on stderr, naming the variable and never its value.",
            flat,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The sentence that says which operations refuse the header names, beside the person's word it links to, exactly the
    /// ones that change Jason itself, derived from the gate: an operation added to the gate and not to the page, or named
    /// on the page and not refused, fails here.
    /// </summary>
    [Fact]
    public void The_runtime_api_page_names_every_operation_that_changes_jason_and_refuses_the_header()
    {
        var section = Flat(Section(Page("runtime-api.md"), "## How a program authorises"));
        var sentence = Regex.Match(section, @"Beyond that every operation reads past the header, unless this page says otherwise of it, but .*? before the body is read, and record nothing;").Value;
        Assert.False(sentence.Length == 0, "The page no longer says which operations refuse the header.");

        var named = Regex.Matches(sentence, @"`(?<operation>[a-z]+\.[a-z_]+)`").Select(match => match.Groups["operation"].Value);
        Assert.Equal(InsideARun.ChangesJason.Order(StringComparer.Ordinal), named.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Equal(InsideARun.Refusing.Order(StringComparer.Ordinal), InsideARun.PersonsWord.Concat(named).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// How a run is answered a message, an address and a name, in the section that names the header: what the page says of
    /// each is what the one place that gives the form does, the words that stand for a value it does not show and for a
    /// message's name included, and each operation's own line leads there.
    /// </summary>
    [Fact]
    public void The_runtime_api_page_says_in_what_form_a_run_is_answered_a_message_an_address_and_a_name()
    {
        var section = Flat(Section(Page("runtime-api.md"), "## How a program authorises"));

        Assert.Contains("A request that carries the header is answered a message's identifier and status code, an address and a display name in a plain form in the four places below, whichever operation answers them and on the journal's stream too, and nowhere else. An address, an identifier or a status code is written plainly in ASCII letters, digits and `. _ - + @` alone, beginning with neither `@` nor `-`.", section, StringComparison.Ordinal);
        Assert.Contains($"A message's `external_id` is `{MessageName.Prefix}` and its `sent_at`, and null where it has none.", section, StringComparison.Ordinal);
        Assert.Contains("`from` is as it is where it is written plainly, and null otherwise; `to`, `cc` and `bcc` keep the entries that are.", section, StringComparison.Ordinal);
        Assert.Contains("where it is letters of any script, spaces, hyphens and dots alone, begins with no hyphen, and holds no mark of U+0300 to U+036F that is not composed with its letter; each is null otherwise.", section, StringComparison.Ordinal);
        Assert.Contains($"its `external_id` is as it is where it is written plainly, and the word `{PlainValues.NotShown}` otherwise.", section, StringComparison.Ordinal);
        Assert.Contains("The modifier letters, the click letters and a few more that are drawn as signs are no letters here. The `status_code` of a message's `vendor` is there where it is written plainly, and null otherwise.", section, StringComparison.Ordinal);
        Assert.Contains("An attempt at such a read says its error's `code` and `message`, and leaves out the `trace`, the `rejected_result`, and the `external_ids_returned` with their `external_id_origins`.", section, StringComparison.Ordinal);
        Assert.Contains("An attempt at such a reply leaves out what an attempt at a read does.", section, StringComparison.Ordinal);
        Assert.Contains($"in the line `{JournalKinds.WorkItemContextUpdated}` of an edit of the reply's `input`", section, StringComparison.Ordinal);
        Assert.Contains($"and the word `{PlainValues.NotShown}` otherwise. Its `id` names the entry either way.", section, StringComparison.Ordinal);
        Assert.Contains($"`{JournalKinds.SuppressionAdded}` and `{JournalKinds.SuppressionRemoved}` show the value as the register does.", section, StringComparison.Ordinal);
        Assert.Contains($"`{JournalKinds.ReplyClassified}` keeps the `message_id` its verdict was recorded with where that is `{MessageName.Prefix}` and a moment, or written plainly, and says `{MessageName.Prefix}` and the line's `message_at` otherwise.", section, StringComparison.Ordinal);
        Assert.Contains("Everything else is answered inside a run as it is stored. So are a contact's own record, wherever it stands; a thread's identifier; the identifier of a message the account sent, in the result of the work that sent it; what `contact.threads` and `contact.thread` read at the provider while the request waits; a provider's words in an error's `message`; and the record of a subscription's chain in `subscription.runs`.", section, StringComparison.Ordinal);
        Assert.Contains("What is stored stays whole, and any other request is answered with it as it is.", section, StringComparison.Ordinal);

        const string Signs = "._-+@";
        Assert.Equal(Signs, PlainValues.Address(Signs));
        Assert.Equal("@-", string.Concat(Signs.Where(sign => PlainValues.Address(sign + "a") is null).Order().Reverse()));
        Assert.Equal(
            Signs,
            string.Concat(Enumerable.Range(0x21, 0x5E).Select(code => ((char)code).ToString()).Where(sign => !char.IsAsciiLetterOrDigit(sign[0]) && PlainValues.Address("a" + sign) is not null).OrderBy(sign => Signs.IndexOf(sign, StringComparison.Ordinal))));

        foreach (var operation in (string[])[Contracts.Api.Operations.WorkItemGet, Contracts.Api.Operations.JournalList, Contracts.Api.Operations.SuppressionList])
        {
            var lines = Regex.Matches(Page("runtime-api.md"), $@"(?ms)^- `{Regex.Escape(operation)}`.*?(?=^- |^$)").Select(match => Flat(match.Value));
            Assert.Contains(lines, line => line.Contains("rom inside a run", StringComparison.Ordinal)
                && line.Contains("([above](#how-a-program-authorises))", StringComparison.Ordinal)
                && Regex.IsMatch(line, "the stored (result|line|entry) is whole"));
        }
    }

    /// <summary>
    /// A reopen is refused from inside a run by the operation itself, not by the gate, since a run carrying the person's
    /// answered question is one of its two ways: the page says so beside the gate's operations, with the gate's status and
    /// code, and in the operation's own line, in the order the service refuses.
    /// </summary>
    [Fact]
    public void The_runtime_api_page_says_a_reopen_from_inside_a_run_needs_the_persons_answered_question()
    {
        var page = Flat(Page("runtime-api.md"));
        var section = Flat(Section(Page("runtime-api.md"), "## How a program authorises"));
        var refusal = DomainErrors.ReopenInsideARun("att_x");

        Assert.DoesNotContain(Contracts.Api.Operations.CampaignReopenContacts, InsideARun.Refusing);
        Assert.Equal((Refusal.StatusCode, Refusal.Code), (refusal.StatusCode, refusal.Code));
        Assert.Contains(
            $"Nor does `campaign.reopen_contacts`: a reopen is the person's decision, which a run carries only as the question the person answered, so one sent from there that names no `decision_id` is answered `{Status}` `{Refusal.Code}` by the operation itself, whatever person it names, and changes nothing.",
            section,
            StringComparison.Ordinal);
        Assert.Contains(
            $"Refused, in this order: no named actor, `actor_required`; with no `decision_id`, a request from inside a run, `{Status}` `{Refusal.Code}`, and an actor that is no person, `{DomainErrors.ReopenNotHuman(Contracts.Api.ActorType.Role).Code}`;",
            page,
            StringComparison.Ordinal);
        Assert.Contains("The runtime does not read the answer's words: the manager reopens only on an answer that says yes.", page, StringComparison.Ordinal);
    }

    /// <summary>The bullet that lists a person's decisions lists exactly the ones that refuse, the rule, and what it is worth.</summary>
    [Fact]
    public void The_runtime_api_page_says_a_persons_decision_is_refused_from_inside_a_run_as_a_higher_bar()
    {
        var bullet = Flat(Regex.Match(Page("runtime-api.md"), @"(?ms)^- \*\*A decision in a person's name\*\*.*?(?=^- )").Value);

        var named = Regex.Matches(bullet, @"`(?<operation>[a-z]+\.[a-z_]+)`").Select(match => match.Groups["operation"].Value);
        Assert.Equal(InsideARun.PersonsWord.Order(StringComparer.Ordinal), named.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Contains(
            $"A request to any of them that carries `{ExecutionEnvironment.AttemptHeader}`, as `jason` sends from inside a run, is answered `{Status}` `{Refusal.Code}` whatever person it names, and changes nothing: a person's word is given outside any run.",
            bullet,
            StringComparison.Ordinal);
        Assert.Contains("That is a higher bar, not a boundary: a run that dropped the header and named a person would not be told apart.", bullet, StringComparison.Ordinal);
    }

    /// <summary>The launched child's variables have a second purpose, and the approvals section says who the rule keeps out.</summary>
    [Fact]
    public void The_work_execution_page_gives_the_attempt_variable_its_second_purpose_and_the_approvals_their_rule()
    {
        var page = Flat(Page("work-execution.md"));

        Assert.Contains(
            $"and the CLI names the attempt to the runtime on every request in the `{ExecutionEnvironment.AttemptHeader}` header, whatever actor it claims, so the verbs that are a person's own word refuse it (`{Refusal.Code}`);",
            page,
            StringComparison.Ordinal);
        Assert.Contains(
            $"An approval, an answer, a preference, a campaign's send mode or its start, a lift of the daily limits, a review asked of a campaign's manager, a block's clear or a subscription's rewind, sent from inside a run is refused with `{Refusal.Code}` whoever it names, since the CLI names its attempt on every request it sends from there: a higher bar against a role deciding its own work, not a boundary.",
            page,
            StringComparison.Ordinal);
    }

    /// <summary>The codes a question's answer can meet carry this one beside the refusal of a role or an attempt.</summary>
    [Fact]
    public void The_campaign_manager_page_lists_the_code_beside_the_answer_of_a_role()
    {
        var page = Page("campaign-manager.md");

        Assert.Matches($@"(?m)^\| `decision_not_human` \|.*\n\| `{Refusal.Code}` \| .+ \|$", page);
    }

    private static string Page(string name) =>
        File.ReadAllText(Path.Combine(RepositoryTree.Root(), "docs", name)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Flat(string text) => Whitespace().Replace(text, " ");

    /// <summary>From a heading to the next heading of the same level.</summary>
    private static string Section(string page, string heading)
    {
        var start = page.IndexOf(heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"The page has no heading '{heading}'.");
        var next = page.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return next < 0 ? page[start..] : page[start..next];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
