using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Contracts.Json;
using Jason.Runtime.Api;
using Jason.Runtime.Domain;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Door;
using Jason.Runtime.Tests.Replies;
using Jason.Runtime.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Plugins.Door;

/// <summary>
/// The API's half of a handler's door: a capability opens the operations it was minted for and nothing else, a request
/// through it speaks as that plugin about that journal line and as nobody else, and a dead capability is no bearer.
/// </summary>
public class DoorApiTests
{
    private const string Plugin = "acme-forwarder";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Critical(Family.R2, "the API refuses a handler outside its capability")]
    public async Task A_capability_opens_the_operations_it_was_minted_for_and_no_other()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var ticket = Mint(api, Operations.CampaignList, Operations.JournalAppend);

        var (granted, _) = await PostThroughDoorAsync(api, ticket, Operations.CampaignList, DoorBody("jrn_A"));
        Assert.Equal(HttpStatusCode.OK, granted);

        foreach (var operation in new[] { Operations.ContactList, Operations.SystemInfo, Operations.PluginReload, Operations.ApprovalApprove })
        {
            var (status, body) = await PostThroughDoorAsync(api, ticket, operation, DoorBody("jrn_A"));
            Assert.Equal(HttpStatusCode.Forbidden, status);
            Assert.Contains("\"operation_not_granted\"", body, StringComparison.Ordinal);
        }

        foreach (var path in new[] { "/v1/campaign.list/extra", "/v1/CAMPAIGN.LIST", "/v0/campaign.list", "/" })
        {
            var (status, body) = await PostPathAsync(api, ticket.Capability, path, DoorBody("jrn_A"));
            Assert.Equal(HttpStatusCode.Forbidden, status);
            Assert.Contains("\"operation_not_granted\"", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Critical(Family.R2, "a handler's capability dies with its invocation")]
    public async Task A_revoked_or_expired_capability_is_no_bearer()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 1, 5, 9, 0, 0, TimeSpan.Zero));
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: clock);
        var capabilities = api.Resolve<HandlerCapabilities>();

        var revoked = capabilities.Mint(Plugin, Set(Operations.CampaignList), "jrn_A", clock.Now.AddMinutes(5));
        Assert.Equal(HttpStatusCode.OK, (await PostThroughDoorAsync(api, revoked, Operations.CampaignList, DoorBody("jrn_A"))).Status);
        capabilities.Revoke(revoked);
        var (afterRevoke, revokeBody) = await PostThroughDoorAsync(api, revoked, Operations.CampaignList, DoorBody("jrn_A"));
        Assert.Equal(HttpStatusCode.Unauthorized, afterRevoke);
        Assert.Contains("\"unauthorized\"", revokeBody, StringComparison.Ordinal);

        var expiring = capabilities.Mint(Plugin, Set(Operations.CampaignList), "jrn_A", clock.Now.AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostThroughDoorAsync(api, expiring, Operations.CampaignList, DoorBody("jrn_A"))).Status);
    }

    [Fact]
    [Critical(Family.R2, "a handler speaks only as its own plugin about its own line")]
    public async Task Through_a_door_the_actor_is_the_plugin_and_the_reason_is_the_line()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var ticket = Mint(api, Operations.CampaignList);

        string[] wrong =
        [
            "{}",
            """{"reason":"journal jrn_A"}""",
            """{"actor":{"type":"plugin","id":"acme-forwarder"}}""",
            """{"actor":{"type":"plugin","id":"other-plugin"},"reason":"journal jrn_A"}""",
            """{"actor":{"type":"human","id":"ada"},"reason":"journal jrn_A"}""",
            """{"actor":{"type":"plugin","id":"acme-forwarder"},"reason":"journal jrn_B"}""",
            """{"actor":{"type":"plugin","id":"acme-forwarder","extra":1},"reason":"journal jrn_A"}""",
            """{"actor":"plugin","reason":"journal jrn_A"}""",
            "[]",
        ];

        foreach (var body in wrong)
        {
            var (status, text) = await PostThroughDoorAsync(api, ticket, Operations.CampaignList, body);
            Assert.True(status == HttpStatusCode.BadRequest, body + " -> " + text);
            Assert.Contains("\"validation_failed\"", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_write_through_a_door_is_recorded_as_the_plugins_own()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var campaign = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);
        var ticket = Mint(api, Operations.JournalAppend);

        var body = JsonSerializer.Serialize(
            new
            {
                CampaignId = campaign.Id,
                Kind = "forwarded",
                Key = "note",
                New = "seen",
                Actor = new { Type = "plugin", Id = Plugin },
                Reason = "journal jrn_A",
            },
            JasonJson.Options);
        var (status, text) = await PostThroughDoorAsync(api, ticket, Operations.JournalAppend, body);

        Assert.True(status == HttpStatusCode.OK, text);
        var entry = JsonSerializer.Deserialize<JournalEntryDto>(text, JasonJson.Options)!;
        Assert.Equal(new ActorRef(ActorType.Plugin, Plugin), entry.Actor);
        Assert.Equal("journal jrn_A", entry.Reason);
    }

    [Fact]
    [Critical(Family.R2, "a plugin actor is claimed only through its own door")]
    public async Task The_run_token_and_a_ui_token_cannot_claim_a_plugin()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var campaign = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);
        var (uiToken, _) = await api.Resolve<UiTokenStore>().IssueAsync("ada", Ct);
        var body = JsonSerializer.Serialize(
            new
            {
                CampaignId = campaign.Id,
                Kind = "forwarded",
                Key = "note",
                New = "seen",
                Actor = new { Type = "plugin", Id = Plugin },
                Reason = "journal jrn_A",
            },
            JasonJson.Options);

        foreach (var bearer in new[] { api.Runtime.Token, uiToken })
        {
            var (status, text) = await PostPathAsync(api, bearer, Operations.Route(Operations.JournalAppend), body);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Contains("\"not_allowed\"", text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// An operation takes a conversation's read only from a plugin that holds the <c>read</c> family beside the one that opens
    /// the operation. Without it the answer is one and the same whatever the read names, a reply, an item of another
    /// operation, a read that has not ended or nothing at all, and nothing is written.
    /// </summary>
    [Fact]
    [Critical(Family.R2, "an operation takes a conversation's read only from a plugin granted the read family")]
    public async Task A_read_is_taken_only_through_a_door_that_holds_the_read_family()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var reads = await ReadsAsync(api);
        var without = MintFamilies(api, [.. OperationFamilies.All.Where(family => family != OperationFamilies.Read)]);

        var answers = new HashSet<(HttpStatusCode, string)>();
        foreach (var read in reads.Values.Select(id => JsonSerializer.Serialize(id)).Append("\"\"").Append("7"))
        {
            answers.Add(await PostThroughDoorAsync(api, without, Operations.SuppressionAdd, DoorBody("jrn_A", $"\"read\":{read}")));
        }

        var (status, body) = Assert.Single(answers);
        var refused = JsonSerializer.Deserialize<ErrorResponse>(body, JasonJson.Options)!.Error;
        Assert.Equal((HttpStatusCode.Forbidden, "read_not_granted", false), (status, refused.Code, refused.Retryable));
        Assert.Equal("This request gives read, which a plugin may give only where its api grant holds the read family; this plugin's does not.", refused.Message);
        Assert.Empty((await api.PostOkAsync<Page<SuppressionDto>>(Operations.SuppressionList, new { }, Ct)).Items);

        // The same request where the grant holds both families: the reply's address is taken, and what names none is told apart.
        var with = MintFamilies(api, OperationFamilies.Suppression, OperationFamilies.Read);
        foreach (var (named, code) in ((string, string?)[])[("a reply", null), ("another operation", "read_not_a_conversation"), ("not ended", "read_not_succeeded"), ("nothing", "read_not_a_conversation")])
        {
            var (answered, text) = await PostThroughDoorAsync(api, with, Operations.SuppressionAdd, DoorBody("jrn_A", $"\"read\":\"{reads[named]}\""));
            Assert.True(answered == (code is null ? HttpStatusCode.OK : HttpStatusCode.BadRequest), text);
            Assert.Contains(code ?? "marta@example.test", text, StringComparison.Ordinal);
        }
    }

    /// <summary>A stop that names its channel and its value needs no more than it did, and neither does one whose read is null, which is left out.</summary>
    [Theory]
    [InlineData("\"channel\":\"email\",\"value\":\"marta@example.test\"")]
    [InlineData("\"channel\":\"email\",\"value\":\"marta@example.test\",\"read\":null")]
    public async Task A_stop_that_gives_no_read_needs_the_suppression_family_alone(string named)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        var (status, text) = await PostThroughDoorAsync(api, MintFamilies(api, OperationFamilies.Suppression), Operations.SuppressionAdd, DoorBody("jrn_A", named));

        Assert.True(status == HttpStatusCode.OK, text);
        Assert.Equal("marta@example.test", JsonSerializer.Deserialize<SuppressionDto>(text, JasonJson.Options)!.Value);
    }

    /// <summary>
    /// The other operations that take a read answer it alike whatever it names too: the contact list is itself of the
    /// <c>read</c> family, so without it the operation is closed, and no family opens the record of a verdict.
    /// </summary>
    [Fact]
    public async Task The_other_operations_that_take_a_read_are_closed_without_the_family()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var reads = await ReadsAsync(api);
        var without = MintFamilies(api, [.. OperationFamilies.All.Where(family => family != OperationFamilies.Read)]);
        var every = MintFamilies(api, [.. OperationFamilies.All]);

        foreach (var (ticket, operation) in ((DoorTicket, string)[])[(without, Operations.ContactList), (without, Operations.ReplyRecord), (every, Operations.ReplyRecord)])
        {
            var answers = new HashSet<(HttpStatusCode Status, string Body)>();
            foreach (var read in reads.Values)
            {
                answers.Add(await PostThroughDoorAsync(api, ticket, operation, DoorBody("jrn_A", $"\"read\":\"{read}\"")));
            }

            var answer = Assert.Single(answers);
            Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
            Assert.Contains("\"operation_not_granted\"", answer.Body, StringComparison.Ordinal);
        }

        var (status, text) = await PostThroughDoorAsync(api, every, Operations.ContactList, DoorBody("jrn_A", $"\"read\":\"{reads["a reply"]}\""));
        Assert.True(status == HttpStatusCode.OK, text);
    }

    /// <summary>
    /// The rule is held where a door's request is read, by the request's own shape, so it holds of every operation that takes
    /// a read, whichever family opens it, and of the next one that will. A member of that name an operation does not take is
    /// passed over there as any other is.
    /// </summary>
    [Fact]
    public async Task Every_request_that_takes_a_read_is_held_to_the_family_where_it_is_read()
    {
        var taking = typeof(ContactListRequest).Assembly.GetTypes()
            .Where(type => type.Name.EndsWith("Request", StringComparison.Ordinal) && type.GetProperty("Read") is not null)
            .ToList();
        Assert.Superset(new HashSet<Type> { typeof(ContactListRequest), typeof(ReplyRecordRequest), typeof(SuppressionAddRequest) }, taking.ToHashSet());

        foreach (var type in taking)
        {
            var refused = await Assert.ThrowsAsync<ForbiddenException>(() => ReadAsync(type, OperationFamilies.Suppression));
            Assert.Equal("read_not_granted", refused.Code);
            await ReadAsync(type, OperationFamilies.Suppression, OperationFamilies.Read);
        }

        await ReadAsync(typeof(JournalAppendRequest), OperationFamilies.JournalAppend);
    }

    /// <summary>A request of this type read as the API reads one that came through a door of these families, with a read in it.</summary>
    private static Task ReadAsync(Type request, params string[] families)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(DoorBody("jrn_A", "\"read\":\"wi_A\"")));
        var caller = new HandlerCaller(new DoorGrant(Plugin, OperationFamilies.OperationsOf(families), "jrn_A", DateTimeOffset.MaxValue));
        var read = typeof(OperationEndpoints).GetMethod(nameof(OperationEndpoints.ReadRequestAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
        return (Task)read.MakeGenericMethod(request).Invoke(null, [context, caller])!;
    }

    /// <summary>What an id may name: a read that shows a reply, an item of another operation, a read that has not ended, and nothing.</summary>
    private static async Task<Dictionary<string, string>> ReadsAsync(RuntimeApiFixture api)
    {
        await using var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        var campaign = await OptOutRegisterTests.CampaignAsync(db);
        var reply = await ConversationReads.SucceededAsync(db, campaign);
        var open = ConversationReads.Asked(campaign);
        open.Status = WorkItemStatus.Processing;
        var other = WorkItemFactory.NewProviderOp(campaign, "message.status");
        other.Status = WorkItemStatus.Cancelled;
        db.WorkItems.AddRange(open, other);
        await db.SaveChangesAsync(Ct);
        return new() { ["a reply"] = reply.PublicId, ["another operation"] = other.PublicId, ["not ended"] = open.PublicId, ["nothing"] = PublicId.New("wi") };
    }

    private static DoorTicket MintFamilies(RuntimeApiFixture api, params string[] families) => Mint(api, [.. OperationFamilies.OperationsOf(families)]);

    private static DoorTicket Mint(RuntimeApiFixture api, params string[] operations) =>
        api.Resolve<HandlerCapabilities>().Mint(Plugin, Set(operations), "jrn_A", DateTimeOffset.UtcNow.AddHours(1));

    private static HashSet<string> Set(params string[] operations) => new(operations, StringComparer.Ordinal);

    private static string DoorBody(string lineId) =>
        $$"""{"actor":{"type":"plugin","id":"{{Plugin}}"},"reason":"journal {{lineId}}"}""";

    private static string DoorBody(string lineId, string members) =>
        $$"""{"actor":{"type":"plugin","id":"{{Plugin}}"},"reason":"journal {{lineId}}",{{members}}}""";

    private static Task<(HttpStatusCode Status, string Body)> PostThroughDoorAsync(RuntimeApiFixture api, DoorTicket ticket, string operation, string body) =>
        PostPathAsync(api, ticket.Capability, Operations.Route(operation), body);

    private static async Task<(HttpStatusCode Status, string Body)> PostPathAsync(RuntimeApiFixture api, string bearer, string path, string body = "{}")
    {
        using var http = new HttpClient { BaseAddress = api.Runtime.BaseUrl };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(path, content, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }
}
