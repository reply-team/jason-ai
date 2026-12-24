using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Runtime.Approvals;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Feedback;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// A person's word given from inside a run. The CLI says where it runs with one header, <c>Jason-Attempt</c>, whenever its
/// environment names the attempt it was launched for; the verbs that are a person's own word — the two decisions on an
/// approval, a standing approval set or taken back, an answer, a preference set or taken back, a campaign's send mode
/// and its start — refuse any request
/// that carries it, whatever actor the body claims, and record nothing. Every other verb reads past the header: the fenced
/// ones keep their attempt in the body, and the header is never their fence.
/// </summary>
public class InsideARunTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Nine = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The attempt the header names: none this runtime knows, since the runtime does not look it up.</summary>
    private const string HeaderAttempt = "att_01K7QN0000000000000000000R";

    private static readonly Dictionary<string, string> Inside = new() { ["Jason-Attempt"] = HeaderAttempt };

    /// <summary>The fixtures' own person, named as a person: the claim the header has to outweigh.</summary>
    private static readonly object Ada = new { type = "human", id = "ada" };

    public static TheoryData<string> PersonsVerbs =>
    [
        Operations.ApprovalApprove,
        Operations.ApprovalReject,
        Operations.ApprovalSetStanding,
        Operations.ApprovalUnsetStanding,
        Operations.DecisionAnswer,
        Operations.PreferenceSet,
        Operations.PreferenceUnset,
        Operations.CampaignSetSendMode,
        Operations.CampaignStart,
        Operations.LaunchesLift,
        Operations.CampaignReview,
        Operations.FeedbackSend,
    ];

    // Critical: a feedback item goes from inside a run, on no person's word.
    public static TheoryData<string> CriticalPersonsVerbs() =>
        CriticalRows.Mark(PersonsVerbs, Family.S2, data => data is [Operations.FeedbackSend]);

    /// <summary>
    /// The request is the one a person would send, naming the person; the header alone refuses it, before its actor is
    /// read, and nothing about the approval, the decision or the chronicle moves. Sent again without the header, it is
    /// answered as it always was, so the refusal is the header's and nothing else's.
    /// </summary>
    [Theory]
    [MemberData(nameof(CriticalPersonsVerbs))]
    public async Task A_persons_verb_sent_from_inside_a_run_is_refused_whatever_actor_it_names_and_changes_nothing(string operation)
    {
        await using var api = operation == Operations.FeedbackSend
            ? await FeedbackWorld.StartAsync(new FixedClock(Nine), Ct)
            : await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        var body = await ArrangeAsync(api, operation);
        var before = await StateAsync(api);

        var (status, text) = await api.PostAsync(operation, body, Inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"{operation} answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.False(error.Retryable);
        Assert.Equal(
            operation == Operations.CampaignStart
                ? $"This request comes from inside attempt `{HeaderAttempt}`. Starting a campaign, or resuming a paused one, is a person's own word, given outside any run: a role may pause a campaign and leaves its start to the person, or raises it as a decision."
                : operation == Operations.LaunchesLift
                ? $"This request comes from inside attempt `{HeaderAttempt}`. Lifting the daily limits of launches is a person's own word, given outside any run: a role leaves it to the person, or raises it as a decision."
                : operation == Operations.CampaignReview
                ? $"This request comes from inside attempt `{HeaderAttempt}`. Asking a campaign's manager for a review is a person's own word, given outside any run: a role leaves it to the cadence and the chronicle, or raises it as a decision."
                : operation == Operations.FeedbackSend
                ? $"This request comes from inside attempt `{HeaderAttempt}`. Sending feedback on Jason is a person's own word, given outside any run: the person reads the item and sends it from their own session."
                : $"This request comes from inside attempt `{HeaderAttempt}`. An approval, an answer, a preference or a campaign's send mode is a person's own word, given outside any run: leave it to the person (`jason approval list`, `jason decision list`) or raise it as a decision.",
            error.Message);
        Assert.Equal(before, await StateAsync(api));

        var (plain, plainText) = await api.PostAsync(operation, body, Ct);

        Assert.True(plain == HttpStatusCode.OK, $"{operation} without the header answered {(int)plain}: {plainText}");
        Assert.NotEqual(before, await StateAsync(api));
    }

    /// <summary>
    /// Any value refuses, and it is not checked against anything: presence is the fact. A body that names no person
    /// at all, or no approval the runtime has, is refused by the header first, so the caller learns the one thing that
    /// no repair of the body would change.
    /// </summary>
    [Theory]
    [InlineData("att_nothing-like-an-id")]
    [InlineData("x")]
    public async Task Any_value_refuses_before_the_body_is_read(string value)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));

        var (status, text) = await api.PostAsync(
            Operations.ApprovalApprove, new { approval_id = "apr_01K7QN0000000000000000000Z" }, new Dictionary<string, string> { ["Jason-Attempt"] = value }, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, text);
        Assert.Equal("decided_inside_a_run", JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error.Code);
    }

    /// <summary>
    /// The refusal stands before the body is read, so a body the runtime could not read at all is refused by the header
    /// and not answered as malformed: a body that reads checks no actor, so only one that cannot read tells where the
    /// check stands.
    /// </summary>
    [Theory]
    [MemberData(nameof(PersonsVerbs))]
    public async Task A_body_that_cannot_be_read_is_refused_by_the_header_first(string operation)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));

        var (status, text) = await api.PostRawAsync(operation, "{not json", Inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"{operation} answered {(int)status}: {text}");
        Assert.Equal("decided_inside_a_run", JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error.Code);
    }

    /// <summary>
    /// These and no more. A campaign's send mode is among them, since the claim releases sends in the name of the person
    /// who set it. A campaign's start is among them: a role may pause a campaign and only a person starts or resumes one,
    /// and a check-in that could start its own campaign under another actor would summon its own successor. A preference
    /// is among them for every key, not for the keys that steer sends alone: a preference
    /// is what a named person states, and in a dispatched run no person is there, so a run that names a person on any key
    /// is what the refusal exists for. A lift of the daily limits of launches is among them: a run that lifted them would
    /// let every role in every campaign past them for the rest of the day on no person's word. A review asked of a campaign's
    /// manager is among them: a run that asked for one would launch a check-in on no person's word, and a check-in that
    /// asked for its own successor would review for ever. The gate is by operation and never reads the body, so it holds a key nobody has
    /// written yet; refusing some keys in the service instead would be a second mechanism the next sensitive key had to
    /// remember. Of the other verbs that take no default actor, a block's clear, a subscription's rewind and a test
    /// notification are among them: each wants a person's name, and a name is what a run would claim, so the header refuses
    /// them before the body names one (<see cref="RefusedToo"/>). A resume and a report are not: they are a run's to make. Another is a decision of its
    /// own, made here on purpose.
    /// </summary>
    [Fact]
    public void Exactly_the_verbs_that_are_a_persons_own_word_refuse()
    {
        Assert.Equal(
            PersonsVerbs.Select(row => row.Data).Concat([Operations.BlockClear, Operations.SubscriptionRewind, Operations.NotificationTest]).Order(StringComparer.Ordinal),
            Jason.Runtime.Api.InsideARun.PersonsWord.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A grant given or taken back changes Jason itself, and a role Jason launches is not the person who runs it: inside a
    /// run the two are refused by the header alone, before the body is read, and the settings file is not touched.
    /// </summary>
    [Theory]
    [InlineData(Operations.PluginGrant)]
    [InlineData(Operations.PluginRevoke)]
    public async Task A_grant_given_or_taken_back_from_inside_a_run_is_refused_and_writes_nothing(string operation)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        var before = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var (status, text) = await api.PostAsync(operation, new { plugin_id = "fake-provider", capability = "env", entry = "FAKE_TOKEN", actor = Ada }, Inside, Ct);
        var (unread, unreadText) = await api.PostRawAsync(operation, "{not json", Inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"{operation} answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.False(error.Retryable);
        Assert.Equal(
            $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and what a plugin may use is part of it: leave it to the person, or raise it as a decision.",
            error.Message);
        Assert.True(unread == HttpStatusCode.Forbidden, $"{operation} answered {(int)unread}: {unreadText}");
        Assert.Equal(before, File.ReadAllBytes(api.Paths.UserSettingsFile));
        Assert.Equal(
            [
                Operations.NotificationDisable, Operations.NotificationEnable, Operations.NotificationName, Operations.PluginGrant, Operations.PluginReload, Operations.PluginRevoke,
                Operations.PluginSetConfig, Operations.PluginUnsetConfig, Operations.ProfileCreate, Operations.ProfileDisable, Operations.ProfileEnable, Operations.ProfileSetDefault, Operations.ProfileUnsetDefault,
                Operations.ProfileUpdate, Operations.RoleAdd, Operations.RoleSetProfile, Operations.SystemDrain, Operations.SystemResume, Operations.SystemShutdown,
            ],
            Jason.Runtime.Api.InsideARun.ChangesJason.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A plugin's setting given a value or taken out changes Jason itself as a grant does: inside a run both verbs are
    /// refused by the header alone, with the grant's sentence, before the body and the value in it are read, and the
    /// settings file is not touched.
    /// </summary>
    [Theory]
    [InlineData(Operations.PluginSetConfig)]
    [InlineData(Operations.PluginUnsetConfig)]
    public async Task A_setting_given_a_value_or_taken_out_from_inside_a_run_is_refused_and_writes_nothing(string operation)
    {
        const string Value = "SENTINEL-SETTING-INSIDE-A-RUN";
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        var before = File.ReadAllBytes(api.Paths.UserSettingsFile);

        var (status, text) = await api.PostAsync(operation, new { plugin_id = "fake-provider", key = "token", value = Value, actor = Ada }, Inside, Ct);
        var (unread, unreadText) = await api.PostRawAsync(operation, "{not json", Inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"{operation} answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal(("decided_inside_a_run", false), (error.Code, error.Retryable));
        Assert.Equal(
            $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and what a plugin may use is part of it: leave it to the person, or raise it as a decision.",
            error.Message);
        Assert.DoesNotContain(Value, text, StringComparison.Ordinal);
        Assert.True(unread == HttpStatusCode.Forbidden, $"{operation} answered {(int)unread}: {unreadText}");
        Assert.Equal(before, File.ReadAllBytes(api.Paths.UserSettingsFile));
    }

    /// <summary>
    /// An execution profile names the program the runtime starts for agent work and what it starts it with, so a profile
    /// made or changed changes what Jason starts, and a role Jason launches is not the person who chose the host: inside a
    /// run a profile's create and its update are refused by the header alone, before the body is read, and no profile and
    /// no revision is written. Sent again without the header, each is taken as it always was.
    /// </summary>
    [Theory]
    [InlineData(Operations.ProfileCreate)]
    [InlineData(Operations.ProfileUpdate)]
    public async Task A_profile_made_or_changed_from_inside_a_run_is_refused_and_writes_nothing(string operation)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        if (operation == Operations.ProfileUpdate)
        {
            await api.PostOkAsync<ExecutionProfileDto>(Operations.ProfileCreate, new { name = "night-shift", host = "claude_code", program = "claude", actor = Ada }, Ct);
        }

        object body = operation == Operations.ProfileCreate
            ? new { name = "night-shift", host = "claude_code", program = "claude", actor = Ada }
            : new { name = "night-shift", program = "claude-elsewhere", actor = Ada };
        var before = await ProfilesAsync(api);

        var (status, text) = await api.PostAsync(operation, body, Inside, Ct);
        var (unread, unreadText) = await api.PostRawAsync(operation, "{not json", Inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"{operation} answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.False(error.Retryable);
        Assert.Equal(
            $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and an execution profile, which says what program agent work is started with, is part of it: leave it to the person, or raise it as a decision.",
            error.Message);
        Assert.True(unread == HttpStatusCode.Forbidden, $"{operation} answered {(int)unread}: {unreadText}");
        Assert.Equal(before, await ProfilesAsync(api));

        var (plain, plainText) = await api.PostAsync(operation, body, Ct);

        Assert.True(plain == HttpStatusCode.OK, $"{operation} without the header answered {(int)plain}: {plainText}");
        Assert.NotEqual(before, await ProfilesAsync(api));
    }

    /// <summary>Every profile by name with each of its revisions' programs, and the chronicle's lines: what a refused write must leave as it was.</summary>
    private static async Task<string> ProfilesAsync(RuntimeApiFixture api)
    {
        using var scope = api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var revisions = await db.ExecutionProfileRevisions.AsNoTracking()
            .OrderBy(r => r.ProfileId).ThenBy(r => r.Number)
            .Select(r => r.ProfileId + ":" + r.Number + ":" + r.Program)
            .ToListAsync(Ct);
        var profiles = await db.ExecutionProfiles.AsNoTracking().OrderBy(p => p.Id).Select(p => p.Name + "@" + p.CurrentRevision).ToListAsync(Ct);
        var lines = await db.Journal.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Kind).ToListAsync(Ct);
        return string.Join(" | ", string.Join(",", profiles), string.Join(",", revisions), string.Join(",", lines));
    }

    /// <summary>
    /// The other operations a run does not take. Five change what the runtime starts or what Jason is: a profile taken out
    /// of service or put back, a role added or pointed at a profile, the plugins read again, the runtime stopped, drained or
    /// resumed, and a notification plugin named as a channel. Three are a person's own word, whose actor the body names: a
    /// provider's block cleared, a subscription's cursor moved back, and a test notification.
    /// </summary>
    public static TheoryData<string> RefusedToo =>
    [
        Operations.ProfileDisable,
        Operations.ProfileEnable,
        Operations.RoleAdd,
        Operations.RoleSetProfile,
        Operations.PluginReload,
        Operations.SystemShutdown,
        Operations.SystemDrain,
        Operations.SystemResume,
        Operations.NotificationName,
        Operations.BlockClear,
        Operations.SubscriptionRewind,
        Operations.NotificationTest,
    ];

    /// <summary>
    /// Each is refused from inside a run by the header alone, before the body is read, so even a body nothing could read
    /// is answered with the run's refusal and its sentence; the same body sent from outside a run is read, and refused for
    /// what it is, so the refusal is the run's and nothing changes for a person.
    /// </summary>
    [Theory]
    [MemberData(nameof(RefusedToo))]
    public async Task It_is_refused_from_inside_a_run_before_the_body_is_read_and_read_as_ever_from_outside_one(string operation)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));

        var (inside, insideText) = await api.PostRawAsync(operation, "{not json", Inside, Ct);
        var (outside, outsideText) = await api.PostRawAsync(operation, "{not json", Ct);

        Assert.True(inside == HttpStatusCode.Forbidden, $"{operation} from inside a run answered {(int)inside}: {insideText}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(insideText, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.False(error.Retryable);
        Assert.Equal(
            operation switch
            {
                Operations.ProfileDisable or Operations.ProfileEnable =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and an execution profile, which says what program agent work is started with, is part of it: leave it to the person, or raise it as a decision.",
                Operations.RoleAdd or Operations.RoleSetProfile =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and the roles work is given to, with what each one's work is started with, are part of it: leave it to the person, or raise it as a decision.",
                Operations.PluginReload =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and what a plugin may use is part of it: leave it to the person, or raise it as a decision.",
                Operations.SystemShutdown or Operations.SystemDrain or Operations.SystemResume =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and whether the runtime runs and claims work is part of it: leave it to the person, or raise it as a decision.",
                Operations.NotificationName =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Nothing inside a run changes Jason itself, and which channels tell the person that something waits for them is part of it: leave it to the person, or raise it as a decision.",
                Operations.BlockClear =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Clearing a provider's block is a person's own word that its cause is gone, given outside any run: a role leaves it to the person, or raises it as a decision.",
                Operations.NotificationTest =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. A test notification is a person's own check of a channel, given outside any run, and it reaches the person: a role leaves it to the person, or raises it as a decision.",
                _ =>
                    $"This request comes from inside attempt `{HeaderAttempt}`. Moving a subscription's cursor back is a person's own word, given outside any run: a role leaves it to the person, or raises it as a decision.",
            },
            error.Message);
        Assert.True(outside == HttpStatusCode.BadRequest, $"{operation} from outside a run answered {(int)outside}: {outsideText}");
        Assert.Equal("invalid_request", JsonSerializer.Deserialize<ErrorResponse>(outsideText, JasonJson.Options)!.Error.Code);
    }

    /// <summary>
    /// A role added, a profile taken out of service and the runtime drained, each sent from inside a run with a body that
    /// reads: nothing is written, nothing is journaled and the runtime still claims; sent again from outside a run, each is
    /// taken as it always was.
    /// </summary>
    [Fact]
    public async Task A_role_a_profile_s_service_and_the_runtime_s_claiming_stay_as_they_were_when_a_run_asks()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        await api.PostOkAsync<ExecutionProfileDto>(Operations.ProfileCreate, new { name = "night-shift", host = "claude_code", program = "claude", actor = Ada }, Ct);
        var requests = new (string Operation, object Body)[]
        {
            (Operations.RoleAdd, new { name = "night-writer", entry_command = new[] { "night-writer" }, actor = Ada }),
            (Operations.ProfileDisable, new { name = "night-shift", actor = Ada, reason = "host being upgraded" }),
            (Operations.SystemDrain, new { }),
        };
        var before = await RunsAsync(api);

        foreach (var (operation, body) in requests)
        {
            var (status, text) = await api.PostAsync(operation, body, Inside, Ct);
            Assert.True(status == HttpStatusCode.Forbidden, $"{operation} from inside a run answered {(int)status}: {text}");
        }

        Assert.Equal(before, await RunsAsync(api));

        foreach (var (operation, body) in requests)
        {
            var (status, text) = await api.PostAsync(operation, body, Ct);
            Assert.True(status == HttpStatusCode.OK, $"{operation} from outside a run answered {(int)status}: {text}");
        }

        Assert.NotEqual(before, await RunsAsync(api));
    }

    /// <summary>The roles, the profiles' service, the dispatcher's state and the chronicle's lines, as one line.</summary>
    private static async Task<string> RunsAsync(RuntimeApiFixture api)
    {
        using var scope = api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Id).Select(r => r.Name).ToListAsync(Ct);
        var profiles = await db.ExecutionProfiles.AsNoTracking().OrderBy(p => p.Id)
            .Select(p => p.Name + (p.DisabledAt == null ? ":in_service" : ":disabled"))
            .ToListAsync(Ct);
        var lines = await db.Journal.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Kind).ToListAsync(Ct);
        var dispatcher = api.Resolve<Jason.Runtime.Execution.DispatcherStatus>().State;
        return string.Join(" | ", string.Join(",", roles), string.Join(",", profiles), dispatcher.ToString(), string.Join(",", lines));
    }

    /// <summary>
    /// A reopen is the person's decision carried two ways, and one of them is a run, so the gate cannot refuse it by
    /// operation: from inside a run the service refuses one that names no question, with the gate's code and status and
    /// whatever person it names, and changes nothing; one that names the question a person answered about the ended line
    /// reopens it, the header and all.
    /// </summary>
    [Fact]
    public async Task A_reopen_from_inside_a_run_needs_the_person_s_answered_question()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        var campaign = await CampaignAsync(api);
        var added = await api.PostOkAsync<AddContactsResult>(Operations.CampaignAddContacts, new { campaign_id = campaign, contacts = new[] { new { first_name = "Ingrid" } } }, Ct);
        var ingrid = added.Items[0].ContactId!;
        await api.PostOkAsync<FinishContactsResult>(Operations.CampaignFinishContacts, new { campaign_id = campaign, contact_ids = new[] { ingrid }, reason = "No answer.", actor = Ada }, Ct);
        var before = await StateAsync(api);

        var (status, text) = await api.PostAsync(Operations.CampaignReopenContacts, new { campaign_id = campaign, contact_ids = new[] { ingrid }, actor = Ada }, Inside, Ct);

        Assert.True(status == HttpStatusCode.Forbidden, $"campaign.reopen_contacts answered {(int)status}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, JasonJson.Options)!.Error;
        Assert.Equal("decided_inside_a_run", error.Code);
        Assert.Equal(
            $"This request comes from inside attempt `{HeaderAttempt}`. Reopening a line is the person's decision: from inside a run, name the question they answered about it in decision_id, or raise it as a decision.",
            error.Message);
        Assert.Equal(before, await StateAsync(api));
        Assert.DoesNotContain(Operations.CampaignReopenContacts, Jason.Runtime.Api.InsideARun.Refusing);

        var (attempt, decision) = await AnsweredAboutTheEndAsync(api, campaign);
        var asked = new Dictionary<string, string> { ["Jason-Attempt"] = attempt };
        var (reopened, answer) = await api.PostAsync(
            Operations.CampaignReopenContacts,
            new { campaign_id = campaign, contact_ids = new[] { ingrid }, decision_id = decision, actor = new { type = "attempt", id = attempt }, reason = "She said yes." },
            asked,
            Ct);

        Assert.True(reopened == HttpStatusCode.OK, $"campaign.reopen_contacts answered {(int)reopened}: {answer}");
        var result = JsonSerializer.Deserialize<ReopenContactsResult>(answer, JasonJson.Options)!;
        Assert.Equal(ReopenContactsItemStatus.Reopened, Assert.Single(result.Items).Status);
    }

    /// <summary>The manager's run that asked whether to write to the person again, and the question a person answered.</summary>
    private static async Task<(string Attempt, string Decision)> AnsweredAboutTheEndAsync(RuntimeApiFixture api, string campaignId)
    {
        var now = Nine.UtcDateTime;
        using var scope = api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var campaign = await db.Campaigns.SingleAsync(c => c.PublicId == campaignId, Ct);
        var line = await db.Journal.AsNoTracking().SingleAsync(e => e.CampaignId == campaign.Id && e.Kind == Jason.Runtime.Journal.JournalKinds.ContactsFinished, Ct);
        var item = WorkItemFactory.NewAiRole(campaign, "manager", now: now);
        item.Status = WorkItemStatus.Processing;
        var attempt = WorkItemFactory.NewAttempt(item, 1, AttemptStatus.Running, now);
        db.WorkItems.Add(item);
        var decision = new Decision
        {
            PublicId = "dec_01K7QN0000000000000000000B",
            Campaign = campaign,
            WorkItem = item,
            Attempt = attempt,
            Question = "Write to Ingrid again?",
            References = [new JsonObject { ["kind"] = "journal_entry", ["id"] = line.PublicId }],
            Status = DecisionStatus.Answered,
            RaisedAt = now,
            Answer = "Yes.",
            AnsweredAt = now,
            AnsweredByType = ActorType.Human,
            AnsweredById = "ada",
        };
        db.Decisions.Add(decision);
        await db.SaveChangesAsync(Ct);
        return (attempt.PublicId, decision.PublicId);
    }

    public static TheoryData<string> OtherVerbs =>
    [
        Operations.WorkItemWait,
        Operations.ReportSubmit,
        Operations.CampaignGet,
        Operations.WorkItemResume,
    ];

    /// <summary>
    /// Every other verb answers a request with the header exactly as one without it. Two runtimes are given the same
    /// world and the same request, one with the header: the answers' statuses agree, and so do the worlds after. The
    /// header names an attempt other than the one a wait carries in its body, and the wait is still fenced by its body.
    /// </summary>
    [Theory]
    [MemberData(nameof(OtherVerbs))]
    public async Task Every_other_verb_answers_a_request_from_inside_a_run_as_it_answers_one_from_outside(string operation)
    {
        var inside = await AnswerAsync(operation, Inside);
        var outside = await AnswerAsync(operation, headers: null);

        Assert.True(outside.Status == HttpStatusCode.OK, $"{operation} from outside answered {(int)outside.Status}: {outside.Body}");
        Assert.True(inside.Status == HttpStatusCode.OK, $"{operation} from inside answered {(int)inside.Status}: {inside.Body}");
        Assert.Equal(outside.State, inside.State);
    }

    private static async Task<(HttpStatusCode Status, string Body, string State)> AnswerAsync(string operation, IReadOnlyDictionary<string, string>? headers)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Nine));
        var body = await ArrangeAsync(api, operation);
        var (status, text) = await api.PostAsync(operation, body, headers, Ct);
        return (status, text, await StateAsync(api));
    }

    /// <summary>The world each verb needs, made without the header, and the body a caller would send.</summary>
    private static async Task<object> ArrangeAsync(RuntimeApiFixture api, string operation)
    {
        switch (operation)
        {
            case Operations.ApprovalApprove:
            case Operations.ApprovalReject:
                return new { approval_id = await ApprovalAsync(api), actor = Ada, reason = "checked the list" };

            case Operations.ApprovalSetStanding:
                return new { campaign_id = await CampaignAsync(api), category = "interested", actor = Ada };

            case Operations.ApprovalUnsetStanding:
                {
                    var campaign = await CampaignAsync(api);
                    await api.PostOkAsync<StandingApprovalDto>(Operations.ApprovalSetStanding, new { campaign_id = campaign, category = "interested", actor = Ada }, Ct);
                    return new { campaign_id = campaign, category = "interested", actor = Ada };
                }

            case Operations.DecisionAnswer:
                return new { decision_id = (await RunningAsync(api, raiseDecision: true)).Decision, answer = "Keep going", actor = Ada };

            case Operations.PreferenceSet:
                return new { key = "send_mode.cold", value = new { mode = "automatic" }, actor = Ada };

            case Operations.CampaignSetSendMode:
                return new { campaign_id = await CampaignAsync(api), cold = "automatic", actor = Ada };

            case Operations.CampaignStart:
                return new { campaign_id = await CampaignAsync(api), actor = Ada };

            case Operations.PreferenceUnset:
                await api.PostOkAsync<PreferenceDto>(Operations.PreferenceSet, new { key = "tone_of_voice", value = new { summary = "Plain." }, actor = Ada }, Ct);
                return new { key = "tone_of_voice", actor = Ada };

            case Operations.WorkItemWait:
                {
                    var running = await RunningAsync(api, raiseDecision: false);
                    return new { work_item_id = running.Item, attempt_id = running.Attempt, until = Nine.AddDays(1) };
                }

            case Operations.WorkItemResume:
                {
                    var running = await RunningAsync(api, raiseDecision: false);
                    await api.PostOkAsync<WorkItemDto>(Operations.WorkItemWait, new { work_item_id = running.Item, attempt_id = running.Attempt, until = Nine.AddDays(1) }, Ct);
                    return new { work_item_id = running.Item, actor = Ada, reason = "the news came early" };
                }

            case Operations.ReportSubmit:
                return new { effect = "email_sent", tool = "some-other-cli", summary = "Sent by hand, outside the runtime.", actor = Ada, idempotency_key = "report-1" };

            case Operations.CampaignGet:
                return new { campaign_id = await CampaignAsync(api) };

            case Operations.LaunchesLift:
                return new { actor = Ada, reason = "a launch day" };

            case Operations.CampaignReview:
                {
                    var campaign = await CampaignAsync(api);
                    await api.PostOkAsync<CampaignDto>(Operations.CampaignStart, new { campaign_id = campaign, actor = Ada }, Ct);
                    return new { campaign_id = campaign, depth = "deep", actor = Ada, reason = "before the board meeting" };
                }

            case Operations.FeedbackSend:
                {
                    var preview = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = "A dark theme", text = "A dark theme for the desktop." }, Ct);
                    return new { mark = preview.Mark, actor = Ada };
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, "No world is arranged for this verb.");
        }
    }

    /// <summary>What a refusal must leave as it was: every line of the chronicle, and where each approval, question and item stands.</summary>
    private static async Task<string> StateAsync(RuntimeApiFixture api)
    {
        using var scope = api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var lines = await db.Journal.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Kind).ToListAsync(Ct);
        var approvals = await db.Approvals.AsNoTracking().OrderBy(a => a.Id).Select(a => a.Status).ToListAsync(Ct);
        var decisions = await db.Decisions.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Status).ToListAsync(Ct);
        var items = await db.WorkItems.AsNoTracking().OrderBy(w => w.Id).Select(w => w.Status).ToListAsync(Ct);
        var reports = await db.Reports.AsNoTracking().CountAsync(Ct);
        return string.Join(
            " | ",
            string.Join(",", lines),
            string.Join(",", approvals),
            string.Join(",", decisions),
            string.Join(",", items),
            reports.ToString(CultureInfo.InvariantCulture));
    }

    private static async Task<string> CampaignAsync(RuntimeApiFixture api) =>
        (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { name = "Spring outreach" }, Ct)).Id;

    /// <summary>A provider operation parked for a person's approval, as the claim leaves one.</summary>
    private static async Task<string> ApprovalAsync(RuntimeApiFixture api)
    {
        const string id = "apr_01K7QN0000000000000000000A";
        var now = Nine.UtcDateTime;
        using var scope = api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var campaign = WorkItemFactory.NewCampaign("Autumn outreach", now: now);
        db.Campaigns.Add(campaign);
        var item = WorkItemFactory.NewProviderOp(campaign, "campaign.enroll", now);
        item.Status = WorkItemStatus.AwaitingApproval;
        item.Context = new JsonObject { ["input"] = Approvals.ParkedWork.Enrolment() };
        item.Contact = new Contact { PublicId = "cnt_" + id[4..], FirstName = "Ada", LastName = "Lovelace", CreatedAt = now, UpdatedAt = now };
        db.WorkItems.Add(item);
        await db.SaveChangesAsync(Ct);
        db.Approvals.Add(new Approval
        {
            PublicId = id,
            WorkItem = item,
            CampaignId = campaign.Id,
            Operation = "campaign.enroll",
            OperationVersion = 1,
            Subject = new JsonObject { ["operation"] = "campaign.enroll", ["contact_id"] = "cnt_" + id[4..], ["campaign_id"] = campaign.PublicId },
            SubjectHash = "sha256:" + new string('a', 64),
            Preview = new JsonObject { ["intent"] = "Put Ada Lovelace into the campaign at the provider." },
            PluginId = "reply",
            BindingIdentity = "sha256:" + new string('b', 64),
            RouteScope = RouteScope.GlobalDefault,
            PluginSnapshotId = "snp_01K7QN00000000000000000001",
            RoutingSnapshotId = "rts_01K7QN00000000000000000001",
            Reason = ApprovalGate.ApprovalRequired,
            RequestedAt = now,
            Status = ApprovalStatus.Pending,
        });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    /// <summary>A role's work under its running attempt, and, when asked, the question that run raised for a person.</summary>
    private static async Task<(string Item, string Attempt, string? Decision)> RunningAsync(RuntimeApiFixture api, bool raiseDecision)
    {
        var now = Nine.UtcDateTime;
        using var scope = api.Resolve<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var campaign = WorkItemFactory.NewCampaign("Autumn outreach", now: now);
        var item = WorkItemFactory.NewAiRole(campaign, "planner", now: now);
        item.Status = WorkItemStatus.Processing;
        var attempt = WorkItemFactory.NewAttempt(item, 1, AttemptStatus.Running, now);
        db.Campaigns.Add(campaign);
        db.WorkItems.Add(item);
        db.Attempts.Add(attempt);
        string? decision = null;
        if (raiseDecision)
        {
            decision = "dec_01K7QN0000000000000000000A";
            db.Decisions.Add(new Decision
            {
                PublicId = decision,
                Campaign = campaign,
                WorkItem = item,
                Attempt = attempt,
                Question = "Which subject line for the SMB segment?",
                Status = DecisionStatus.Pending,
                RaisedAt = now,
            });
        }

        await db.SaveChangesAsync(Ct);
        return (item.PublicId, attempt.PublicId, decision);
    }
}
