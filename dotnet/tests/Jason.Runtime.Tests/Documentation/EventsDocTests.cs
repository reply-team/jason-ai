using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Events;
using Jason.Runtime.Configuration;
using Jason.Runtime.Events;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// The events page, held to what the contract and the store do: the kinds and their codes, the bounds of a cursor and a
/// page, the lines a stored event says and what a source of a route without a binding is called. A page that drifted from
/// any of them would teach a plugin's author or a manager's a store they do not have.
/// </summary>
[Pages]
public partial class EventsDocTests
{
    /// <summary>A source whose reads keep failing is not a gap, and the page says where it shows instead.</summary>
    [Fact]
    public void A_source_whose_reads_keep_failing_is_said_not_to_be_a_gap_and_where_it_shows()
    {
        var page = Flattened(Read("events.md"));

        Assert.Contains("A source whose reads keep failing is not a gap: a gap is a span a read skipped, and a failing read skips nothing.", page, StringComparison.Ordinal);
        Assert.Contains("in the runtime's log, read with `jason logs`, as a warning naming the source, the code and the class; while the reads fail it is never said as an `events_gap_observed` line or counted by a notification.", page, StringComparison.Ordinal);
        Assert.Contains("A failure that outlasts the 30 days leaves a gap, which the first read that succeeds says, and which is counted like any other.", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// A gap is a span a read reaches back to, so a source that is not being read leaves none: the page says so for a
    /// source never read, one whose plugin is unrouted or unavailable, and a campaign never linked, by the depth the
    /// schedule reads back.
    /// </summary>
    [Fact]
    public void A_gap_is_a_span_a_read_reaches_back_to_so_a_source_that_is_not_being_read_leaves_none()
    {
        var page = Flattened(Read("events.md"));
        var depth = EventSchedule.DepthDays;

        Assert.Contains($"A gap is a span older than {depth} days that a read reaches back to, so a source that is not being read leaves no gap, however long it stays that way.", page, StringComparison.Ordinal);
        Assert.Contains($"A source never read starts {depth} days back and owes nothing before that.", page, StringComparison.Ordinal);
        Assert.Contains($"A source whose plugin is unrouted or unavailable is not read (see Which accounts, above): it keeps its row and its cursor, no gap is said while it stays so, and the first read that succeeds after a route binds it again says the gap, when its cursor is by then older than {depth} days.", page, StringComparison.Ordinal);
        Assert.Contains("A campaign never linked leaves none either: a gap belongs to an account and names no campaign, and the account is read whether or not a campaign is linked there.", page, StringComparison.Ordinal);
        Assert.Contains("The inbound read skips a campaign that is not linked and has no gap to say; its start moves with every skip, so a campaign linked late is read from then ([inbound sync](inbound-sync.md) §5).", page, StringComparison.Ordinal);
    }

    [Fact]
    public void The_kinds_and_the_codes_the_page_publishes_are_the_contract_s()
    {
        var page = Flattened(Read("events.md"));
        var contract = EventsCatalog.Find("events.read")!;

        Assert.All(contract.Kinds, kind => Assert.Contains($"| `{kind}` |", page, StringComparison.Ordinal));
        Assert.All(contract.FailureCodes, code => Assert.Contains($"`{code.Code}`", page, StringComparison.Ordinal));
        Assert.Contains($"at most {Max(contract.InputSchema, "limit", "maximum")} events", page, StringComparison.Ordinal);
        Assert.Contains($"1 to {Max(contract.OutputSchema, "cursor", "maxLength")} printable ASCII characters", page, StringComparison.Ordinal);
        Assert.Contains($"{contract.TimeoutMs / 1000} seconds", page, StringComparison.Ordinal);
    }

    [Fact]
    public void The_page_names_the_lines_a_stored_event_says_and_the_word_for_no_binding()
    {
        var page = Flattened(Read("events.md"));

        Assert.Contains($"`{JournalKinds.InboundReplyObserved}`", page, StringComparison.Ordinal);
        Assert.Contains($"`{JournalKinds.ProviderEventObserved}`", page, StringComparison.Ordinal);
        Assert.Contains($"`{EventSource.NoBinding}`", page, StringComparison.Ordinal);
        Assert.Contains($"`{EventAttributionRules.CampaignPin}`", page, StringComparison.Ordinal);
        Assert.Contains("`events_no_update`, `events_no_delete`, `event_attributions_no_update` and `event_attributions_no_delete`", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// Which campaigns an event concerns: both rules, in the order the store asks them, the line's field that says which
    /// found the campaign, and no longer a person's event that concerns nobody.
    /// </summary>
    [Fact]
    public void The_attribution_section_names_both_rules_in_their_order()
    {
        var page = Flattened(Read("events.md"));
        var section = page[page.IndexOf("## 3. Which campaigns an event concerns", StringComparison.Ordinal)..page.IndexOf("## 4. What a stored event says", StringComparison.Ordinal)];

        var campaign = section.IndexOf($"1. **`{EventAttributionRules.CampaignPin}`.**", StringComparison.Ordinal);
        var contact = section.IndexOf($"2. **`{EventAttributionRules.ContactPin}`.**", StringComparison.Ordinal);
        Assert.True(campaign >= 0 && contact > campaign, $"Section 3 does not name {EventAttributionRules.CampaignPin} first and {EventAttributionRules.ContactPin} second:{Environment.NewLine}{section}");
        Assert.Contains("the first that finds a campaign decides alone", section, StringComparison.Ordinal);
        Assert.Contains("`attributed_by`", page, StringComparison.Ordinal);
        Assert.DoesNotContain("concerns nobody in this version", page, StringComparison.Ordinal);
        Assert.DoesNotContain("A campaign without a provider campaign.", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// The reading section, held to the constants and the setting that decide it: how far back a read reaches, how many
    /// pages one takes, the cadence's default and range, the lines a read writes, and the inbound read's fourth skip.
    /// </summary>
    [Fact]
    public void The_reading_section_states_what_the_reader_does_by_its_own_numbers()
    {
        var page = Flattened(Read("events.md"));
        var defaults = new DispatcherOptions();

        Assert.Contains($"| no cursor yet | {EventSchedule.DepthDays} days back |", page, StringComparison.Ordinal);
        Assert.Contains($"At most {EventSchedule.PagesPerRead} pages", page, StringComparison.Ordinal);
        Assert.Contains($"each one child given the contract's {EventsCatalog.Find("events.read")!.TimeoutMs / 1000} seconds", page, StringComparison.Ordinal);
        Assert.Contains(
            $"| `Dispatcher:EventsCadenceSeconds` | `{defaults.EventsCadenceSeconds}` | {DispatcherOptions.MinimumEventsCadenceSeconds}..{DispatcherOptions.MaximumEventsCadenceSeconds} |",
            page,
            StringComparison.Ordinal);
        Assert.Contains($"`{JournalKinds.EventsGapObserved}`", page, StringComparison.Ordinal);
        Assert.Contains($"`{JournalKinds.EventsRead}`", page, StringComparison.Ordinal);
        Assert.Contains($"`{EventReader.ResultInvalid}`", page, StringComparison.Ordinal);
        Assert.Contains("within the shorter of two cadences and `Inbound:LookbackSeconds`, and never before that first success", page, StringComparison.Ordinal);
        Assert.Contains($"| `{Jason.Runtime.Dispatch.InboundSkipCodes.PluginReadsEvents}` |", Flattened(Read("inbound-sync.md")), StringComparison.Ordinal);
        var inbound = Flattened(Read("inbound-sync.md"));
        Assert.Contains("started within the shorter of two `Dispatcher:EventsCadenceSeconds` and `Inbound:LookbackSeconds`", inbound, StringComparison.Ordinal);
        Assert.Contains("a look-back of 0 never leaves one at all", inbound, StringComparison.Ordinal);
        Assert.DoesNotContain("two cadences are well inside the look-back", inbound, StringComparison.Ordinal);
    }

    /// <summary>What reads an account sooner than its wait: a signal, and a reload that changed its plugin, by each operation that makes one.</summary>
    [Fact]
    public void The_page_says_which_changes_of_a_plugin_have_its_accounts_read_again()
    {
        var page = Flattened(Read("events.md"));

        Assert.Contains($"never sooner than {EventSchedule.SignalFloorSeconds} seconds after its last read started", page, StringComparison.Ordinal);
        Assert.Contains("one whose settings under `Plugins:Config`, grants, package or status are not what they were", page, StringComparison.Ordinal);
        foreach (var operation in new[] { Operations.PluginSetConfig, Operations.PluginUnsetConfig, Operations.PluginGrant, Operations.PluginRevoke, Operations.RouteSet, Operations.RouteUnset, Operations.PluginReload })
        {
            Assert.Contains($"`{operation}`", page, StringComparison.Ordinal);
        }

        Assert.Contains("A reload that finds every plugin as it was signals nothing", page, StringComparison.Ordinal);
    }

    /// <summary>The other thing that reads an account sooner: a call of it that succeeded, for the one failure it answers, and no oftener than the cadence.</summary>
    [Fact]
    public void The_page_says_which_failure_a_successful_call_answers_and_how_often()
    {
        var page = Flattened(Read("events.md"));

        Assert.Contains($"where that account's last read failed `{EventReader.Unauthorized}`", page, StringComparison.Ordinal);
        Assert.Contains("this asks for one read a cadence at most", page, StringComparison.Ordinal);
        Assert.Contains("A success inside the cadence is kept until then", page, StringComparison.Ordinal);
        Assert.Contains(EventsCatalog.Find("events.read")!.FailureCodes, code => code.Code == EventReader.Unauthorized);
    }

    /// <summary>
    /// The sections on a span read again and on the record of the accounts, held to the bounds, the codes, the line and the
    /// numbers the service decides them by: a page that drifted would have a person ask for a span the runtime refuses, or
    /// read a record that does not say what it says.
    /// </summary>
    [Fact]
    public void The_span_and_the_record_sections_state_their_bounds_and_codes_by_the_service_s_own_numbers()
    {
        var page = Flattened(Read("events.md"));

        Assert.Contains($"`from` at most {EventsService.BackfillDays} days back (`too_old`)", page, StringComparison.Ordinal);
        Assert.Contains("`from` must come before `to` (`not_after_from`), `to` no later than now (`in_the_future`)", page, StringComparison.Ordinal);
        Assert.Contains($"At most {EventsService.MaxPending} spans of one account wait at once", page, StringComparison.Ordinal);
        Assert.Contains("`event_backfill_limit`", page, StringComparison.Ordinal);
        Assert.Contains("`event_source_not_found`", page, StringComparison.Ordinal);
        Assert.Contains("`event_source_unbound`", page, StringComparison.Ordinal);
        Assert.Contains($"`{JournalKinds.EventsBackfillRequested}`", page, StringComparison.Ordinal);
        Assert.Contains($"with `mode` `{EventSchedule.Word(EventReadMode.Backfill)}`", page, StringComparison.Ordinal);
        Assert.Contains($"up to {EventSchedule.PagesPerRead} pages a read", page, StringComparison.Ordinal);
        Assert.Contains("its ten newest spans asked for again", page, StringComparison.Ordinal);
        Assert.Contains("forgotten again with nothing new stored since the last start, it is a failure that may pass", page, StringComparison.Ordinal);
        Assert.Equal(10, EventsService.RecentBackfills);
        Assert.DoesNotContain("Reading a range again, a record of the sources", page, StringComparison.Ordinal);
        Assert.Contains($"never sooner than {EventSchedule.SignalFloorSeconds} seconds after its last read started", page, StringComparison.Ordinal);
        Assert.Contains("and `signaled`, whether a signal had come since the last read started", page, StringComparison.Ordinal);
        Assert.Contains("A span waits while any account's own read is due, a read that stopped with more among them", page, StringComparison.Ordinal);
        Assert.Contains("the latest span its own reading skipped — it stays there once a span asked for again has read it", page, StringComparison.Ordinal);
        Assert.Contains("no actor, no reason, nothing a webhook carried", page, StringComparison.Ordinal);
        Assert.DoesNotContain("No operation of the Runtime API brings an account's next read forward", page, StringComparison.Ordinal);
    }

    /// <summary>The contracts' package says there is a third family, and that the events read is the one read that pages by a cursor.</summary>
    [Fact]
    public void The_contracts_readme_names_the_third_family_and_the_cursor()
    {
        var readme = Flattened(File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "contracts", "README.md")));

        Assert.Contains("events/<name>.json", readme, StringComparison.Ordinal);
        Assert.Contains("## The events contract", readme, StringComparison.Ordinal);
        Assert.Contains("[`events/events.read.json`](events/events.read.md)", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("There are no cursors in this version:", readme, StringComparison.Ordinal);
    }

    private static int Max(JsonObject schema, string property, string keyword) =>
        (int)schema["properties"]![property]![keyword]!;

    private static string Read(string page) => File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", page));

    private static string Flattened(string text) => Whitespace().Replace(text, " ");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
