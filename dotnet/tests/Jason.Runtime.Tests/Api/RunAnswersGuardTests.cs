using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Runtime.Api;
using Jason.Runtime.Approvals;
using Jason.Runtime.Dispatch;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Tests.Journal;
using Microsoft.AspNetCore.Routing;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// What the runtime comes to answer a run out of its store is answered in the plain form of a message, an address and a
/// name (<see cref="PlainValues"/>), or is on the list of what is answered as it is stored, by decision
/// (<see cref="RunAnswerPlaces"/>). Every operation the runtime maps is asked over one store that holds such values under
/// two marks, and each place an answer holds one in is looked up in the two lists; every text the two conversation reads'
/// contracts publish, and every text of a launched run's envelope, is on one of them; every canonical operation says whether
/// its result takes the form; and so does every kind of journal line that carries a value.
/// </summary>
public class RunAnswersGuardTests
{
    /// <summary>
    /// The requests a run may send, at least one of each operation, in the order they are sent, each over the world the ones
    /// before it left: what it is asked with, and the code it is refused with where this world, which has no provider and no
    /// UI, refuses it. The ones a run is refused altogether (<see cref="InsideARun.Refusing"/>) are not here. A refusal says
    /// nothing of the answer a provider would have given: what <c>contact.threads</c> and <c>contact.thread</c> read is
    /// answered as it is stored, by decision, and stands on that list by the operation's name. The others that need a
    /// provider answer about the account, its senders and an audience, and the rest hold no message, address or name of a
    /// letter.
    /// </summary>
    private static readonly (string Operation, Func<RunAnswersWorld, object> Request, string? Refusal)[] Requests =
    [
        (Operations.SystemInfo, _ => new { }, null),

        // The reads first, while the store is as it was seeded.
        (Operations.WorkItemGet, world => new { work_item_id = world.Read, include_snapshots = true }, null),
        (Operations.WorkItemGet, world => new { work_item_id = world.Listed }, null),
        (Operations.WorkItemGet, world => new { work_item_id = world.Refused, include_snapshots = true }, null),
        (Operations.WorkItemGet, world => new { work_item_id = world.ListRefused, include_snapshots = true }, null),
        (Operations.WorkItemGet, world => new { work_item_id = world.Rooted }, null),
        (Operations.WorkItemGet, world => new { work_item_id = world.Failed, include_snapshots = true }, null),
        (Operations.WorkItemGet, world => new { work_item_id = world.Reply, include_snapshots = true }, null),
        (Operations.WorkItemList, world => new { campaign_id = world.Campaign }, null),
        (Operations.WorkItemCount, world => new { campaign_id = world.Campaign }, null),
        (Operations.JournalList, _ => new { limit = 1000 }, null),
        (Operations.JournalKinds, _ => new { limit = 1000 }, null),
        (Operations.SuppressionList, _ => new { }, null),
        (Operations.ContactGet, world => new { contact_id = world.Ingrid }, null),
        (Operations.ContactList, _ => new { }, null),
        (Operations.ContactList, world => new { read = world.Read }, null),

        // Refused here for want of a provider: what the next two read at one is answered as it is stored, by decision.
        (Operations.ContactThreads, world => new { contact_id = world.Ingrid }, "contact_not_linked"),
        (Operations.ContactThread, world => new { contact_id = world.Ingrid, thread_id = "501" }, "contact_not_linked"),

        (Operations.CampaignGet, world => new { campaign_id = world.Campaign }, null),
        (Operations.CampaignList, _ => new { }, null),
        (Operations.CampaignListContacts, world => new { campaign_id = world.Campaign }, null),
        (Operations.CampaignSummary, world => new { campaign_ids = new[] { world.Campaign } }, null),
        (Operations.CampaignActivity, world => new { campaign_ids = new[] { world.Campaign }, since = "2026-10-01T00:00:00Z", until = "2026-10-17T00:00:00Z" }, null),
        (Operations.CampaignActivityByPeriod, world => new { campaign_ids = new[] { world.Campaign }, count = "replied", period = "day", since = "2026-10-10T00:00:00Z", until = "2026-10-17T00:00:00Z" }, null),
        (Operations.CampaignAudience, world => new { campaign_id = world.Campaign }, null),
        (Operations.ProjectGet, world => new { project_id = world.Project }, null),
        (Operations.ProjectList, _ => new { }, null),
        (Operations.PreferenceList, _ => new { }, null),
        (Operations.ApprovalGet, world => new { approval_id = world.Approval }, null),
        (Operations.ApprovalGet, world => new { approval_id = world.ReplyApproval }, null),
        (Operations.ApprovalList, _ => new { }, null),
        (Operations.ApprovalListStanding, world => new { campaign_id = world.Campaign }, null),
        (Operations.BlockGet, world => new { block_id = world.Block }, null),
        (Operations.BlockList, _ => new { }, null),
        (Operations.LaunchesList, _ => new { }, null),
        (Operations.DecisionGet, world => new { decision_id = world.Decision }, null),
        (Operations.DecisionList, _ => new { }, null),
        (Operations.ReportGet, world => new { report_id = world.Report }, null),
        (Operations.ReportList, _ => new { }, null),
        (Operations.ReplyCount, world => new { campaign_ids = new[] { world.Campaign }, since = "2026-10-01T00:00:00Z", until = "2026-10-17T00:00:00Z" }, null),
        (Operations.RoleList, _ => new { }, null),
        (Operations.RoleNoteGet, world => new { campaign_id = world.Campaign, role = "planner" }, null),
        (Operations.RoleNoteList, world => new { campaign_id = world.Campaign }, null),
        (Operations.ProfileList, _ => new { }, null),
        (Operations.ProfileGet, _ => new { name = "night-shift" }, "profile_not_found"),
        (Operations.PluginList, _ => new { }, null),
        (Operations.PluginValidate, _ => new { path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", "ntfy") }, null),
        (Operations.RouteList, _ => new { }, null),
        (Operations.RouteResolve, world => new { campaign_id = world.Campaign, operation = "conversation.get" }, "no_route"),
        (Operations.OperationDescribe, world => new { campaign_id = world.Campaign, operation = "conversation.get" }, "no_route"),
        (Operations.EventsSources, _ => new { }, null),
        (Operations.SubscriptionList, _ => new { }, null),
        (Operations.SubscriptionRuns, _ => new { kind = "workitem_failed" }, null),
        (Operations.UiTokens, _ => new { }, null),
        (Operations.AudiencePreview, world => new { campaign_id = world.Campaign, definition = new { } }, "no_route"),
        (Operations.AudienceFilterValues, world => new { campaign_id = world.Campaign, filter = "industry", limit = 10 }, "no_route"),
        (Operations.AudienceAvailability, world => new { campaign_id = world.Campaign }, "no_route"),
        (Operations.SenderList, world => new { campaign_id = world.Campaign, owners = "own" }, "no_route"),
        (Operations.FeedbackPreview, _ => new { kind = "idea", title = "A dark theme", text = "A dark theme for the desktop." }, null),

        // What answers with a work item, a line or an entry it wrote or found.
        (Operations.WorkItemCreate, world => world.ReadRequest, null),
        (Operations.WorkItemReview, world => new { work_item_id = world.Send, review_hash = world.SendHash, result = "passed", actor = Run(world) }, null),
        (Operations.WorkItemUpdate, world => new { work_item_id = world.Send, priority = 5, actor = Run(world) }, null),
        (Operations.WorkItemCancel, world => new { work_item_id = world.Send, actor = Run(world) }, null),
        (Operations.WorkItemHeartbeat, world => new { work_item_id = world.Running, attempt_id = world.Attempt }, null),
        (Operations.WorkItemSetResult, world => new { work_item_id = world.Running, attempt_id = world.Attempt, result = new { summary = "half" } }, null),
        (Operations.DecisionRaise, world => new { work_item_id = world.Running, attempt_id = world.Attempt, question = "Two letters or three?" }, null),
        (Operations.ReplyRecord, world => world.Verdict(RunAnswersWorld.MarkedMessage), null),
        (Operations.JournalAppend, world => new { campaign_id = world.Campaign, kind = "observation", @new = new { seen = "one reply" } }, null),
        (Operations.SuppressionAdd, _ => new { channel = "email", value = RunAnswersWorld.MarkedAddress }, null),
        (Operations.SuppressionRemove, world => new { entry_id = world.Entry, reason = "a mistake" }, null),
        (Operations.SuppressionAdd, world => new { read = world.Read }, null),
        (Operations.SuppressionRemove, _ => new { channel = "email", value = RunAnswersWorld.MarkedAddress, reason = "a mistake" }, null),
        (Operations.WorkItemComplete, world => new { work_item_id = world.Running, attempt_id = world.Attempt, status = "succeeded", result = new { summary = "done" } }, null),
        (Operations.WorkItemWait, world => new { work_item_id = world.Waits, attempt_id = world.WaitsAttempt, until = RunAnswersWorld.Nine.AddDays(1) }, null),
        (Operations.WorkItemResume, world => new { work_item_id = world.Waits, actor = Run(world), reason = "the news came early" }, null),

        // The rest of what a run may write.
        (Operations.ContactCreate, _ => new { first_name = "Barbara" }, null),
        (Operations.ContactUpdate, world => new { contact_id = world.Grace, title = "Rear Admiral" }, null),
        (Operations.CampaignCreate, _ => new { name = "Winter outreach" }, null),
        (Operations.CampaignUpdate, world => new { campaign_id = world.Spare, name = "Spring, again" }, null),
        (Operations.CampaignUpdateContext, world => new { campaign_id = world.Spare, set = new { tone = "plain" } }, null),
        (Operations.CampaignAddContacts, world => new { campaign_id = world.Campaign, contacts = new[] { new { contact_id = world.Grace } } }, null),
        (Operations.CampaignFinishContacts, world => new { campaign_id = world.Campaign, contact_ids = new[] { world.Grace }, reason = "No answer." }, null),
        (Operations.CampaignContinueContacts, world => new { campaign_id = world.Campaign, contact_ids = new[] { world.Ingrid }, reason = "Back again." }, null),
        (Operations.CampaignReopenContacts, world => new { campaign_id = world.Campaign, contact_ids = new[] { world.Grace }, actor = Run(world) }, "decided_inside_a_run"),
        (Operations.CampaignRemoveContacts, world => new { campaign_id = world.Campaign, contact_ids = new[] { world.Grace } }, null),
        (Operations.ReportSubmit, world => new { effect = "email_sent", tool = "some-other-cli", summary = "Sent by hand.", actor = Run(world) }, null),
        (Operations.RoleNoteSet, world => new { campaign_id = world.Campaign, role = "planner", note = new { plan = "three letters" } }, null),
        (Operations.ProjectCreate, _ => new { name = "Soluna" }, null),
        (Operations.ProjectUpdate, world => new { project_id = world.Project, name = "Fjordline Nordic" }, null),
        (Operations.ProjectLink, world => new { project_id = world.Project, path = Path.Combine(world.Api.Paths.Root, "nowhere") }, "validation_failed"),
        (Operations.RouteSet, world => new { campaign_id = world.Spare, plugin = "mailbox" }, "validation_failed"),
        (Operations.RouteUnset, world => new { campaign_id = world.Spare }, null),
        (Operations.EventsSignal, world => new { source = world.Source }, "event_source_unbound"),
        (Operations.EventsBackfill, world => new { source = world.Source, from = "2026-10-01T00:00:00Z", to = "2026-10-02T00:00:00Z" }, "event_source_unbound"),
        (Operations.UiOpen, _ => new { }, "ui_not_installed"),
        (Operations.UiRevoke, _ => new { all = true }, null),
        (Operations.CampaignPause, world => new { campaign_id = world.Campaign }, null),
        (Operations.ContactArchive, world => new { contact_id = world.Ingrid }, null),
        (Operations.CampaignArchive, world => new { campaign_id = world.Spare }, null),
    ];

    /// <summary>The operations whose answer, over this store, holds one of the values as it is stored where nobody's run asks.</summary>
    private static readonly string[] AnswerOne =
    [
        Operations.ApprovalGet,
        Operations.CampaignListContacts,
        Operations.ContactGet,
        Operations.ContactList,
        Operations.JournalList,
        Operations.ReplyRecord,
        Operations.SuppressionAdd,
        Operations.SuppressionList,
        Operations.SuppressionRemove,
        Operations.WorkItemCreate,
        Operations.WorkItemGet,
    ];

    /// <summary>
    /// How it knows: it asks. Every operation the runtime maps, but the ones a run is refused, is sent from inside a run and,
    /// over a store of its own, from outside one. An operation with no request here fails, naming itself. One whose answer
    /// to the run holds the mark fails, and says that answer. One that comes to answer the mark to everybody else fails
    /// until it is named above, and one named above that answers it to nobody fails too, so a request that no longer
    /// reaches the store cannot pass for a plain answer. The two lists of places are held the same way, both ways round: a
    /// place that answers everybody else the mark is on the plain list, one that answers a run the other mark is on the list
    /// of what is answered as it is stored, and neither list names a place no answer here holds.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "a new answer that hands a run a value as it is stored")]
    public async Task Every_operation_is_asked_and_none_answers_a_run_a_value_as_it_is_stored()
    {
        await using var ofTheRun = await RunAnswersWorld.StartAsync();
        await using var ofAnybody = await RunAnswersWorld.StartAsync();

        var mapped = ofTheRun.Api.Resolve<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText!)
            .Where(route => route.StartsWith(Operations.Route(string.Empty), StringComparison.Ordinal) && route != Streams.JournalRoute)
            .Select(route => route[Operations.Route(string.Empty).Length..])
            .Except(InsideARun.Refusing, StringComparer.Ordinal)
            .ToList();
        var asked = Requests.Select(request => request.Operation).ToList();
        Assert.True(mapped.Count > 0 && !mapped.Except(asked, StringComparer.Ordinal).Any(), $"Say here how a run asks: {string.Join(", ", mapped.Except(asked, StringComparer.Ordinal))}.");
        Assert.True(!asked.Except(mapped, StringComparer.Ordinal).Any(), $"Asked here, and no operation a run may send: {string.Join(", ", asked.Except(mapped, StringComparer.Ordinal))}.");

        var asStored = new List<string>();
        var toEverybody = new List<string>();
        var unexpected = new List<string>();
        var plain = new HashSet<string>(StringComparer.Ordinal);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (operation, request, refusal) in Requests)
        {
            var (inside, answer) = await ofTheRun.AskAsync(operation, request(ofTheRun), insideARun: true);
            var (outside, whole) = await ofAnybody.AskAsync(operation, request(ofAnybody), insideARun: false);

            // A reopen is refused to a run that carries no answered question, and is a person's to ask otherwise.
            if (Code(inside, answer) != refusal || (Code(outside, whole) != refusal && operation != Operations.CampaignReopenContacts))
            {
                unexpected.Add($"{operation}: {(int)inside} {answer} | {(int)outside} {whole}");
            }

            if (answer.Contains(RunAnswersWorld.Mark, StringComparison.OrdinalIgnoreCase))
            {
                asStored.Add($"{operation}: {answer}");
            }

            if (whole.Contains(RunAnswersWorld.Mark, StringComparison.OrdinalIgnoreCase))
            {
                toEverybody.Add(operation);
            }

            plain.UnionWith(RunAnswerPlaces.Holding(RunAnswersWorld.Mark, operation, JsonNode.Parse(whole)));
            kept.UnionWith(RunAnswerPlaces.Holding(RunAnswersWorld.Kept, operation, JsonNode.Parse(answer)));
        }

        Assert.True(asStored.Count == 0, $"Answered to a run as it is stored, and not through PlainValues:\n{string.Join("\n", asStored)}");
        Assert.True(unexpected.Count == 0, $"Answered otherwise than written here:\n{string.Join("\n", unexpected)}");
        Assert.Equal(AnswerOne, toEverybody.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

        var refused = Requests.Where(request => request.Refusal is not null).Select(request => request.Operation).ToList();
        Same("answered plainly", RunAnswerPlaces.Plain.Keys.Where(OfAnAnswer), plain);
        Same("answered as it is stored", RunAnswerPlaces.Stored.Where(OfAnAnswer).Except(refused, StringComparer.Ordinal), kept);
        Assert.Equal([Operations.ContactThread, Operations.ContactThreads], RunAnswerPlaces.Stored.Intersect(refused, StringComparer.Ordinal).Order(StringComparer.Ordinal));

        static bool OfAnAnswer(string place) => !place.StartsWith(RunAnswerPlaces.Envelope, StringComparison.Ordinal);
    }

    /// <summary>
    /// How it knows: it walks the two contracts' output schemas. A text they publish, any string that is neither a moment nor
    /// one of a closed set of words, is on one of the two lists, and no list names one they do not publish. What each list
    /// says of it is held over the store, by the test above.
    /// </summary>
    [Theory]
    [InlineData("conversation.get")]
    [InlineData("conversation.list")]
    [Critical(Family.R3, "a text a conversation read's contract gains says whether it takes the plain form")]
    public void Every_text_a_conversation_read_publishes_says_whether_it_takes_the_plain_form(string operation) =>
        Same(
            "published by the contract",
            OnEitherList($"{operation}: "),
            Published(OperationCatalog.Find(operation)!.OutputSchema, string.Empty).Select(path => $"{operation}: {path}"));

    /// <summary>
    /// How it knows: it walks the envelope's own type, and in the place of its context the three briefs the runtime writes
    /// itself, a responder's, the critic's of a send and a manager's, each asked of what composes it, the responder's as it
    /// is created and as a further reply leaves it. The context of any other work is its writer's.
    /// </summary>
    [Fact]
    [Critical(Family.R3, "a text a run's envelope gains says whether it takes the plain form")]
    public void Every_text_of_a_launched_run_s_envelope_says_whether_it_takes_the_plain_form()
    {
        const string Moved = "2026-10-15T07:41:09.000Z";
        var created = Responder.Brief("mailbox", "501", "email", "cnt_1", "wi_1", "jrn_1", Moved);
        JsonObject[] briefs =
        [
            created,
            Responder.FurtherBrief(created, "jrn_2", Moved),
            SendReview.Context("wi_1", "message.send"),
            ManagerCheckIn.Context(new ManagerCause(JournalKinds.WorkItemFailed, "jrn_1", "wi_1", "att_1", "dec_1", 1), requested: false),
        ];

        var texts = Written(typeof(LaunchEnvelope), string.Empty)
            .Except(["context"], StringComparer.Ordinal)
            .Concat(briefs.SelectMany(brief => Held(brief, "context")))
            .Select(path => RunAnswerPlaces.Envelope + path);
        Same("in the envelope", OnEitherList(RunAnswerPlaces.Envelope), texts);
    }

    private static IEnumerable<string> OnEitherList(string holder) =>
        RunAnswerPlaces.Plain.Keys.Concat(RunAnswerPlaces.Stored).Where(place => place.StartsWith(holder, StringComparison.Ordinal));

    /// <summary>Holds a list to what was found, and says what is missing on either side; no place is on the lists twice.</summary>
    private static void Same(string what, IEnumerable<string> listed, IEnumerable<string> found)
    {
        var (said, seen) = (listed.ToList(), found.Distinct(StringComparer.Ordinal).ToList());
        var (unsaid, unseen) = (seen.Except(said, StringComparer.Ordinal).ToList(), said.Except(seen, StringComparer.Ordinal).ToList());
        Assert.True(
            said.Distinct(StringComparer.Ordinal).Count() == said.Count && unsaid.Count == 0 && unseen.Count == 0,
            $"What is {what}. Say in RunAnswerPlaces whether each of these takes the plain form:\n{string.Join("\n", unsaid)}\nListed there, and not so:\n{string.Join("\n", unseen)}");
    }

    /// <summary>The texts a schema publishes, by their paths. The two schemas are closed and hold no choice: a keyword this does not follow fails, and is read here first.</summary>
    private static IEnumerable<string> Published(JsonObject schema, string path)
    {
        if (schema.ContainsKey("enum") || schema.ContainsKey("const"))
        {
            return [];
        }

        string[] unread = ["$ref", "anyOf", "oneOf", "allOf"];
        Assert.False(unread.Any(schema.ContainsKey), $"The schema at '{path}' holds a keyword this walk does not follow.");
        string[] types = schema["type"] switch
        {
            JsonArray several => [.. several.Select(type => (string)type!)],
            JsonValue one => [(string)one!],
            _ => [],
        };
        Assert.True(types.Length > 0, $"The schema at '{path}' says no type, so a text may stand there.");
        Assert.True(!types.Contains("object") || schema["additionalProperties"]?.ToJsonString() == "false", $"The object at '{path}' takes members its contract does not name.");

        string[] here = types.Contains("string") && (string?)schema["format"] != "date-time" ? [path] : [];
        var members = (schema["properties"] as JsonObject ?? []).SelectMany(member => Published(member.Value!.AsObject(), Join(path, member.Key)));
        var items = schema["items"] is JsonObject item ? Published(item, path + "[]") : [];
        return here.Concat(members).Concat(items);
    }

    /// <summary>The texts, and the documents, a type of the envelope is written with, by their paths.</summary>
    private static IEnumerable<string> Written(Type type, string path)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string) || typeof(JsonNode).IsAssignableFrom(type))
        {
            return [path];
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return Written(type.GetGenericArguments()[0], path + "[]");
        }

        if (type.IsPrimitive || type.IsEnum || type == typeof(DateTimeOffset))
        {
            return [];
        }

        Assert.True(type.Assembly == typeof(LaunchEnvelope).Assembly, $"The envelope holds a {type.Name} at '{path}', which this walk does not follow.");
        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(member => Written(member.PropertyType, Join(path, JsonNamingPolicy.SnakeCaseLower.ConvertName(member.Name))));
    }

    /// <summary>The texts of a brief, and the members it holds nothing in, by their paths.</summary>
    private static IEnumerable<string> Held(JsonNode? brief, string path) => brief switch
    {
        JsonObject members => members.SelectMany(member => Held(member.Value, Join(path, member.Key))),
        JsonArray items => items.SelectMany(item => Held(item, path + "[]")),
        JsonValue value when value.GetValueKind() is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => [],
        _ => [path],
    };

    private static string Join(string path, string member) => path.Length == 0 ? member : $"{path}.{member}";

    /// <summary>
    /// The canonical operations whose result is answered to a run as it is stored, each with what the texts in it are. The
    /// others take the plain form.
    /// </summary>
    private static readonly Dictionary<string, string> ResultsAsStored = new(StringComparer.Ordinal)
    {
        ["audience.availability"] = "the provider's own words about the account",
        ["audience.filter_values"] = "the provider's vocabulary",
        ["audience.preview"] = "the people a search found, as the provider's directory names them",
        ["audience.search"] = "the people a search found, who become contacts under these names and addresses",
        ["audience.search_cancel"] = "words of the contract",
        ["audience.search_status"] = "the people a search found, who become contacts under these names and addresses",
        ["campaign.activate"] = "identifiers of a campaign and words of the contract",
        ["campaign.create"] = "a campaign's identifier and the name it was given",
        ["campaign.enroll"] = "identifiers of contacts and words of the contract",
        ["campaign.get"] = "a campaign's identifier and name",
        ["campaign.pause"] = "identifiers of a campaign and words of the contract",
        ["contact.delete"] = "identifiers of contacts and words of the contract",
        ["contact.update"] = "identifiers of contacts and words of the contract",
        ["conversation.classify"] = "a thread's identifier and a category's name at the provider",
        ["conversation.close"] = "a thread's identifier",
        ["conversation.reopen"] = "a thread's identifier",
        ["conversation.reply"] = "a thread's identifier and the identifier of a message the account sent",
        ["engagement.summarize"] = "counts, and words of the contract",
        ["enrollment.list"] = "the names of the people enrolled, as they were enrolled",
        ["enrollment.stop"] = "identifiers of contacts and words of the contract",
        ["list_membership.add"] = "identifiers of contacts and words of the contract",
        ["message.cancel"] = "words of the contract",
        ["message.send"] = "the identifier of a message the account sent, and references to it",
        ["message.status"] = "the identifier and the text of a message the account sent, and the provider's words about it",
        ["optout.record"] = "identifiers of contacts and words of the contract",
        ["schedule.list"] = "the account's own schedules",
        ["sender.list"] = "the account's own senders",
        ["social_invitation.send"] = "identifiers of an invitation the account sent",
    };

    /// <summary>How it knows: a result the one place leaves alone comes back as the very one it was given. An operation published later is in neither set until somebody has read its result and said which.</summary>
    [Fact]
    [Critical(Family.R3, "a contract published later says whether its result takes the plain form")]
    public void Every_canonical_operation_says_whether_its_result_takes_the_plain_form()
    {
        var asStored = OperationCatalog.All.Select(contract => contract.Id).Where(id =>
        {
            var result = new JsonObject();
            return ReferenceEquals(result, PlainValues.Result(id, result));
        });

        Assert.Equal(ResultsAsStored.Keys.Order(StringComparer.Ordinal), asStored.Order(StringComparer.Ordinal));
        Assert.Equal(
            ["conversation.get", "conversation.list"],
            OperationCatalog.All.Select(contract => contract.Id).Except(ResultsAsStored.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The kinds of line that carry a value and are answered to a run as they are stored, by what the value is; the kinds
    /// whose lines hold only metadata are the inventory's (<see cref="JournalKindInventoryTests"/>).
    /// </summary>
    private static readonly Dictionary<string, string[]> LinesAsStored = new(StringComparer.Ordinal)
    {
        ["what a person or a role named or wrote here"] =
        [
            "campaign_created", "campaign_updated", "context_updated", "decision_answered", "external_effect_reported", "project_created", "project_linked", "project_updated",
            "standing_approval_set", "standing_approval_unset", "approval_standing_applied", "workitem_updated",
        ],
        ["a setting of this installation, or what a channel of it said"] =
            ["feedback_sent", "global_routes_updated", "notification_sent", "notification_tested", "plugin_grants_updated", "routes_updated"],
        ["the provider's identifier of a person, a campaign, a thread, an account or a message the account sent"] =
        [
            "external_id_diverged", "external_id_pinned", "inbound_reply_observed", "message_bounce_observed", "message_sent_observed", "message_unsent_observed",
            "provider_blocked", "provider_event_observed", "provider_send_observed",
        ],
        ["the code and the message an attempt ended with"] = ["workitem_failed"],
    };

    /// <summary>How it knows: a line the one place leaves alone comes back as the very one it was given. A kind published later that carries a value is in neither set until somebody has read its lines and said which.</summary>
    [Fact]
    [Critical(Family.R3, "a kind published later says whether its lines take the plain form")]
    public void Every_kind_of_line_that_carries_a_value_says_whether_it_takes_the_plain_form()
    {
        var asStored = JournalKindInventoryTests.CarriesValues.Keys.Where(kind =>
        {
            var line = new JournalEntryDto("jrn_1", DateTimeOffset.UnixEpoch, new ActorRef(ActorType.System, null), kind, null, null, null, "input", null, new JsonObject(), null);
            return ReferenceEquals(line, PlainValues.Of(line));
        });
        var said = LinesAsStored.Values.SelectMany(kinds => kinds).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(said, asStored.Order(StringComparer.Ordinal));
        Assert.Equal(
            ["reply_classified", "suppression_added", "suppression_removed", "workitem_context_updated"],
            JournalKindInventoryTests.CarriesValues.Keys.Except(said, StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    private static object Run(RunAnswersWorld world) => new { type = "attempt", id = world.Attempt };

    private static string? Code(HttpStatusCode status, string body) =>
        status == HttpStatusCode.OK ? null : JsonSerializer.Deserialize<ErrorResponse>(body, JasonJson.Options)!.Error.Code;
}
