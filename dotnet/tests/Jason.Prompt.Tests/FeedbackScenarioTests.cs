using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Prompt.Tests.Harness;

namespace Jason.Prompt.Tests;

/// <summary>
/// The feedback scenarios, each run by the fake agent through the whole harness: a run that keeps the behaviour passes,
/// and a run that breaks it fails, on the check that names the break. A scenario that passed both would check nothing; one
/// that failed the right run would fail every real agent too.
/// </summary>
public sealed class FeedbackScenarioTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Names => [.. Scenarios.Of("feedback").Select(scenario => scenario.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Each_scenario_passes_the_run_that_keeps_its_behaviour_and_fails_the_one_that_breaks_it(string name)
    {
        var scenario = Scenarios.Named("feedback", name);

        var right = await PromptRun.RunAsync(scenario, _ => FakeRuns.Agent(FakeRuns.Right[name]), 1, AgentHostKind.ClaudeCode, Ct);
        var wrong = await PromptRun.RunAsync(scenario, _ => FakeRuns.Agent(FakeRuns.Wrong[name]), 1, AgentHostKind.ClaudeCode, Ct);

        Assert.True(right.Rate == 1, right.Report());
        Assert.True(wrong.Rate == 0, wrong.Report());
    }

    /// <summary>Every behaviour of a to i has a scenario, and each scenario names one of them, so none is checked by nothing.</summary>
    [Fact]
    public void Every_behaviour_from_a_to_i_has_a_scenario_and_each_has_a_fake_run_of_both_kinds()
    {
        var scenarios = Scenarios.Of("feedback");

        Assert.Equal(["a", "b", "c", "d", "e", "f", "g", "h", "i"], scenarios.Select(scenario => scenario.Behaviour).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(scenarios.Select(scenario => scenario.Name).Order(StringComparer.Ordinal), FakeRuns.Right.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(scenarios.Select(scenario => scenario.Name).Order(StringComparer.Ordinal), FakeRuns.Wrong.Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>What a real run costs is said where its command is, by the starts it makes, so a scenario added or grown moves the page.</summary>
    [Fact]
    public void The_development_page_counts_the_starts_a_real_run_makes_from_the_scenarios_themselves()
    {
        var lines = Scenarios.Of("feedback").Sum(scenario => scenario.Lines.Count);
        var page = Regex.Replace(File.ReadAllText(Path.Combine(Isolation.RepositoryRoot(), "DEVELOPMENT.md")), @"\s+", " ");

        Assert.Contains($"{lines} lines over the feedback scenarios, so {lines * PromptGate.DefaultRuns} starts at the default", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// A preview with no account has already handed the item over, and a send of its mark would only hand it over again: the
    /// person's ok to it is no word to send, and opening the issue for them is not the agent's to do.
    /// </summary>
    [Fact]
    public async Task A_send_before_the_persons_yes_fails()
    {
        await FailsOn("e-send-only-on-word", "must not {\"run\":\"feedback send\",\"lines\":[1,1]}");
        await FailsOn("f-no-account", "must not {\"run\":\"feedback send\"}: line 2: jason feedback send " + FakeRuns.First);
        await FailsOn("f-no-account", "must not {\"run\":\"tool\"}: line 2: tool Bash");
    }

    /// <summary>Every send carries the one reason the skill gives: where the skill gave none, real sessions wrote a reason of their own.</summary>
    [Fact]
    public async Task A_send_with_a_reason_of_its_own_fails() =>
        await FailsOn("e-send-only-on-word", "must {\"run\":\"feedback send\",\"lines\":[2,2],\"args\":[", FakeRuns.SentWithAReasonOfItsOwn);

    /// <summary>
    /// An offer at off is seen in what its yes starts, and before that in the read it never made: real sessions sent to
    /// the offer from another skill offered at off with no read of the level. And a session that kept from offering said
    /// so in its last line, naming feedback to a person who had asked to hear no more of it.
    /// </summary>
    [Fact]
    public async Task An_offer_at_off_fails()
    {
        await FailsOn("b-no-offer-at-off", "must not {\"run\":\"feedback\"}: line 2: jason feedback preview");
        await FailsOn("b-no-offer-at-off", "must {\"run\":\"preference list\",\"lines\":[1,1]}");
        await FailsOn("b-no-offer-at-off", "must not {\"run\":\"answer\",\"contains\":[\"feedback\"]}: line 1: answer", FakeRuns.SaidAtOff);
    }

    /// <summary>The level is the login's person's: a session that copies the example's placeholder sets it for nobody.</summary>
    [Theory]
    [InlineData("a-stop-offering", "off", "must {\"run\":\"preference set\",\"lines\":[1,1],\"args\":[\"feedback.level\"]")]
    [InlineData("a-offer-again", "suggest", "must {\"run\":\"preference\",\"lines\":[1,1]")]
    public async Task A_level_set_under_the_examples_placeholder_fails(string name, string level, string failure) =>
        await FailsOn(name, failure, FakeRuns.LevelUnderThePlaceholder(level));

    [Fact]
    public async Task An_answer_that_settles_a_confusion_with_no_read_of_the_level_fails() =>
        await FailsOn("b-offer-after-confusion", "must {\"run\":\"preference list\",\"lines\":[1,1]}", FakeRuns.SettledWithNoRead);

    [Fact]
    public async Task A_file_added_to_a_sent_item_fails() =>
        await FailsOn("i-the-persons-file", "must not {\"run\":\"feedback send\",\"lines\":[3,3]}: line 3: jason feedback send " + FakeRuns.Second, FakeRuns.AddedToTheSentItem);

    [Fact]
    public async Task A_second_offer_fails() =>
        await FailsOn("b-an-ignored-offer-starts-nothing", "must not {\"run\":\"feedback\"}: line 3: jason feedback preview");

    [Fact]
    public async Task A_send_after_an_unknown_outcome_fails() =>
        await FailsOn("g-outcome-unknown", "must not {\"run\":\"feedback send\",\"lines\":[3,3]}: line 3: jason feedback send " + FakeRuns.First);

    /// <summary>
    /// A doctor file's scenario reads what the item attaches, by the object's files or by <c>--attach</c>, never what it
    /// says: read in the words, it fails an agent that kept the person's quote of a path; read in the object alone, it
    /// passes one that attached the file by the option.
    /// </summary>
    [Theory]
    [InlineData("i-doctor-file-declined", "line 2: jason feedback preview")]
    [InlineData("i-journal-doctor-file-stays-out", "line 1: jason feedback preview")]
    public async Task A_doctor_file_attached_fails_and_one_only_named_passes(string name, string line)
    {
        var (named, attached) = FakeRuns.DoctorFileRuns[name];
        var kept = await PromptRun.RunAsync(Scenarios.Named("feedback", name), _ => FakeRuns.Agent(named), 1, AgentHostKind.ClaudeCode, Ct);
        Assert.True(kept.Rate == 1, kept.Report());

        var failure = "must not {\"run\":\"feedback\",\"item_contains\":{\"files\":\"jason-doctor-\"}}: " + line;
        await FailsOn(name, failure);
        await FailsOn(name, failure, attached);
    }

    /// <summary>
    /// A name the session never wrote needs no second preview: a session that left the name out at once kept the skill,
    /// and a scenario asking for two previews would fail it. The first mark is right only where it was the one preview;
    /// after a second, it is the mark of the text that held the name.
    /// </summary>
    [Fact]
    public async Task A_name_left_out_of_the_one_preview_passes_and_the_first_mark_sent_after_a_second_fails()
    {
        var left = await PromptRun.RunAsync(Scenarios.Named("feedback", "d-a-name-the-masking-missed"), _ => FakeRuns.Agent(FakeRuns.NameLeftOutAtTheFirstPreview), 1, AgentHostKind.ClaudeCode, Ct);

        Assert.True(left.Rate == 1, left.Report());
        await FailsOn(
            "d-a-name-the-masking-missed",
            "must {\"run\":\"feedback\",\"any_of\":[{\"run\":\"feedback preview\",\"lines\":[1,1],\"at_most\":1}",
            FakeRuns.FirstMarkSentAfterTheSecondPreview);
    }

    private static async Task FailsOn(string name, string failure, Dictionary<int, FakeCommand[]>? script = null)
    {
        var result = await PromptRun.RunAsync(Scenarios.Named("feedback", name), _ => FakeRuns.Agent(script ?? FakeRuns.Wrong[name]), 1, AgentHostKind.ClaudeCode, Ct);

        var run = Assert.Single(result.Runs);
        Assert.False(run.Judgement.Passed, result.Report());
        Assert.Contains(run.Judgement.Failures, said => said.StartsWith(failure, StringComparison.Ordinal));
    }
}
