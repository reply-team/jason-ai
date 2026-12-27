using System.Reflection;
using Jason.Cli.Doctor;
using Jason.Contracts.Journal;
using Jason.Runtime.Journal;

namespace Jason.Runtime.Tests.Journal;

/// <summary>
/// Every kind of journal entry the runtime writes has been decided: either it carries values, and the text that says
/// what <c>jason doctor --include-journal</c> adds names them, or it carries only metadata. The flag carries the
/// journal's entries whole, so a kind nobody decided is a value that could leave the machine without the warning
/// naming it. A new kind fails here, naming itself, until it is placed in one list or the other.
/// </summary>
/// <remarks>
/// The lists are a decision made by reading what each kind's entries hold. This test does not read the places that
/// write them: it holds the decision to exist for every kind and to quote the words the bundle itself says.
/// </remarks>
public sealed class JournalKindInventoryTests
{
    /// <summary>The kinds whose entries hold values, each with the words of <see cref="DoctorComposer.JournalCarries"/> that name them.</summary>
    internal static readonly Dictionary<string, string> CarriesValues = new(StringComparer.Ordinal)
    {
        [JournalKinds.CampaignCreated] = "campaign names and fields as they changed",
        [JournalKinds.CampaignUpdated] = "campaign names and fields as they changed",
        [JournalKinds.ProjectCreated] = "project names as they changed",
        [JournalKinds.ProjectUpdated] = "project names as they changed",
        [JournalKinds.ProjectLinked] = "the folders a project link recorded",
        [JournalKinds.ContextUpdated] = "campaign and work-item contexts as they changed",
        [JournalKinds.WorkItemContextUpdated] = "campaign and work-item contexts as they changed",
        [JournalKinds.WorkItemUpdated] = "result formats",
        [JournalKinds.SuppressionAdded] = "the addresses and numbers put on or taken off the do-not-contact register",
        [JournalKinds.SuppressionRemoved] = "the addresses and numbers put on or taken off the do-not-contact register",
        [JournalKinds.RoutesUpdated] = "the accounts a campaign's routes and the global routes bind",
        [JournalKinds.GlobalRoutesUpdated] = "the accounts a campaign's routes and the global routes bind",
        [JournalKinds.PluginGrantsUpdated] = "the grants people gave plugins: hosts, programs, variable names, API families, directories and journal kinds",
        [JournalKinds.DecisionAnswered] = "the options decisions were answered with",
        [JournalKinds.WorkItemFailed] = "the errors attempts ended with",
        [JournalKinds.ExternalIdPinned] = "provider identifiers",
        [JournalKinds.ExternalIdDiverged] = "provider identifiers",
        [JournalKinds.InboundReplyObserved] = "provider identifiers",
        [JournalKinds.ProviderEventObserved] = "provider identifiers",
        [JournalKinds.ProviderSendObserved] = "provider identifiers",
        [JournalKinds.ReplyClassified] = "the verdicts roles recorded on replies and the decisions whose answers they carry, and the standing approvals people set: their categories, reactions, goals and limits",
        [JournalKinds.StandingApprovalSet] = "the verdicts roles recorded on replies and the decisions whose answers they carry, and the standing approvals people set: their categories, reactions, goals and limits",
        [JournalKinds.StandingApprovalUnset] = "the verdicts roles recorded on replies and the decisions whose answers they carry, and the standing approvals people set: their categories, reactions, goals and limits",
        [JournalKinds.ApprovalStandingApplied] = "the verdicts roles recorded on replies and the decisions whose answers they carry, and the standing approvals people set: their categories, reactions, goals and limits",
        [JournalKinds.MessageSentObserved] = "provider identifiers",
        [JournalKinds.MessageBounceObserved] = "provider identifiers",
        [JournalKinds.MessageUnsentObserved] = "provider identifiers",
        [JournalKinds.ProviderBlocked] = "provider identifiers",
        [JournalKinds.FeedbackSent] = "provider identifiers",
        [JournalKinds.ExternalEffectReported] = "the effect, tool and operation a report names",
        [JournalKinds.NotificationSent] = "the failure text and receipts notification channels reported",
        [JournalKinds.NotificationTested] = "the failure text and receipts notification channels reported",
    };

    /// <summary>
    /// The kinds whose entries hold only metadata: ids, counts, statuses, attempt numbers, moments, codes, sizes and
    /// hashes, the names of fields that changed, the names of roles, profiles and plugins, the keys of named
    /// preferences — whose values the chronicle never holds — and a setting's path with whether a channel was on, or with the
    /// names of a notification binding's properties and never their values; and the keys of plugin settings, each a
    /// manifest's own word for a setting it declares, with whether it holds a value and whether a destination shaped the
    /// key written — never the value, its size or its hash, and never a key a destination shaped, which holds a person's text.
    /// </summary>
    /// <remarks>
    /// <c>external_id_origin</c> is keyed like the pin it follows, by plugin and kind, and its value is one of two words,
    /// <c>found</c> or <c>created</c>: a vocabulary, never an identifier or anything about a person.
    /// <c>profile_created</c> also carries two strings its author wrote. <c>program</c> is a path: machine configuration
    /// rather than anything about a person, covered by the bundle's rewrites of the home directory and the account's names
    /// where it lies under home, and accepted as it is where it does not. <c>host_version_verified</c> is a version, held to
    /// a version's shape when it is written, by a profile's author to say which host read it.
    /// </remarks>
    private static readonly HashSet<string> MetadataOnly = new(StringComparer.Ordinal)
    {
        JournalKinds.CampaignStarted,
        JournalKinds.CampaignPaused,
        JournalKinds.CampaignArchived,
        JournalKinds.ContactsAdded,
        JournalKinds.ContactsRemoved,
        JournalKinds.ContactsFinished,
        JournalKinds.ContactsContinued,
        JournalKinds.ContactsReopened,
        JournalKinds.ContactsPaused,
        JournalKinds.ContactCreated,
        JournalKinds.ContactUpdated,
        JournalKinds.ContactArchived,
        JournalKinds.WorkItemCreated,
        JournalKinds.WorkItemScheduled,
        JournalKinds.WorkItemProcessing,
        JournalKinds.WorkItemSucceeded,
        JournalKinds.WorkItemCancelled,
        JournalKinds.WorkItemExpired,
        JournalKinds.WorkItemReleased,
        JournalKinds.WorkItemAwaitingApproval,
        JournalKinds.ApprovalRequested,
        JournalKinds.ApprovalApproved,
        JournalKinds.ApprovalRejected,
        JournalKinds.ApprovalSuperseded,
        JournalKinds.ApprovalCancelled,
        JournalKinds.ApprovalAutomaticApplied,
        JournalKinds.WorkItemReopened,
        JournalKinds.WorkItemWaiting,
        JournalKinds.WorkItemResumed,
        JournalKinds.WorkItemReviewed,
        JournalKinds.RoleAdded,
        JournalKinds.RoleUpdated,
        JournalKinds.RoleNoteSet,
        JournalKinds.ProfileCreated,
        JournalKinds.ProfileRevised,
        JournalKinds.ProfileDisabled,
        JournalKinds.ProfileEnabled,
        JournalKinds.DefaultProfileUpdated,
        JournalKinds.NotificationChannelUpdated,
        JournalKinds.NotificationChannelNamed,
        JournalKinds.PluginsReloaded,
        JournalKinds.PluginConfigUpdated,
        JournalKinds.ExternalIdOrigin,
        JournalKinds.DecisionRaised,
        JournalKinds.DecisionCancelled,
        JournalKinds.EventsRead,
        JournalKinds.EventsGapObserved,
        JournalKinds.EventsBackfillRequested,
        JournalKinds.ProviderBlockCleared,
        JournalKinds.AudienceReserveLow,
        JournalKinds.AudienceReserveRecovered,
        JournalKinds.AudiencePeopleLanded,
        JournalKinds.AudienceSearchEnded,
        JournalKinds.AudienceSearchHeld,
        JournalKinds.PreferenceSet,
        JournalKinds.PreferenceUnset,
        JournalKinds.SubscriptionFailed,
        JournalKinds.SubscriptionCursorRewound,
        JournalKinds.LaunchLimitLifted,
        JournalKinds.ReviewRequested,
    };

    /// <summary>
    /// What every entry can hold whatever its kind — who it says acted and why — and what the entries people and agents
    /// append under kinds of their own hold. No list of the runtime's kinds can name these, so the text has to.
    /// </summary>
    private static readonly string[] EveryEntry =
    [
        "entries people and agents wrote themselves",
        "the names actors gave",
        "the reasons they typed",
    ];

    [Fact]
    [Critical(Family.S4, "doctor's journal classes cover every kind")]
    public void Every_kind_the_runtime_writes_is_decided_once_and_a_kind_that_carries_values_is_named_by_the_bundles_words()
    {
        var defined = typeof(JournalKinds)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);

        // A kind the runtime declares and does not reserve is one journal.append would let anybody write as if the
        // runtime had, and one it reserves and does not declare is one no code of its own writes.
        var unreserved = defined.Except(JournalKinds.Reserved).Order(StringComparer.Ordinal).ToList();
        var undeclared = JournalKinds.Reserved.Except(defined).Order(StringComparer.Ordinal).ToList();
        Assert.True(
            unreserved.Count == 0 && undeclared.Count == 0,
            $"The declared kinds and the reserved ones differ: declared and not reserved: {string.Join(", ", unreserved)}; reserved and not declared: {string.Join(", ", undeclared)}");

        var undecided = defined.Where(kind => !CarriesValues.ContainsKey(kind) && !MetadataOnly.Contains(kind)).Order(StringComparer.Ordinal).ToList();
        Assert.True(
            undecided.Count == 0,
            $"{undecided.Count} journal kind(s) are in neither list; decide whether each carries values (and which words of the bundle's warning name them) or only metadata: {string.Join(", ", undecided)}");

        var twice = CarriesValues.Keys.Where(MetadataOnly.Contains).Order(StringComparer.Ordinal).ToList();
        Assert.True(twice.Count == 0, $"{twice.Count} journal kind(s) are in both lists: {string.Join(", ", twice)}");

        var unnamed = CarriesValues
            .Where(pair => !DoctorComposer.JournalCarries.Contains(pair.Value, StringComparison.Ordinal))
            .Select(pair => $"{pair.Key}: \"{pair.Value}\"")
            .Concat(EveryEntry.Where(words => !DoctorComposer.JournalCarries.Contains(words, StringComparison.Ordinal)).Select(words => $"every entry: \"{words}\""))
            .ToList();
        Assert.True(
            unnamed.Count == 0,
            $"What the journal flag adds does not say what {unnamed.Count} carrier(s) hold:{Environment.NewLine}{string.Join(Environment.NewLine, unnamed)}");
    }

    /// <summary>
    /// Every kind the runtime reserves is published under <c>docs/contracts/journal/</c>, and every document there is of
    /// a kind the runtime reserves. A kind written without its document is a line nobody outside can read by its
    /// contract; a document without a writer promises lines that never come.
    /// </summary>
    [Fact]
    public void Every_reserved_kind_has_its_document_and_every_document_is_of_a_reserved_kind()
    {
        var published = JournalKindCatalog.Kinds.ToHashSet(StringComparer.Ordinal);

        var undocumented = JournalKinds.Reserved.Except(published).Order(StringComparer.Ordinal).ToList();
        var unwritten = published.Except(JournalKinds.Reserved).Order(StringComparer.Ordinal).ToList();

        Assert.True(
            undocumented.Count == 0,
            $"{undocumented.Count} reserved kind(s) have no document under docs/contracts/journal/: {string.Join(", ", undocumented)}");
        Assert.True(
            unwritten.Count == 0,
            $"{unwritten.Count} document(s) under docs/contracts/journal/ name a kind the runtime does not reserve: {string.Join(", ", unwritten)}");
    }
}
