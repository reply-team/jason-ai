using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Documentation;
using Jason.Runtime.WorkItems;

namespace Jason.Runtime.Tests.WorkItems;

/// <summary>
/// What the published operation contracts make of a <c>provider_op</c> work item. A planner learns here, while
/// the item is being written, what it would otherwise learn hours later from a failed attempt.
/// </summary>
public class WorkItemContractTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 14, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// An operation nobody publishes, and the delivery contract: a notification is a family of its own, never a
    /// provider operation a work item could ask a plugin to perform.
    /// </summary>
    [Theory]
    [InlineData("contacts.enroll")]
    [InlineData("notification.send")]
    public async Task An_operation_this_build_publishes_no_contract_for_is_refused(string operation)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(ProviderOp(campaign.PublicId, operation), Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("operation", detail.Field);
        Assert.Equal("unknown", detail.Code);
        Assert.Contains("campaign.get", detail.Message, StringComparison.Ordinal);
        Assert.Contains("list_membership.add", detail.Message, StringComparison.Ordinal);
        Assert.Contains("campaign.enroll", detail.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(operation, detail.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_the_vocabulary_refuses_is_reported_once_and_not_measured_against_the_catalog()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(ProviderOp(campaign.PublicId, "Campaign.Get"), Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("operation", detail.Field);
        Assert.Equal("invalid", detail.Code);
    }

    /// <summary>
    /// The audience a search runs under is the runtime's to record, at the claim: a search written with one, or patched to
    /// name the key, is refused there. The same key on any other work is the caller's own.
    /// </summary>
    [Fact]
    public async Task The_audience_a_search_runs_under_is_the_runtime_s_to_record()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var search = new JsonObject { ["definition"] = new JsonObject { ["industries"] = new JsonArray("Software") }, ["count"] = 50 };

        var written = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "audience.search") with { Context = new JsonObject { ["input"] = search.DeepClone(), ["audience"] = new JsonObject { ["number"] = 1 } } },
                Ct));
        Assert.Equal(("context.audience", "not_allowed"), (Assert.Single(written.Details!).Field, written.Details![0].Code));

        var item = await service.CreateAsync(ProviderOp(campaign.PublicId, "audience.search") with { Context = new JsonObject { ["input"] = search.DeepClone() } }, Ct);
        (JsonObject? Set, string[]? Unset)[] patches = [(new JsonObject { ["audience"] = 1 }, null), (null, ["audience"])];
        foreach (var (set, unset) in patches)
        {
            var patched = await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(Patch(item.Id) with { Set = set, Unset = unset }, Ct));
            Assert.Equal(("context.audience", "not_allowed"), (Assert.Single(patched.Details!).Field, patched.Details![0].Code));
        }

        var other = await service.CreateAsync(
            ProviderOp(campaign.PublicId, "campaign.get") with { Context = new JsonObject { ["audience"] = "founders of seed-stage startups" } },
            Ct);
        Assert.Equal("founders of seed-stage startups", (string?)other.Context["audience"]);
    }

    /// <summary>
    /// Which earlier letter a message follows is the runtime's to record, at the claim: a message written with the reserved
    /// key, or patched to set it or take it away, is refused there, and the refusal says where the wish goes instead. The
    /// wish itself, under the arguments, is the caller's, and the same key on work whose input carries no letter it follows
    /// is the caller's own.
    /// </summary>
    [Fact]
    public async Task Which_letter_a_message_follows_is_the_runtime_s_to_record()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var recorded = new JsonObject { ["work_item"] = null, ["operation"] = null, ["because"] = "asked_new_thread" };

        var written = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = Message(), ["follows"] = recorded.DeepClone() } },
                Ct));
        var refused = Assert.Single(written.Details!);
        Assert.Equal(("context.follows", "not_allowed"), (refused.Field, refused.Code));
        Assert.Contains("new_thread", refused.Message, StringComparison.Ordinal);

        var wish = Message();
        wish["follows"] = "new_thread";
        var item = await service.CreateAsync(ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = wish } }, Ct);
        Assert.Equal("new_thread", (string?)item.Context["input"]!["follows"]);
        (JsonObject? Set, string[]? Unset)[] patches = [(new JsonObject { ["follows"] = recorded.DeepClone() }, null), (null, ["follows"])];
        foreach (var (set, unset) in patches)
        {
            var patched = await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(Patch(item.Id) with { Set = set, Unset = unset }, Ct));
            Assert.Equal(("context.follows", "not_allowed"), (Assert.Single(patched.Details!).Field, patched.Details![0].Code));
        }

        var other = await service.CreateAsync(
            ProviderOp(campaign.PublicId, "campaign.get") with { Context = new JsonObject { ["follows"] = "the spring launch" } },
            Ct);
        Assert.Equal("the spring launch", (string?)other.Context["follows"]);
    }

    /// <summary>
    /// A reply may name the message it answers by the provider's identifier for it. The name Jason gives a message, `at-` and
    /// its moment, is none, nor is the word that stands for an identifier that is not shown, so a reply that answers one by either is refused where it is written and where it is patched, in a
    /// sentence that says what to do instead; every other identifier is the provider's to know.
    /// </summary>
    [Theory]
    [InlineData("at-2026-10-03T08:14:00.000Z", true)]
    [InlineData("not_shown", true)]
    [InlineData("at-noon", false)]
    [InlineData("at-7781", false)]
    [InlineData("<CAG7y@mail.example.com>", false)]
    [InlineData("msg-77310", false)]
    [InlineData("AT-2026", false)]
    public async Task A_reply_does_not_name_the_message_it_answers_by_the_name_Jason_gives_it(string message, bool refused)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        JsonObject Reply() => new() { ["channel"] = "email", ["thread"] = new JsonObject { ["external_id"] = "501" }, ["body"] = "Thursday at 10 works." };
        JsonObject Answering()
        {
            var reply = Reply();
            reply["reply_to_message"] = new JsonObject { ["external_id"] = message };
            return reply;
        }

        var item = await service.CreateAsync(ProviderOp(campaign.PublicId, "conversation.reply") with { Context = new JsonObject { ["input"] = Reply() } }, Ct);
        Func<Task<WorkItemDto>> written = () => service.CreateAsync(ProviderOp(campaign.PublicId, "conversation.reply") with { Context = new JsonObject { ["input"] = Answering() } }, Ct);
        Func<Task<WorkItemDto>> patched = () => service.UpdateAsync(Patch(item.Id) with { Set = new JsonObject { ["input"] = Answering() } }, Ct);

        foreach (var sent in new[] { written, patched })
        {
            if (!refused)
            {
                Assert.Equal(message, (string?)(await sent()).Context["input"]!["reply_to_message"]!["external_id"]);
                continue;
            }

            var detail = Assert.Single((await Assert.ThrowsAsync<ValidationException>(sent)).Details!);
            Assert.Equal(("context.input/reply_to_message/external_id", "invalid"), (detail.Field, detail.Code));
            Assert.Equal(
                "`at-` and a moment is Jason's own name for a message, and `not_shown` stands in an answer for an identifier that is not shown; the provider knows neither: leave reply_to_message out, and the reply answers the thread's latest message, or name the message by the provider's identifier.",
                detail.Message);
        }
    }

    /// <summary>
    /// A campaign's three reads on request — an audience's preview, a filter's values, whether the account may search — are
    /// asked of the runtime and answered there, recorded nowhere. Written as work, a preview's sample of people would be
    /// kept in the item's result for good, so each is refused at create, and its refusal names the verb to ask it with.
    /// </summary>
    [Theory]
    [InlineData("audience.preview", """{"definition":{"industries":["Software"]}}""", "jason audience preview")]
    [InlineData("audience.filter_values", """{"filter":"industries","query":"Soft","limit":5}""", "jason audience filter-values")]
    [InlineData("audience.availability", "{}", "jason audience availability")]
    public async Task A_campaign_s_read_on_request_is_never_work(string operation, string input, string verb)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());

        var refused = await Assert.ThrowsAsync<ValidationException>(
            () => NewService(db).CreateAsync(ProviderOp(campaign.PublicId, operation) with { Context = new JsonObject { ["input"] = JsonNode.Parse(input) } }, Ct));

        var detail = Assert.Single(refused.Details!);
        Assert.Equal(("operation", "on_request_only"), (detail.Field, detail.Code));
        Assert.Contains(verb, detail.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_operation_whose_arguments_are_all_optional_needs_no_input()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var item = await service.CreateAsync(ProviderOp(campaign.PublicId, "campaign.get"), Ct);

        Assert.Equal("campaign.get", item.Operation);
        Assert.Empty(item.Context);
    }

    [Fact]
    [Critical(Family.R3, "context.input at create")]
    public async Task An_operation_that_declares_required_arguments_is_refused_without_an_input()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(ProviderOp(campaign.PublicId, "list_membership.add"), Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input", detail.Field);
        Assert.Equal("required", detail.Code);
        Assert.Contains("list", detail.Message, StringComparison.Ordinal);
        Assert.Contains("channel", detail.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_input_that_is_explicitly_nothing_reads_as_no_arguments_at_all()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "list_membership.add") with { Context = new JsonObject { ["input"] = null } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input", detail.Field);
        Assert.Equal("required", detail.Code);
    }

    [Fact]
    [Critical(Family.R3, "the reserved key")]
    public async Task Arguments_the_contract_accepts_are_kept_under_the_reserved_key()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var item = await service.CreateAsync(
            ProviderOp(campaign.PublicId, "list_membership.add") with
            {
                Context = new JsonObject { ["brief"] = "the weekly import", ["input"] = Membership() },
            },
            Ct);

        Assert.Equal("list_membership.add", item.Operation);
        Assert.Equal("lst_7", (string?)item.Context["input"]!["list"]!["external_id"]);
        Assert.Equal("the weekly import", (string?)item.Context["brief"]);
    }

    [Fact]
    public async Task An_argument_of_the_wrong_type_is_reported_at_the_pointer_that_holds_it()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Membership();
        input["channel"] = 7;

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "list_membership.add") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input/channel", detail.Field);
        Assert.Equal("invalid", detail.Code);
    }

    /// <summary>
    /// The provider's slot: an object under <c>provider</c> is admitted beside arguments the document closes, and kept
    /// exactly as written, nested members and text in any script included.
    /// </summary>
    [Fact]
    public async Task An_object_in_the_provider_slot_is_admitted_beside_arguments_the_document_closes()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Membership();
        input["provider"] = ProviderObject();

        var item = await service.CreateAsync(
            ProviderOp(campaign.PublicId, "list_membership.add") with { Context = new JsonObject { ["input"] = input } },
            Ct);

        Assert.True(
            JsonNode.DeepEquals(ProviderObject(), item.Context["input"]!["provider"]),
            $"The slot was kept as {item.Context["input"]!["provider"]?.ToJsonString() ?? "nothing"}.");
    }

    [Theory]
    [InlineData("\"send on Tuesdays\"")]
    [InlineData("[\"mon\", \"tue\"]")]
    [InlineData("7")]
    public async Task A_provider_slot_that_is_not_an_object_is_refused_naming_the_key(string written)
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Membership();
        input["provider"] = JsonNode.Parse(written);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "list_membership.add") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal(("context.input/provider", "invalid"), (detail.Field, detail.Code));
        Assert.StartsWith("Expected object here", detail.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Tuesdays", detail.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The channel's pattern ends in `$`, and an argument that is a name with a newline after it is not that name:
    /// creation refuses it at the pointer that holds it rather than storing it for a plugin to trip over.
    /// </summary>
    [Fact]
    public async Task An_argument_that_ends_in_a_newline_does_not_satisfy_a_pattern_that_ends_the_value()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Membership();
        input["channel"] = "email\n";

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "list_membership.add") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input/channel", detail.Field);
        Assert.Equal("invalid", detail.Code);
        Assert.Contains("must match", detail.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_problem_in_the_arguments_is_reported_at_once()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "list_membership.add") with
                {
                    Context = new JsonObject { ["input"] = new JsonObject { ["channel"] = 7, ["hurry"] = true } },
                },
                Ct));

        Assert.Equal(3, error.Details!.Count);
        Assert.All(error.Details, detail => Assert.Equal("invalid", detail.Code));
        Assert.Contains(error.Details, detail => detail.Field == "context.input/list");
        Assert.Contains(error.Details, detail => detail.Field == "context.input/channel");
        Assert.Contains(error.Details, detail => detail.Field == "context.input/hurry");
    }

    [Fact]
    public async Task An_input_that_is_not_an_object_is_reported_against_the_input_itself()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "campaign.get") with { Context = new JsonObject { ["input"] = "cmp_provider_7" } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input", detail.Field);
        Assert.Equal("invalid", detail.Code);
    }

    [Fact]
    [Critical(Family.S2, "enrolment choices are explicit")]
    public async Task The_enrollment_contract_insists_on_the_three_choices_nobody_may_default()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "campaign.enroll") with
                {
                    Context = new JsonObject { ["input"] = new JsonObject { ["channel"] = "email" } },
                },
                Ct));

        Assert.Equal(3, error.Details!.Count);
        Assert.Contains(error.Details, detail => detail.Field == "context.input/collision");
        Assert.Contains(error.Details, detail => detail.Field == "context.input/start");
        Assert.Contains(error.Details, detail => detail.Field == "context.input/first_touch");
    }

    /// <summary>
    /// The account a message goes from is described once, as a shared definition, and the arguments name it. The
    /// definition is read when the item is written, not skipped: a sender it refuses is refused at the place inside
    /// the sender that is wrong.
    /// </summary>
    [Fact]
    [Critical(Family.R3, "a shared definition at create, refusing inside")]
    public async Task A_sender_its_shared_definition_refuses_is_reported_inside_the_sender()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Message();
        input["sender"]!.AsObject().Remove("address");

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.True(detail.Field == "context.input/sender/address", $"The sender was refused at {detail.Field}: {detail.Message}");
        Assert.Equal("invalid", detail.Code);
    }

    /// <summary>
    /// A template the standard refuses is refused when the item is written, at the message, in words that name what
    /// the template writes and where — never the template — rather than hours later by the provider.
    /// </summary>
    [Fact]
    [Critical(Family.R3, "a template refused at create")]
    public async Task A_template_that_writes_a_helper_is_refused_when_the_item_is_written()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Message();
        input["message"]!["compose"] = "template";
        input["message"]!["body"] = "Hi {{toLower contact.first_name}}, thanks for the chat.";

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.True(detail.Field == "context.input/message", $"The template was refused at {detail.Field}: {detail.Message}");
        Assert.Contains("`format` at `/message/body`", detail.Message, StringComparison.Ordinal);
        Assert.Contains("a helper or a macro at character 4", detail.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("toLower", detail.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A template refused inside the message's alternatives is refused by the alternatives, at the message, and their
    /// words are what a person reads: a voice message written as a template is told the formats a template may be.
    /// </summary>
    [Fact]
    public async Task A_template_on_a_voice_message_is_told_the_formats_a_template_may_be()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = new JsonObject
        {
            ["channel"] = "linkedin",
            ["sender"] = new JsonObject { ["external_id"] = "s_34", ["address"] = "https://www.linkedin.com/in/ann-owner" },
            ["message"] = new JsonObject
            {
                ["format"] = "linkedin_voice",
                ["compose"] = "template",
                ["body"] = "Thanks for connecting, {{contact.first_name}}.",
            },
        };

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input/message", detail.Field);
        Assert.Equal(
            "No alternative this schema allows accepts the value here; the first reported `enum` at `/message/format`: "
            + "The values accepted here are \"email\", \"linkedin_message\", \"linkedin_inmail\".",
            detail.Message);
    }

    /// <summary>
    /// A subject that writes a construct the standard refuses is refused at the message, in words that name the
    /// subject's pointer, the construct and the character it starts on — never the subject.
    /// </summary>
    [Fact]
    public async Task A_subject_that_writes_a_helper_is_refused_naming_the_subject_and_where_it_starts()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Message();
        input["message"]!["compose"] = "template";
        input["message"]!["subject"] = "Lisbon {{toLower contact.company}}";
        input["message"]!["body"] = "Hi {{contact.first_name}}, thanks for the chat at the meetup.";

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateAsync(
                ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = input } },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input/message", detail.Field);
        Assert.Equal(
            "No alternative this schema allows accepts the value here; the first reported `format` at `/message/subject`: "
            + "The template here writes a helper or a macro at character 8, which the template standard refuses, because "
            + "it is a provider's own computation, which another provider does not have.",
            detail.Message);
    }

    /// <summary>
    /// A message that does not say it is a template is the final text, as it always was: braces in it are accepted when
    /// the item is written, and stay the plugin's to refuse.
    /// </summary>
    [Fact]
    public async Task A_text_with_braces_is_still_accepted_when_the_item_is_written()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);
        var input = Message();
        input["message"]!["body"] = "Hi {{toLower contact.first_name}}, thanks for the chat.";

        var item = await service.CreateAsync(
            ProviderOp(campaign.PublicId, "message.send") with { Context = new JsonObject { ["input"] = input } },
            Ct);

        Assert.Equal("Hi {{toLower contact.first_name}}, thanks for the chat.", (string?)item.Context["input"]!["message"]!["body"]);
    }

    /// <summary>
    /// What the create and a patch of the arguments make of every published input fixture agrees with what the
    /// fixture says about the arguments, whatever shape a document gives them. A fixture that expects <c>valid</c> is
    /// accepted, and every problem it states under <c>/args</c> is refused at <c>context.input</c>, at the same place
    /// less <c>/args</c>, for the same reason. A problem elsewhere in the composed input — the contact, the campaign,
    /// a rule across the whole of it — is the claim's to find, so a fixture refused only there is accepted when the
    /// item is written. A preview fixture's input is one the schema accepts by definition, and is read as
    /// <c>valid</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(PublishedInputs))]
    public void The_create_and_a_patch_read_the_arguments_of_every_published_fixture_as_the_fixture_does(string relative)
    {
        var fixture = ReadFixture(relative);
        var operation = (string?)fixture["operation"];
        var contract = OperationCatalog.Find(operation ?? string.Empty);
        Assert.True(contract is not null, $"{relative} is a fixture of `{operation}`, which the catalog does not publish.");

        var arguments = (fixture["input"] as JsonObject)?["args"];
        var stated = StatedAboutTheArguments(fixture);
        var expected = stated.Select(entry => InputField + entry.Pointer).Order(StringComparer.Ordinal).ToList();
        var doors = new (string Name, Action<ValidationErrors> Validate)[]
        {
            ("the create", errors => WorkItemValidation.ValidateProviderOperation(contract.Id, arguments, PatternTiming.Default, errors)),
            ("a patch of the arguments", errors => WorkItemValidation.ValidateProviderInput(contract.Id, arguments, PatternTiming.Default, errors)),
        };

        foreach (var (name, validate) in doors)
        {
            var refused = RefusedAt(validate);
            Assert.True(
                expected.SequenceEqual(refused.Select(detail => detail.Field), StringComparer.Ordinal),
                $"{relative} says the arguments are refused at {Listed(expected)}; {name} refuses them at "
                    + Listed([.. refused.Select(detail => $"{detail.Field} ({detail.Message})")]) + ".");
            Assert.All(refused, detail => Assert.True(detail.Code == "invalid", $"{relative}: {name} reports {detail.Field} as `{detail.Code}`."));
        }

        // Both report every problem as `invalid`, with the reason as the message; the reasons come from the contract's
        // reading of the arguments, its provider slot set aside. Each door must say exactly what that reading says, and
        // where the fixture names the reason at every entry for a place, the reasons there are compared whole.
        var problems = contract.CheckArguments(arguments, PatternTiming.Default);
        var verdicts = SchemaValidator.Verdicts(problems);
        var said = verdicts.Select(problem => (Field: InputField + problem.Pointer, problem.Message)).Order().ToList();
        foreach (var (name, validate) in doors)
        {
            var reported = RefusedAt(validate).Select(detail => (detail.Field, detail.Message)).Order().ToList();
            Assert.True(
                said.SequenceEqual(reported),
                $"{relative}: {name} says {ListedWithMessages(reported)}; the arguments' schema reads {ListedWithMessages(said)}.");
        }

        foreach (var group in stated.GroupBy(entry => entry.Pointer, StringComparer.Ordinal))
        {
            if (group.Any(entry => entry.Reason is null))
            {
                continue;
            }

            var named = group.Select(entry => entry.Reason!).Order(StringComparer.Ordinal).ToList();
            var reported = problems.Where(problem => problem.Pointer == group.Key).Select(problem => problem.Reason).Order(StringComparer.Ordinal).ToList();
            Assert.True(
                named.SequenceEqual(reported, StringComparer.Ordinal),
                $"{relative} says `{InputField}{group.Key}` fails with {Listed(named)}; the arguments are refused there with {Listed(reported)}.");
        }
    }

    /// <summary>
    /// Every operation shows at least one set of arguments its schema accepts, so the row above proves, for each,
    /// that arguments the claim would accept are accepted when the item is written.
    /// </summary>
    [Fact]
    public void Every_published_operation_shows_arguments_its_schema_accepts()
    {
        var shown = PublishedInputFiles()
            .Select(ReadFixture)
            .Where(fixture => fixture["expect"] is JsonObject { } expect ? expect["invalid"] is null : (string?)fixture["expect"] == "valid")
            .Select(fixture => (string?)fixture["operation"])
            .ToHashSet(StringComparer.Ordinal);

        Assert.All(OperationCatalog.All, contract => Assert.True(
            shown.Contains(contract.Id),
            $"{contract.Id} publishes no input fixture that expects `valid` and no preview fixture, so nothing shows its arguments accepted at create."));
    }

    /// <summary>Every input fixture and every preview fixture of every operation the catalog publishes.</summary>
    public static TheoryData<string> PublishedInputs()
    {
        var data = new TheoryData<string>();
        foreach (var relative in PublishedInputFiles())
        {
            data.Add(relative);
        }

        return data;
    }

    private const string InputField = "context.input";

    private static IEnumerable<string> PublishedInputFiles()
    {
        var root = RepositoryTree.Root();
        foreach (var contract in OperationCatalog.All)
        {
            var directory = Path.Combine(root, "docs", "contracts", "fixtures", contract.Id);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (name.StartsWith("input-", StringComparison.Ordinal) || name.StartsWith("preview-", StringComparison.Ordinal))
                {
                    yield return Path.GetRelativePath(root, file).Replace('\\', '/');
                }
            }
        }
    }

    /// <summary>
    /// What a fixture states about the arguments: each entry of its <c>invalid</c> list at <c>/args</c> or under it,
    /// as a pointer into the arguments themselves, with the reason where the fixture names one.
    /// </summary>
    private static List<(string Pointer, string? Reason)> StatedAboutTheArguments(JsonObject fixture)
    {
        const string Arguments = "/args";
        if (fixture["expect"] is not JsonObject expect || expect["invalid"] is not JsonArray stated)
        {
            return [];
        }

        var entries = new List<(string Pointer, string? Reason)>();
        foreach (var entry in stated)
        {
            var (pointer, reason) = entry is JsonObject named ? ((string)named["pointer"]!, (string?)named["reason"]) : ((string)entry!, null);
            if (pointer == Arguments || pointer.StartsWith(Arguments + "/", StringComparison.Ordinal))
            {
                entries.Add((pointer[Arguments.Length..], reason));
            }
        }

        return entries;
    }

    /// <summary>What one door refuses, by field; a request answered as one to send again is no reading at all.</summary>
    private static List<ErrorDetail> RefusedAt(Action<ValidationErrors> validate)
    {
        var errors = new ValidationErrors();
        validate(errors);
        var answer = Record.Exception(errors.ThrowIfAny);
        if (answer is not null and not ValidationException)
        {
            Assert.Fail($"The arguments were not measured: {answer.Message}");
        }

        return [.. ((answer as ValidationException)?.Details ?? []).OrderBy(detail => detail.Field, StringComparer.Ordinal)];
    }

    private static string ListedWithMessages(IReadOnlyList<(string Field, string Message)> entries) =>
        Listed([.. entries.Select(entry => $"{entry.Field}: {entry.Message}")]);

    private static string Listed(IReadOnlyList<string> entries) =>
        entries.Count == 0 ? "nothing" : string.Join(", ", entries.Select(entry => "`" + entry + "`"));

    private static JsonObject ReadFixture(string relative) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryTree.Root(), relative)))!.AsObject();

    /// <summary>
    /// A read whose contact is optional is the same work with a person or without one, so creation takes either and
    /// measures the arguments the same way.
    /// </summary>
    [Fact]
    public async Task A_read_whose_contact_is_optional_is_created_with_a_person_or_without_one()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = WorkItemFactory.NewCampaign();
        var contact = new Contact
        {
            PublicId = Jason.Contracts.Ids.PublicId.New("cnt"),
            FirstName = "Marta",
            CreatedAt = Noon.UtcDateTime,
            UpdatedAt = Noon.UtcDateTime,
        };
        db.Contacts.Add(contact);
        db.CampaignContacts.Add(new CampaignContact
        {
            Campaign = campaign,
            Contact = contact,
            State = MembershipState.Enrolled,
            AddedAt = Noon.UtcDateTime,
            UpdatedAt = Noon.UtcDateTime,
        });
        db.SaveChanges();
        var service = NewService(db);
        var listing = new JsonObject { ["input"] = new JsonObject { ["limit"] = 20, ["offset"] = 0, ["source"] = "inbound" } };

        var aboutTheCampaign = await service.CreateAsync(ProviderOp(campaign.PublicId, "conversation.list") with { Context = listing }, Ct);
        var aboutThePerson = await service.CreateAsync(
            ProviderOp(campaign.PublicId, "conversation.list") with { ContactId = contact.PublicId, Context = (JsonObject)listing.DeepClone() },
            Ct);

        Assert.Null(aboutTheCampaign.ContactId);
        Assert.Equal(contact.PublicId, aboutThePerson.ContactId);
        Assert.Equal("inbound", (string?)aboutThePerson.Context["input"]!["source"]);
    }

    [Fact]
    public async Task An_ai_role_item_carries_whatever_its_planner_wrote()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = Seed(db, WorkItemFactory.NewCampaign());
        var service = NewService(db);

        var item = await service.CreateAsync(
            new WorkItemCreateRequest(
                campaign.PublicId,
                WorkItemKind.AiRole,
                "researcher",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                new JsonObject { ["input"] = "whatever the brief says" },
                null,
                null,
                null),
            Ct);

        Assert.Equal("whatever the brief says", (string?)item.Context["input"]);
    }

    [Fact]
    [Critical(Family.R3, "context.input at update")]
    public async Task Rewriting_the_arguments_is_measured_against_the_items_own_operation()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", Membership());
        var service = NewService(db);
        var replacement = Membership();
        replacement["channel"] = 7;

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = replacement } }, Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input/channel", detail.Field);
        Assert.Equal("invalid", detail.Code);
    }

    /// <summary>A patch that rewrites the arguments reads the provider's slot as the create does: an object is kept, anything else refused.</summary>
    [Fact]
    public async Task A_patch_reads_the_provider_slot_as_the_create_does()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", Membership());
        var service = NewService(db);
        var refusedInput = Membership();
        refusedInput["provider"] = new JsonArray("mon");

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = refusedInput } }, Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal(("context.input/provider", "invalid"), (detail.Field, detail.Code));
        Assert.StartsWith("Expected object here", detail.Message, StringComparison.Ordinal);

        var admitted = Membership();
        admitted["provider"] = ProviderObject();
        var updated = await service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = admitted } }, Ct);

        Assert.True(
            JsonNode.DeepEquals(ProviderObject(), updated.Context["input"]!["provider"]),
            $"The slot was kept as {updated.Context["input"]!["provider"]?.ToJsonString() ?? "nothing"}.");
    }

    [Fact]
    public async Task Arguments_the_contract_accepts_replace_the_ones_the_item_held()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", Membership());
        var service = NewService(db);
        var replacement = Membership();
        replacement["list"]!["external_id"] = "lst_9";

        var updated = await service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = replacement } }, Ct);

        Assert.Equal("lst_9", (string?)updated.Context["input"]!["list"]!["external_id"]);
    }

    /// <summary>
    /// A patch that rewrites the arguments is measured by the same reading as the create, shared definitions
    /// included: a sender the definition accepts is kept, and one it refuses is refused inside the sender.
    /// </summary>
    [Fact]
    public async Task Rewritten_arguments_that_name_a_shared_definition_replace_the_ones_the_item_held()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "message.send", Message());
        var service = NewService(db);
        var replacement = Message();
        replacement["sender"]!["external_id"] = "s_14";

        var updated = await service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = replacement } }, Ct);

        Assert.Equal("s_14", (string?)updated.Context["input"]!["sender"]!["external_id"]);
    }

    [Fact]
    public async Task A_rewritten_sender_its_shared_definition_refuses_is_reported_inside_the_sender()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "message.send", Message());
        var service = NewService(db);
        var replacement = Message();
        replacement["sender"]!["external_id"] = 14;

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = replacement } }, Ct));

        var detail = Assert.Single(error.Details!);
        Assert.True(detail.Field == "context.input/sender/external_id", $"The sender was refused at {detail.Field}: {detail.Message}");
        Assert.Equal("invalid", detail.Code);
    }

    [Fact]
    public async Task Removing_the_arguments_an_operation_needs_is_refused()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", Membership());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.UpdateAsync(Patch(item.PublicId) with { Unset = ["input"] }, Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input", detail.Field);
        Assert.Equal("required", detail.Code);
    }

    [Fact]
    public async Task Writing_nothing_into_the_reserved_key_is_the_same_as_taking_the_arguments_away()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", Membership());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.UpdateAsync(Patch(item.PublicId) with { Set = new JsonObject { ["input"] = null } }, Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input", detail.Field);
        Assert.Equal("required", detail.Code);
    }

    [Fact]
    public async Task An_unset_wins_over_a_set_of_the_same_key_exactly_as_the_patch_applies_it()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", Membership());
        var service = NewService(db);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.UpdateAsync(
                Patch(item.PublicId) with { Set = new JsonObject { ["input"] = Membership() }, Unset = ["input"] },
                Ct));

        var detail = Assert.Single(error.Details!);
        Assert.Equal("context.input", detail.Field);
        Assert.Equal("required", detail.Code);
    }

    [Fact]
    public async Task A_patch_that_leaves_the_arguments_alone_is_not_measured_again()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "list_membership.add", input: null);
        var service = NewService(db);

        var updated = await service.UpdateAsync(Patch(item.PublicId) with { Priority = Optional<int>.Of(5) }, Ct);

        Assert.Equal(5, updated.Priority);
    }

    [Fact]
    public async Task An_ai_role_items_context_is_still_its_own_business()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var campaign = WorkItemFactory.NewCampaign();
        var item = WorkItemFactory.NewAiRole(campaign);
        db.WorkItems.Add(item);
        db.SaveChanges();
        var service = NewService(db);

        var updated = await service.UpdateAsync(
            Patch(item.PublicId) with { Set = new JsonObject { ["input"] = "a sentence, not arguments" } },
            Ct);

        Assert.Equal("a sentence, not arguments", (string?)updated.Context["input"]);
    }

    [Fact]
    public async Task An_item_whose_operation_this_build_no_longer_publishes_is_left_to_fail_at_the_claim()
    {
        using var database = new TestDatabase();
        using var db = database.Open();
        var item = SeedProviderOp(db, "contacts.enroll", input: null);
        var service = NewService(db);

        var updated = await service.UpdateAsync(
            Patch(item.PublicId) with { Set = new JsonObject { ["input"] = new JsonObject { ["campaign"] = "cmp_provider_7" } } },
            Ct);

        Assert.Equal("cmp_provider_7", (string?)updated.Context["input"]!["campaign"]);
    }

    private static WorkItemService NewService(JasonDbContext db)
    {
        var clock = new FixedClock(Noon);
        return new WorkItemService(db, new JournalWriter(clock), clock, TestCanceller.New(clock), TestOptions.PluginSettings());
    }

    private static WorkItemCreateRequest ProviderOp(string? campaignId, string operation) =>
        new(campaignId, WorkItemKind.ProviderOp, null, operation, null, null, null, null, null, null, null, null, null, null, null, null);

    private static WorkItemUpdateRequest Patch(string workItemId) =>
        new(workItemId, null, null, default, default, default, default, default, default, default, default, null, null);

    /// <summary>A complete set of <c>list_membership.add</c> arguments, as a planner would write them.</summary>
    private static JsonObject Membership() => new()
    {
        ["list"] = new JsonObject { ["external_id"] = "lst_7" },
        ["channel"] = "email",
    };

    /// <summary>What a provider's own skills might put in the slot: nested members, and text that is not ASCII.</summary>
    private static JsonObject ProviderObject() => new()
    {
        ["send_window"] = new JsonObject { ["days"] = new JsonArray("mon", "tue"), ["label"] = "café de mañana" },
        ["notes"] = new JsonArray(1, true, null),
    };

    /// <summary>A complete set of <c>message.send</c> arguments: an email, from an account <c>sender.list</c> listed.</summary>
    private static JsonObject Message() => new()
    {
        ["channel"] = "email",
        ["sender"] = new JsonObject { ["external_id"] = "s_12", ["address"] = "sales@example.com" },
        ["message"] = new JsonObject
        {
            ["format"] = "email",
            ["subject"] = "The Lisbon meetup",
            ["body"] = "Hi Marta, thanks for the chat at the meetup.",
        },
    };

    private static Campaign Seed(JasonDbContext db, Campaign campaign)
    {
        db.Campaigns.Add(campaign);
        db.SaveChanges();
        return campaign;
    }

    private static WorkItem SeedProviderOp(JasonDbContext db, string operation, JsonObject? input)
    {
        var item = WorkItemFactory.NewProviderOp(WorkItemFactory.NewCampaign(), operation);
        if (input is not null)
        {
            item.Context = new JsonObject { ["input"] = input };
        }

        db.WorkItems.Add(item);
        db.SaveChanges();
        return item;
    }
}
