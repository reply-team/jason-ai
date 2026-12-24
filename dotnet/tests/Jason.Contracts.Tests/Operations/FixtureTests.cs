using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Events;
using Jason.Contracts.Feedback;
using Jason.Contracts.Subscriptions;
using Jason.Contracts.Json;
using Jason.Contracts.Notifications;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Tests;

namespace Jason.Contracts.Tests.OperationContracts;

/// <summary>
/// The published fixtures, run through the same code the runtime runs. A plugin author checks their work against
/// these files; this is what stops the files and the code drifting apart.
/// </summary>
public class FixtureTests
{
    public static TheoryData<string> Inputs() => Files("input");

    public static TheoryData<string> Outcomes() => Files("outcome");

    // Critical: fixtures executed, a sample across the catalog.
    public static TheoryData<string> CriticalInputs() =>
        CriticalRows.Mark(Inputs(), Family.R3, data => data is
            ["docs/contracts/fixtures/campaign.activate/input-a-fraction-of-a-person.json"]
            or ["docs/contracts/fixtures/engagement.summarize/input-a-span-of-dates-for-a-campaign-linked-now.json"]
            or ["docs/contracts/fixtures/social_invitation.send/input-without-a-note.json"]);

    // Critical: outcome classification from fixtures, a sample.
    public static TheoryData<string> CriticalOutcomes() =>
        CriticalRows.Mark(Outcomes(), Family.R1, data => data is
            ["docs/contracts/fixtures/campaign.activate/outcome-a-negative-count.json"]
            or ["docs/contracts/fixtures/conversation.reply/outcome-pins-the-contact.json"]
            or ["docs/contracts/fixtures/social_invitation.send/outcome-suppressed.json"]);

    public static TheoryData<string> Previews() => Files("preview");

    private static TheoryData<string> Files(string prefix)
    {
        var data = new TheoryData<string>();
        foreach (var file in ContractFiles.FixtureFiles(prefix))
        {
            data.Add(ContractFiles.Relative(file));
        }

        return data;
    }

    private static JsonObject Read(string relative) =>
        (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(ContractFiles.Root, relative)))!;

    [Fact]
    [Critical(Family.R3, "no operation without fixtures")]
    public void Every_published_operation_has_fixtures_of_both_kinds()
    {
        var inputs = ContractFiles.FixtureFiles("input").Select(Read).ToList();
        var outcomes = ContractFiles.FixtureFiles("outcome").Select(Read).ToList();

        Assert.NotEmpty(OperationCatalog.All);
        Assert.NotEmpty(DeliveryCatalog.All);
        Assert.NotEmpty(EventsCatalog.All);
        Assert.NotEmpty(SubscriptionCatalog.All);
        Assert.NotEmpty(FeedbackCatalog.All);
        foreach (var id in OperationCatalog.All.Select(contract => contract.Id)
            .Concat(DeliveryCatalog.All.Select(contract => contract.Id))
            .Concat(EventsCatalog.All.Select(contract => contract.Id))
            .Concat(SubscriptionCatalog.All.Select(contract => contract.Id))
            .Concat(FeedbackCatalog.All.Select(contract => contract.Id)))
        {
            Assert.Contains(inputs, fixture => (string?)fixture["operation"] == id);
            Assert.Contains(outcomes, fixture => (string?)fixture["operation"] == id);
        }
    }

    /// <summary>
    /// Every operation that finds the provider's contact for its person — <c>find_or_create</c> or <c>find_only</c> —
    /// publishes the answer that pins it: <c>outcome-pins-the-contact.json</c>, a success whose <c>expect.pinned</c>
    /// names the contact, so a plugin author reads what the runtime writes down from the identifier their lookup found.
    /// </summary>
    [Fact]
    public void Every_operation_that_finds_the_person_publishes_the_answer_that_pins_them()
    {
        var finding = OperationCatalog.All
            .Where(contract => contract.Preflight.ProviderContact is ProviderContact.FindOrCreate or ProviderContact.FindOnly)
            .ToList();

        Assert.NotEmpty(finding);
        foreach (var contract in finding)
        {
            var path = Path.Combine(ContractFiles.Fixtures, contract.Id, "outcome-pins-the-contact.json");
            Assert.True(File.Exists(path), $"{contract.Id} finds the provider's contact and publishes no {ContractFiles.Relative(path)}.");

            var expected = (JsonObject)Read(ContractFiles.Relative(path))["expect"]!;
            Assert.Equal("succeeded", (string?)expected["status"]);
            Assert.True(
                expected["pinned"]?["contact"] is JsonValue pinned && pinned.GetValueKind() == JsonValueKind.String,
                $"{ContractFiles.Relative(path)} pins no contact: {expected.ToJsonString()}");
        }
    }

    /// <summary>
    /// Every operation that may create the person — <c>find_or_create</c> — publishes the refusal that keeps it from
    /// creating a second one: <c>outcome-contact-not-unique.json</c>, two of the provider's contacts under the consumed
    /// value, failed and permanent, so a plugin author reads that the lookup is never guessed past into an import.
    /// </summary>
    [Fact]
    public void Every_operation_that_may_create_the_person_publishes_the_refusal_of_two_held()
    {
        var creating = OperationCatalog.All.Where(contract => contract.Preflight.ProviderContact == ProviderContact.FindOrCreate).ToList();

        Assert.NotEmpty(creating);
        foreach (var contract in creating)
        {
            var path = Path.Combine(ContractFiles.Fixtures, contract.Id, "outcome-contact-not-unique.json");
            Assert.True(File.Exists(path), $"{contract.Id} may create the person and publishes no {ContractFiles.Relative(path)}.");

            var fixture = Read(ContractFiles.Relative(path));
            var answered = (string?)fixture["outcome"]?["error"]?["code"];
            var expected = (JsonObject)fixture["expect"]!;
            Assert.True(
                answered == "contact_not_unique" && (string?)expected["status"] == "failed" && (string?)expected["class"] == "permanent",
                $"{ContractFiles.Relative(path)} answers {answered ?? "no code"} and expects {expected.ToJsonString()}.");
        }
    }

    /// <summary>
    /// A preview is proven by rendering it, so an operation that declares one has fixtures that render it, and one
    /// that declares none has nothing to render. An operation nobody approves declares none (the document tests hold
    /// that), so it has no preview fixtures either.
    /// </summary>
    [Fact]
    public void An_operation_has_preview_fixtures_exactly_when_it_declares_a_preview()
    {
        var previews = ContractFiles.FixtureFiles("preview").Select(Read).ToList();

        Assert.All(OperationCatalog.All, contract =>
        {
            var rendered = previews.Any(fixture => (string?)fixture["operation"] == contract.Id);
            Assert.True(
                rendered == contract.Preview is not null,
                contract.Preview is null
                    ? $"{contract.Id} declares no preview, yet a preview fixture renders one for it."
                    : $"{contract.Id} declares a preview and no fixture renders it.");
        });
    }

    /// <summary>
    /// What a person deciding will read, rendered from an input the schema accepts. The summary is compared whole,
    /// because the words around the values are the half of the preview a pointer check cannot see. The example of a
    /// template is compared whole too, and a fixture that expects none holds the preview to having none.
    /// </summary>
    [Theory]
    [MemberData(nameof(Previews))]
    public void A_preview_fixture_says_what_a_person_deciding_will_read(string relative)
    {
        var fixture = Read(relative);
        var contract = Operation(fixture, relative);
        var input = fixture["input"];

        Assert.True(contract.Preview is not null, $"{relative} renders a preview {contract.Id} does not declare.");
        var problems = SchemaValidator.Validate(input, contract.InputSchema);
        Assert.True(problems.Count == 0, $"{relative} renders an input the schema refuses at {Listed([.. problems.Select(problem => problem.Pointer)])}.");

        var expected = Assert.IsType<JsonObject>(fixture["expect"]);
        Assert.True(
            expected.All(member => member.Key is "summary" or "highlights" or "example"),
            $"{relative} expects something other than a summary, its highlights and an example.");
        Assert.Equal((string?)expected["summary"], contract.Preview.Summary.Render(input));

        var highlights = Assert.IsType<JsonObject>(expected["highlights"]);
        var rendered = contract.Preview.Highlight(input);
        Assert.True(
            JsonNode.DeepEquals(highlights, rendered),
            $"{relative} expects the highlights {highlights.ToJsonString()}; the preview carries {rendered.ToJsonString()}.");

        var example = contract.Preview.Example(input);
        Assert.True(
            JsonNode.DeepEquals(expected["example"], example),
            $"{relative} expects the example {expected["example"]?.ToJsonString() ?? "to be absent"}; the preview carries {example?.ToJsonString() ?? "none"}.");
    }

    /// <summary>
    /// The load check walks plain properties only, so a pointer behind a reference — a contact's name, the
    /// campaign's — is proven here instead: each placeholder and each highlight has to name a real value in at least
    /// one fixture, or a misspelling would render a dash for every person anybody is ever asked about.
    /// </summary>
    [Fact]
    public void Every_pointer_a_preview_uses_names_a_value_in_at_least_one_of_its_fixtures()
    {
        var previews = ContractFiles.FixtureFiles("preview").Select(Read).ToList();

        foreach (var contract in OperationCatalog.All.Where(contract => contract.Preview is not null))
        {
            var inputs = previews.Where(fixture => (string?)fixture["operation"] == contract.Id).Select(fixture => fixture["input"]).ToList();
            foreach (var pointer in contract.Preview!.Summary.Pointers.Concat(contract.Preview.Highlights).Distinct(StringComparer.Ordinal))
            {
                Assert.True(
                    inputs.Exists(input => PreviewPointer.Parse(pointer).Resolve(input) is not null),
                    $"No preview fixture of {contract.Id} holds a value at `{pointer}`, so nothing shows that the pointer names one.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(CriticalInputs))]
    public void An_input_fixture_says_what_the_validator_will_say(string relative)
    {
        var fixture = Read(relative);
        var problems = InputProblems(fixture, relative);

        if (fixture["expect"] is JsonValue)
        {
            Assert.Equal("valid", (string?)fixture["expect"]);
            Assert.Empty(problems);
            return;
        }

        TheStatedProblemsAndNoOthers(relative, (JsonObject)fixture["expect"]!, problems);
    }

    [Theory]
    [MemberData(nameof(CriticalOutcomes))]
    public void An_outcome_fixture_says_what_the_runtime_will_make_of_that_answer(string relative)
    {
        var fixture = Read(relative);
        var outcome = JsonSerializer.Deserialize<PluginOutcome>(fixture["outcome"]!.ToJsonString(), JasonJson.Options)!;
        var expected = (JsonObject)fixture["expect"]!;
        var status = (string)expected["status"]!;

        if (Delivery(fixture, relative) is { } delivery)
        {
            ADeliveryOutcome(relative, delivery, outcome, expected, status);
            return;
        }

        if (Events(fixture, relative) is { } events)
        {
            AnEventsOutcome(relative, events, outcome, expected, status);
            return;
        }

        if (Subscription(fixture, relative) is { } subscription)
        {
            ASubscriptionOutcome(relative, subscription, outcome, expected, status);
            return;
        }

        if (Feedback(fixture, relative) is { } feedback)
        {
            AFeedbackOutcome(relative, feedback, outcome, expected, status);
            return;
        }

        var contract = Operation(fixture, relative);

        var resultProblems = outcome.Status == OutcomeStatus.Succeeded
            ?
            [
                .. OutcomeContract.CheckResult(contract, outcome.Result),
                .. OutcomeContract.CheckExternalIds(contract, outcome.ExternalIds),
                .. OutcomeContract.CheckReference(contract, outcome.Result, outcome.ExternalIds),
            ]
            : new List<SchemaProblem>();

        Assert.True(
            status == "failed" || !expected.ContainsKey("package_settles_by_key"),
            $"{relative} names package_settles_by_key on an outcome that did not fail, where no package is asked anything.");
        Assert.True(
            status == "failed" || !expected.ContainsKey("held"),
            $"{relative} says whether a block holds the work of an outcome that did not fail, where no block is named.");

        switch (status)
        {
            case "succeeded":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                Assert.Empty(resultProblems);
                Assert.False((bool)expected["retriable"]!, "A succeeded outcome is never repeated.");
                if (expected["pinned"] is JsonObject pins)
                {
                    // A success's identifiers are beside its result, every one of a declared kind, so all of them are written
                    // down — on the contact or the campaign they name, except the reference of the act the work item made the
                    // provider take, which pins no entity and is kept on the attempt and in the result alone.
                    var written = new JsonObject();
                    foreach (var (kind, value) in outcome.ExternalIds ?? [])
                    {
                        if (contract.ExternalIds[kind].Entity != PinnedEntity.WorkItem)
                        {
                            written[kind] = value?.DeepClone();
                        }
                    }

                    Assert.Equal(pins.ToJsonString(), written.ToJsonString());
                }

                break;

            case "failed":
                Assert.Equal(OutcomeStatus.Failed, outcome.Status);
                Assert.NotNull(outcome.Error);
                TheFailureTheOperationDeclares(relative, contract, outcome.Error);
                var passed = OutcomeContract.CheckFailure(contract, outcome.Error);
                Assert.True(passed is null, $"{relative} shows a failure the runtime's check refuses: {passed?.Pointer} {passed?.Message}");
                var recorded = OutcomeContract.Recorded(outcome.Error, out var blockProblems);
                Assert.Equal(Class(expected), recorded);
                TheBlockTheFailureCarries(relative, expected, outcome.Error, blockProblems);
                TheBlockHoldsTheWorkAsTheDocumentSays(relative, contract, expected, recorded);

                // Where the operation settles a lost answer by the work item's key, a repeat rests on the package's word,
                // so the fixture says which package answered; no other failure names one.
                var keyed = OutcomeContract.SettlesByKey(contract) && recorded == FailureClass.Ambiguous;
                Assert.True(
                    keyed == expected.ContainsKey("package_settles_by_key"),
                    $"{relative} {(keyed ? "leaves out" : "names")} package_settles_by_key, which a failure states exactly where its operation settles a lost answer by the key.");
                var listed = keyed && (bool)expected["package_settles_by_key"]!;
                Assert.Equal(OutcomeContract.Retriable(recorded, contract, listed), (bool)expected["retriable"]!);
                TheIdentifiersTheFailureLeaves(relative, contract, expected, outcome);
                break;

            case "result_invalid" when outcome.Status == OutcomeStatus.Failed:

                // A failure outside the declared codes is refused at the half of it that is wrong, by the check the
                // runtime holds every failed answer to.
                Assert.NotNull(outcome.Error);
                var outside = OutcomeContract.CheckFailure(contract, outcome.Error);
                Assert.True(outside is not null, $"{relative} expects `result_invalid` of a failure its operation's check passes.");
                TheStatedProblemsAndNoOthers(relative, expected, [outside]);
                Assert.Equal(FailureClass.Ambiguous, Class(expected));
                Assert.False((bool)expected["retriable"]!, "A failure outside the contract is deterministic, so a repeat would only fail the same way again.");
                break;

            case "result_invalid":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                TheStatedProblemsAndNoOthers(relative, expected, resultProblems);
                Assert.Equal(FailureClass.Ambiguous, Class(expected));
                Assert.False((bool)expected["retriable"]!, "A shape error is deterministic, so repeating it can only spend budget.");
                break;

            default:
                Assert.Fail($"{relative} expects the unknown status `{status}`.");
                break;
        }
    }

    /// <summary>
    /// What a failed answer leaves behind. A failed outcome may still carry identifiers, and the answer-lost case
    /// is where they matter most — the effect happened, the answer did not come back, and the identifier is the
    /// only trace — so a declared kind is written down by the same rule as on a success. An undeclared kind does
    /// <b>not</b> turn the outcome into a shape error the way it would on a success: replacing the failure the
    /// plugin reported with "your identifier was wrong" would hide the reason the operation failed. That
    /// asymmetry is deliberate, and this is what executes it.
    /// </summary>
    /// <remarks>
    /// Identifiers travel on the error rather than beside the result: that is where <c>host.fail</c> puts them
    /// and the only place the runtime reads them, so a fixture showing them anywhere else would teach a plugin
    /// author to return a pin that is silently dropped.
    /// </remarks>
    private static void TheIdentifiersTheFailureLeaves(string relative, OperationContract contract, JsonObject expected, PluginOutcome outcome)
    {
        Assert.True(
            outcome.ExternalIds is null,
            $"{relative} puts identifiers beside the result of a failed outcome; a failure carries them on its error.");

        var refused = OutcomeContract.CheckExternalIds(contract, outcome.Error!.ExternalIds, OutcomeContract.OnTheError);
        if (expected["invalid"] is JsonArray)
        {
            TheStatedProblemsAndNoOthers(relative, expected, refused);
        }
        else
        {
            Assert.True(refused.Count == 0, $"{relative} returns an identifier {contract.Id} does not declare without saying so.");
        }

        var pinned = new JsonObject();
        foreach (var (kind, value) in outcome.Error.ExternalIds ?? [])
        {
            if (contract.ExternalIds.ContainsKey(kind) && !refused.Any(problem => problem.Pointer.EndsWith("/" + kind, StringComparison.Ordinal)))
            {
                pinned[kind] = value?.DeepClone();
            }
        }

        Assert.Equal(
            (expected["pinned"] as JsonObject ?? []).ToJsonString(),
            pinned.ToJsonString());
    }

    /// <summary>
    /// What a failure says about a block. A blocked failure states <c>expect.block</c>: <c>"kept"</c> where the block
    /// satisfies its contract and stays beside the error, or the problems the check reports where it does not, and then
    /// the failure is recorded permanent. Any other class states no block, because it carries none.
    /// </summary>
    private static void TheBlockTheFailureCarries(string relative, JsonObject expected, OutcomeError error, IReadOnlyList<SchemaProblem> problems)
    {
        if (error.Class != FailureClass.Blocked)
        {
            Assert.True(expected["block"] is null, $"{relative} expects a block of a `{Name(error.Class)}` failure, which carries none.");
            Assert.True(error.Block is null, $"{relative} puts a block on a `{Name(error.Class)}` failure; the block is only ever beside `blocked`.");
            return;
        }

        switch (expected["block"])
        {
            case JsonValue kept:
                Assert.Equal("kept", (string?)kept);
                Assert.True(problems.Count == 0, $"{relative} keeps its block, and the check says {Listed([.. problems.Select(problem => problem.Pointer + " " + problem.Reason)])}.");
                break;

            case JsonObject refused:
                TheStatedProblemsAndNoOthers(relative, refused, problems);
                break;

            default:
                Assert.Fail($"{relative} is a blocked failure and does not say what becomes of its block.");
                break;
        }
    }

    /// <summary>
    /// Whether the work waits on the block its failure names. A failure recorded <c>blocked</c> states <c>expect.held</c>:
    /// true where the operation's document says <c>dispatch.under_provider_block: waits</c>, so the item parks on the
    /// block and is released when it clears, and false where it says <c>runs</c>, so the failure ends the item. No other
    /// failure states it.
    /// </summary>
    private static void TheBlockHoldsTheWorkAsTheDocumentSays(string relative, OperationContract contract, JsonObject expected, FailureClass recorded)
    {
        if (recorded != FailureClass.Blocked)
        {
            Assert.True(!expected.ContainsKey("held"), $"{relative} says whether a block holds the work of a failure recorded `{Name(recorded)}`, which names no block.");
            return;
        }

        var waits = contract.Dispatch.UnderProviderBlock == UnderProviderBlock.Waits;
        Assert.True(
            expected["held"] is JsonValue held && held.TryGetValue<bool>(out var stated) && stated == waits,
            $"{relative} is recorded `blocked` and states held {expected["held"]?.ToJsonString() ?? "nowhere"}; {contract.Id} {(waits ? "waits" : "runs")} under a provider block.");
    }

    /// <summary>
    /// A refusal of the provider's object points into it from the input's root, as every pointer the runtime writes about
    /// the slot does: <c>/args/provider/…</c> in the composed input the package was handed, never a path relative to the
    /// object itself, which would read as a key of the input.
    /// </summary>
    [Fact]
    public void A_refusal_of_the_provider_s_object_points_from_the_input_s_root()
    {
        var pointers = ContractFiles.FixtureFiles("outcome").Select(Read)
            .Select(fixture => fixture["outcome"]?["error"])
            .Where(error => (string?)error?["code"] == UnjudgedOutcomeCodes.ProviderInputInvalid && error?["details"]?["pointer"] is not null)
            .Select(error => (string)error!["details"]!["pointer"]!)
            .ToList();

        Assert.NotEmpty(pointers);
        Assert.All(pointers, pointer => Assert.StartsWith($"/args/{OperationContract.ProviderSlot}/", pointer, StringComparison.Ordinal));
    }

    /// <summary>
    /// The blocked answer is published for a send, an invitation, a reply, a read, a take-back and an opt-out, and a block
    /// outside its contract beside them, so a plugin author sees both what is kept and what is refused, and both work the
    /// block holds and work it lets run.
    /// </summary>
    [Fact]
    public void A_blocked_answer_is_published_kept_and_refused()
    {
        var blocked = ContractFiles.FixtureFiles("outcome").Select(Read)
            .Where(fixture => (string?)fixture["outcome"]?["error"]?["class"] == "blocked")
            .ToList();

        foreach (var operation in new[] { "message.send", "social_invitation.send", "conversation.reply", "sender.list", "message.cancel", "optout.record" })
        {
            Assert.Contains(blocked, fixture => (string?)fixture["operation"] == operation && fixture["expect"]!["block"] is JsonValue kept && (string?)kept == "kept");
        }

        Assert.Contains(blocked, fixture => fixture["expect"]!["block"] is JsonObject && (string?)fixture["expect"]!["class"] == "permanent");
        Assert.Contains(blocked, fixture => fixture["expect"]!["held"] is JsonValue held && (bool)held);
        Assert.Contains(blocked, fixture => fixture["expect"]!["held"] is JsonValue held && !(bool)held);
    }

    /// <summary>
    /// A failure a fixture shows is one its operation declares, filed under the class the document files it under.
    /// The class is what the runtime reads, so a code the document never listed teaches a plugin author to report
    /// something no operation accepts, and a code shown under the wrong class teaches the opposite of the document:
    /// repeat where the contract says stop, or stop where it says repeat. The exceptions are the codes reserved beside
    /// every operation (<see cref="UnjudgedOutcomeCodes.Reserved"/>), which no operation declares and which a fixture
    /// shows under the one class each passes under.
    /// </summary>
    private static void TheFailureTheOperationDeclares(string relative, OperationContract contract, OutcomeError error)
    {
        if (UnjudgedOutcomeCodes.Reserves(error.Class, error.Code))
        {
            return;
        }

        var declared = contract.FailureCodes.SingleOrDefault(code => string.Equals(code.Code, error.Code, StringComparison.Ordinal));

        Assert.True(
            declared is not null,
            $"{relative} reports `{error.Code}`, which {contract.Id} does not declare. It declares "
            + string.Join(", ", contract.FailureCodes.Select(code => "`" + code.Code + "`")) + ".");
        Assert.True(
            declared.Class == error.Class,
            $"{relative} reports `{error.Code}` as `{Name(error.Class)}`; {contract.Id} declares it as `{Name(declared.Class)}`.");
    }

    /// <summary>
    /// What a fixture says is wrong, held against what the runtime reports. One routine serves both kinds, because
    /// both are answering the same question about the same validator. A fixture that claimed only "something is
    /// wrong" would go on passing while the document was broken somewhere nobody meant, so the pointers are
    /// compared as a sorted set; and where a fixture names the reason as well — one of the reason codes the
    /// package publishes, which travels outwards as the code of an API error rather than staying inside the
    /// runtime — that is held against the report too, so that a constraint quietly changing kind at that pointer
    /// fails here rather than passing for a reason nobody wrote down. The named preferences' value fixtures are held by
    /// the same routine, for the same reason.
    /// </summary>
    internal static void TheStatedProblemsAndNoOthers(string relative, JsonObject expected, IReadOnlyList<SchemaProblem> problems)
    {
        var stated = expected["invalid"] as JsonArray;

        Assert.True(stated is not null, $"{relative} says the document is invalid without saying what is invalid about it.");
        Assert.NotEmpty(stated);
        Assert.Equal(
            stated.Select(Pointer).Order(StringComparer.Ordinal).ToList(),
            problems.Select(problem => problem.Pointer).Order(StringComparer.Ordinal).ToList());

        // Where a fixture names the reason at every entry for a pointer, the set at that pointer is compared for
        // equality rather than for membership: "one of the problems here is the one I named" goes on passing
        // after that pointer grows a second problem nobody meant, which is exactly the drift this exists to catch.
        foreach (var group in stated.OfType<JsonObject>().GroupBy(entry => (string)entry["pointer"]!, StringComparer.Ordinal))
        {
            var reasons = group.Select(entry => (string?)entry["reason"]).ToList();
            if (reasons.Exists(reason => reason is null))
            {
                continue;
            }

            var named = reasons.OfType<string>().Order(StringComparer.Ordinal).ToList();
            var reported = problems.Where(problem => problem.Pointer == group.Key).Select(problem => problem.Reason).Order(StringComparer.Ordinal).ToList();

            Assert.True(
                named.SequenceEqual(reported, StringComparer.Ordinal),
                $"{relative} says `{group.Key}` fails with {Listed(named)}; the validator reports {Listed(reported)} there.");
        }
    }

    /// <summary>An entry of <c>invalid</c> is a pointer, or a pointer with the reason the fixture means by it.</summary>
    private static string Pointer(JsonNode? entry) =>
        entry is JsonObject stated ? (string)stated["pointer"]! : (string)entry!;

    private static string Listed(IReadOnlyList<string> reasons) =>
        reasons.Count == 0 ? "nothing" : string.Join(", ", reasons.Select(reason => "`" + reason + "`"));

    /// <summary>
    /// What a delivery outcome means: a success is a result the output schema accepts and no identifiers, because a
    /// delivery pins nothing; a failure is one the contract declares under its class; and a delivery is repeated only
    /// where it failed transiently, once.
    /// </summary>
    private static void ADeliveryOutcome(string relative, DeliveryContract contract, PluginOutcome outcome, JsonObject expected, string status)
    {
        var resultProblems = outcome.Status == OutcomeStatus.Succeeded
            ? [.. contract.CheckResult(outcome.Result), .. DeliveryContract.CheckExternalIds(outcome.ExternalIds)]
            : new List<SchemaProblem>();

        switch (status)
        {
            case "succeeded":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                Assert.Empty(resultProblems);
                Assert.False((bool)expected["retriable"]!, "A delivered pointer is never sent again.");
                break;

            case "failed":
                Assert.Equal(OutcomeStatus.Failed, outcome.Status);
                Assert.NotNull(outcome.Error);
                Assert.Equal(Class(expected), outcome.Error.Class);
                var declared = contract.FailureCodes.SingleOrDefault(code => string.Equals(code.Code, outcome.Error.Code, StringComparison.Ordinal));
                Assert.True(declared is not null, $"{relative} reports `{outcome.Error.Code}`, which {contract.Id} does not declare.");
                Assert.Equal(declared.Class, outcome.Error.Class);
                Assert.Equal(DeliveryContract.Retriable(outcome.Error.Class), (bool)expected["retriable"]!);
                break;

            case "result_invalid":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                TheStatedProblemsAndNoOthers(relative, expected, resultProblems);
                Assert.Equal(FailureClass.Ambiguous, Class(expected));
                Assert.False((bool)expected["retriable"]!, "A pointer that may have arrived is not sent twice.");
                break;

            default:
                Assert.Fail($"{relative} expects the unknown status `{status}`.");
                break;
        }
    }

    /// <summary>
    /// What a read's outcome means: a success is a page the output schema accepts and no identifiers, because a read
    /// finds pins and writes none; a failure is one the contract declares under its class; and a read that failed is
    /// read again at the doubled cadence where the failure may pass by itself — transient, or ambiguous, which an
    /// answer outside the contract is — and after a day where it will not.
    /// </summary>
    private static void AnEventsOutcome(string relative, EventsContract contract, PluginOutcome outcome, JsonObject expected, string status)
    {
        var resultProblems = outcome.Status == OutcomeStatus.Succeeded
            ? [.. contract.CheckResult(outcome.Result), .. EventsContract.CheckExternalIds(outcome.ExternalIds)]
            : new List<SchemaProblem>();

        switch (status)
        {
            case "succeeded":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                Assert.True(resultProblems.Count == 0, $"{relative} succeeds with an answer refused at {Listed([.. resultProblems.Select(problem => problem.Pointer + " " + problem.Reason)])}.");
                Assert.False((bool)expected["retriable"]!, "A page that was read is not read again.");
                break;

            case "failed":
                Assert.Equal(OutcomeStatus.Failed, outcome.Status);
                Assert.NotNull(outcome.Error);
                Assert.Equal(Class(expected), outcome.Error.Class);
                var declared = contract.FailureCodes.SingleOrDefault(code => string.Equals(code.Code, outcome.Error.Code, StringComparison.Ordinal));
                Assert.True(declared is not null, $"{relative} reports `{outcome.Error.Code}`, which {contract.Id} does not declare.");
                Assert.Equal(declared.Class, outcome.Error.Class);
                Assert.Equal(EventsContract.Retriable(outcome.Error.Class), (bool)expected["retriable"]!);
                break;

            case "result_invalid":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                TheStatedProblemsAndNoOthers(relative, expected, resultProblems);
                Assert.Equal(FailureClass.Ambiguous, Class(expected));
                Assert.Equal(EventsContract.Retriable(FailureClass.Ambiguous), (bool)expected["retriable"]!);
                break;

            default:
                Assert.Fail($"{relative} expects the unknown status `{status}`.");
                break;
        }
    }

    /// <summary>
    /// What a handler's outcome means: a success is an answer the output schema accepts — the envelope for the next
    /// handler — and no identifiers, because a handler pins nothing; anything else beside a success is the runtime's
    /// validation failure. A failure is the handler's own, under its own code and class, since a handler declares its
    /// codes nowhere; only a transient one is tried again.
    /// </summary>
    private static void ASubscriptionOutcome(string relative, SubscriptionContract contract, PluginOutcome outcome, JsonObject expected, string status)
    {
        var resultProblems = outcome.Status == OutcomeStatus.Succeeded
            ? [.. contract.CheckResult(outcome.Result), .. SubscriptionContract.CheckExternalIds(outcome.ExternalIds)]
            : new List<SchemaProblem>();

        switch (status)
        {
            case "succeeded":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                Assert.True(resultProblems.Count == 0, $"{relative} succeeds with an answer refused at {Listed([.. resultProblems.Select(problem => problem.Pointer + " " + problem.Reason)])}.");
                Assert.False((bool)expected["retriable"]!, "A line a handler took is not handed to it again.");
                break;

            case "failed":
                Assert.Equal(OutcomeStatus.Failed, outcome.Status);
                Assert.NotNull(outcome.Error);
                Assert.Equal(Class(expected), outcome.Error.Class);
                Assert.Equal(SubscriptionContract.Retriable(outcome.Error.Class), (bool)expected["retriable"]!);
                break;

            case "result_invalid":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                TheStatedProblemsAndNoOthers(relative, expected, resultProblems);
                Assert.Equal(FailureClass.Validation, Class(expected));
                Assert.Equal(SubscriptionContract.AnswerInvalid, (string?)expected["code"]);
                Assert.False((bool)expected["retriable"]!, "An answer outside the contract is deterministic, so a repeat would only break it again.");
                break;

            default:
                Assert.Fail($"{relative} expects the unknown status `{status}`.");
                break;
        }
    }

    /// <summary>
    /// What a send's outcome means: a success is a request the output schema accepts and no identifiers, because a send
    /// pins nothing; a failure is one the contract declares under its class. The runtime never sends an item again by
    /// itself, so <c>retriable</c> says whether the person may: always, unless a request may have been made, which an
    /// answer outside the contract also says, since the provider answered.
    /// </summary>
    private static void AFeedbackOutcome(string relative, FeedbackContract contract, PluginOutcome outcome, JsonObject expected, string status)
    {
        var resultProblems = outcome.Status == OutcomeStatus.Succeeded
            ? [.. contract.CheckResult(outcome.Result), .. FeedbackContract.CheckExternalIds(outcome.ExternalIds)]
            : new List<SchemaProblem>();

        switch (status)
        {
            case "succeeded":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                Assert.True(resultProblems.Count == 0, $"{relative} succeeds with an answer refused at {Listed([.. resultProblems.Select(problem => problem.Pointer + " " + problem.Reason)])}.");
                Assert.False((bool)expected["retriable"]!, "An item that made its request is not sent again.");
                break;

            case "failed":
                Assert.Equal(OutcomeStatus.Failed, outcome.Status);
                Assert.NotNull(outcome.Error);
                Assert.Equal(Class(expected), outcome.Error.Class);
                var declared = contract.FailureCodes.SingleOrDefault(code => string.Equals(code.Code, outcome.Error.Code, StringComparison.Ordinal));
                Assert.True(declared is not null, $"{relative} reports `{outcome.Error.Code}`, which {contract.Id} does not declare.");
                Assert.Equal(declared.Class, outcome.Error.Class);
                Assert.Equal(FeedbackContract.MaySendAgain(outcome.Error.Class), (bool)expected["retriable"]!);
                break;

            case "result_invalid":
                Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
                TheStatedProblemsAndNoOthers(relative, expected, resultProblems);
                Assert.Equal(FailureClass.Ambiguous, Class(expected));
                Assert.Equal(FeedbackContract.MaySendAgain(FailureClass.Ambiguous), (bool)expected["retriable"]!);
                break;

            default:
                Assert.Fail($"{relative} expects the unknown status `{status}`.");
                break;
        }
    }

    /// <summary>
    /// What the contract of an input fixture says of its input, in whichever family publishes it: an operation's reading
    /// is the one the runtime makes at the claim, its arguments' provider slot set aside.
    /// </summary>
    private static IReadOnlyList<SchemaProblem> InputProblems(JsonObject fixture, string relative) =>
        Delivery(fixture, relative)?.CheckInput(fixture["input"], PatternTiming.Default)
            ?? Events(fixture, relative)?.CheckInput(fixture["input"], PatternTiming.Default)
            ?? Subscription(fixture, relative)?.CheckInput(fixture["input"], PatternTiming.Default)
            ?? Feedback(fixture, relative)?.CheckInput(fixture["input"], PatternTiming.Default)
            ?? Operation(fixture, relative).CheckInput(fixture["input"], PatternTiming.Default);

    /// <summary>The events contract a fixture names, or null where it names another family's.</summary>
    private static EventsContract? Events(JsonObject fixture, string relative)
    {
        var id = (string?)fixture["operation"];
        if (id is null || EventsCatalog.Find(id) is not { } contract)
        {
            return null;
        }

        Assert.Equal(contract.Version, (int)fixture["version"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)fixture["case"]), $"{relative} does not say which case it is.");
        return contract;
    }

    /// <summary>The subscription contract a fixture names, or null where it names another family's.</summary>
    private static SubscriptionContract? Subscription(JsonObject fixture, string relative)
    {
        var id = (string?)fixture["operation"];
        if (id is null || SubscriptionCatalog.Find(id) is not { } contract)
        {
            return null;
        }

        Assert.Equal(contract.Version, (int)fixture["version"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)fixture["case"]), $"{relative} does not say which case it is.");
        return contract;
    }

    /// <summary>The feedback contract a fixture names, or null where it names another family's.</summary>
    private static FeedbackContract? Feedback(JsonObject fixture, string relative)
    {
        var id = (string?)fixture["operation"];
        if (id is null || FeedbackCatalog.Find(id) is not { } contract)
        {
            return null;
        }

        Assert.Equal(contract.Version, (int)fixture["version"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)fixture["case"]), $"{relative} does not say which case it is.");
        return contract;
    }

    /// <summary>The delivery contract a fixture names, or null where it names a canonical operation.</summary>
    private static DeliveryContract? Delivery(JsonObject fixture, string relative)
    {
        var id = (string?)fixture["operation"];
        if (id is null || DeliveryCatalog.Find(id) is not { } contract)
        {
            return null;
        }

        Assert.Equal(contract.Version, (int)fixture["version"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)fixture["case"]), $"{relative} does not say which case it is.");
        return contract;
    }

    private static OperationContract Operation(JsonObject fixture, string relative)
    {
        var id = (string?)fixture["operation"];
        var contract = id is null ? null : OperationCatalog.Find(id);

        Assert.True(contract is not null, $"{relative} names the operation `{id}`, which is not published.");
        Assert.Equal(contract.Version, (int)fixture["version"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)fixture["case"]), $"{relative} does not say which case it is.");
        return contract;
    }

    private static FailureClass Class(JsonObject expected) =>
        JsonSerializer.Deserialize<FailureClass>("\"" + (string)expected["class"]! + "\"", JasonJson.Options);

    /// <summary>A class as the documents spell it, so a failure message reads in the vocabulary of the contract.</summary>
    private static string Name(FailureClass failure) =>
        JsonSerializer.Serialize(failure, JasonJson.Options).Trim('"');
}
