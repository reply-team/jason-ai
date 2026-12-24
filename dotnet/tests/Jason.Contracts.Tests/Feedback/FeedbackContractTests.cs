using System.Text.Json.Nodes;
using Jason.Contracts.Events;
using Jason.Contracts.Feedback;
using Jason.Contracts.Notifications;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Contracts.Subscriptions;

namespace Jason.Contracts.Tests.Feedback;

/// <summary>
/// The feedback contract: a family of its own beside the others, never among them. Sending what a person thinks of Jason
/// to the team that makes it belongs to no campaign and reaches no contact, so it is no work a work item could name, no
/// delivery of a notification and no read of an account.
/// </summary>
public sealed class FeedbackContractTests
{
    /// <summary>
    /// Catches the family missing from the catalog, a code or class changed without the document saying so, or a budget
    /// that cannot carry the files an item may hold.
    /// </summary>
    [Fact]
    public void The_family_publishes_one_contract_feedback_send_at_version_1()
    {
        var contract = Assert.Single(FeedbackCatalog.All);

        Assert.Equal("feedback.send", contract.Id);
        Assert.Equal(1, contract.Version);
        Assert.Equal(FeedbackContract.CurrentVersion, contract.Version);
        Assert.Equal(300_000, contract.TimeoutMs);
        Assert.Equal(
            [
                ("feedback_invalid", FailureClass.Validation),
                ("feedback_refused", FailureClass.Permanent),
                ("feedback_requester_unresolved", FailureClass.Permanent),
                ("feedback_limit_reached", FailureClass.Permanent),
                ("feedback_busy", FailureClass.Transient),
                ("feedback_failed", FailureClass.Permanent),
                ("feedback_unauthorized", FailureClass.Permanent),
                ("feedback_unavailable", FailureClass.Transient),
                ("feedback_outcome_unknown", FailureClass.Ambiguous),
                ("feedback_files_unsupported", FailureClass.Permanent),
            ],
            contract.FailureCodes.Select(code => (code.Code, code.Class)));
        Assert.Same(contract, FeedbackCatalog.Find("feedback.send"));
        Assert.True(FeedbackCatalog.Knows("feedback.send"));
    }

    /// <summary>Catches the contract leaking into another family, where a work item or a route could name it.</summary>
    [Fact]
    public void A_send_of_feedback_is_neither_an_operation_a_delivery_an_events_read_nor_a_subscription()
    {
        Assert.False(OperationCatalog.Knows("feedback.send"));
        Assert.False(DeliveryCatalog.Knows("feedback.send"));
        Assert.False(EventsCatalog.Knows("feedback.send"));
        Assert.False(SubscriptionCatalog.Knows("feedback.send"));
        Assert.False(FeedbackCatalog.Knows("notification.send"));
        Assert.False(FeedbackCatalog.Knows("events.read"));
        Assert.Equal(Directory.EnumerateFiles(Path.Combine(OperationContracts.ContractFiles.Package, "feedback"), "*.json").Count(), FeedbackCatalog.All.Count);
    }

    /// <summary>Catches the codes the runtime acts on drifting from the ones the document declares.</summary>
    [Fact]
    public void The_codes_the_runtime_acts_on_are_the_document_s()
    {
        var codes = FeedbackCatalog.Find("feedback.send")!.FailureCodes.Select(code => code.Code).ToHashSet(StringComparer.Ordinal);

        Assert.Subset(codes, FeedbackContract.HandedOver.ToHashSet(StringComparer.Ordinal));
        Assert.Contains(FeedbackContract.LimitReached, codes);
        Assert.Contains(FeedbackContract.Busy, codes);
        Assert.Contains(FeedbackContract.Failed, codes);
        Assert.Contains(FeedbackContract.OutcomeUnknown, codes);
        Assert.Contains(FeedbackContract.FilesUnsupported, codes);
    }

    /// <summary>
    /// Catches the person losing the right to send an item again after a failure that made no request, and gaining it
    /// after one that may have made one, which would put the same item to the team twice.
    /// </summary>
    [Theory]
    [InlineData(FailureClass.Transient, true)]
    [InlineData(FailureClass.Permanent, true)]
    [InlineData(FailureClass.Validation, true)]
    [InlineData(FailureClass.Ambiguous, false)]
    public void Only_a_failure_that_may_have_made_a_request_keeps_the_item_from_being_sent_again(FailureClass failure, bool again) =>
        Assert.Equal(again, FeedbackContract.MaySendAgain(failure));

    /// <summary>Catches a schema outside the dialect, and a pattern that the command-line client would compile as it loads.</summary>
    [Fact]
    public void Both_of_its_schemas_are_in_the_published_dialect_and_carry_no_pattern()
    {
        var contract = FeedbackCatalog.Find("feedback.send")!;

        Assert.Empty(SchemaValidator.CheckDialect(contract.InputSchema));
        Assert.Empty(SchemaValidator.CheckDialect(contract.OutputSchema));
        Assert.DoesNotContain("\"pattern\"", contract.InputSchema.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"pattern\"", contract.OutputSchema.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>Catches a kind added or dropped without the document, and the sizes the provider takes drifting.</summary>
    [Fact]
    public void An_item_is_a_kind_of_three_a_title_and_a_description_within_what_the_provider_takes()
    {
        var input = (JsonObject)FeedbackCatalog.Find("feedback.send")!.InputSchema["properties"]!;

        Assert.Equal(["problem", "idea", "question"], ((JsonArray)input["kind"]!["enum"]!).Select(word => (string)word!));
        Assert.Equal(FeedbackContract.TitleMaxLength, (int)input["title"]!["maxLength"]!);
        Assert.Equal(FeedbackContract.DescriptionMaxLength, (int)input["description"]!["maxLength"]!);
    }

    /// <summary>
    /// Catches the runtime's limits on files, its words for a file's end or the key it makes drifting from the document a
    /// plugin reads: a file the preview admits and the plugin is told it may refuse, or a key longer than the schema takes.
    /// </summary>
    [Fact]
    public void An_item_carries_at_most_ten_files_of_1_byte_to_25_mb_and_the_answer_says_one_end_a_file()
    {
        var contract = FeedbackCatalog.Find("feedback.send")!;
        var input = (JsonObject)contract.InputSchema["properties"]!;
        var files = (JsonObject)input["files"]!;
        var file = (JsonObject)files["items"]!["properties"]!;
        var ends = (JsonObject)contract.OutputSchema["properties"]!["files"]!["items"]!["properties"]!;

        Assert.DoesNotContain("files", ((JsonArray)contract.InputSchema["required"]!).Select(name => (string)name!));
        Assert.Equal((1, FeedbackContract.MaxFiles), ((int)files["minItems"]!, (int)files["maxItems"]!));
        Assert.Equal((1L, FeedbackContract.MaxFileBytes), ((long)file["size"]!["minimum"]!, (long)file["size"]!["maximum"]!));
        Assert.Equal(26_214_400, FeedbackContract.MaxFileBytes);
        Assert.Equal(FeedbackContract.KeyMaxLength, (int)input["idempotency_key"]!["maxLength"]!);
        Assert.Equal(FeedbackContract.FileOutcomes, ((JsonArray)ends["outcome"]!["enum"]!).Select(word => (string)word!));
        Assert.DoesNotContain("files", ((JsonArray)contract.OutputSchema["required"]!).Select(name => (string)name!));
    }

    /// <summary>Catches a send that pins an identifier: a request to the team is no provider record of a campaign's.</summary>
    [Fact]
    public void A_send_pins_nothing()
    {
        Assert.Empty(FeedbackContract.CheckExternalIds(null));
        Assert.NotEmpty(FeedbackContract.CheckExternalIds(new JsonObject { ["request"] = "R-1" }));
    }
}
