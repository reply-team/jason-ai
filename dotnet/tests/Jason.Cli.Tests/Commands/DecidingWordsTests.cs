using Jason.Cli;
using Jason.Contracts.Api;

namespace Jason.Cli.Tests.Commands;

/// <summary>
/// A person's verbs, as a program that starts <c>jason</c> by its argument vector writes them: an option's label in
/// the <c>--answer=</c> and <c>--option=</c> form and the actor as one word. Whatever letters a label holds — one that
/// looks like an option, quotes, an <c>@</c> that would name a response file elsewhere — it reaches the runtime as
/// the answer and the option exactly, and the actor stays the person's.
/// </summary>
public class DecidingWordsTests
{
    public static TheoryData<string> Labels => new()
    {
        "--actor=role:x",
        "--actor",
        "-x",
        "--",
        "\"quoted\" and 'single'",
        "@file",
        "@C:\\words.txt",
        "a=b:c",
        " spaced ",
    };

    [Theory]
    [MemberData(nameof(Labels))]
    public async Task An_option_label_reaches_the_answer_and_the_option_exactly(string label)
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("decision", "answer", "dec_1", "--answer=" + label, "--option=" + label, "--actor", "human:ada");

        Assert.Equal(ExitCodes.Success, exit);
        var expected = new System.Text.Json.Nodes.JsonObject
        {
            ["decision_id"] = "dec_1",
            ["answer"] = label,
            ["option"] = label,
            ["actor"] = new System.Text.Json.Nodes.JsonObject { ["type"] = "human", ["id"] = "ada" },
        };
        cli.AssertPosted(Operations.DecisionAnswer, expected.ToJsonString());
    }

    [Theory]
    [InlineData("approve", Operations.ApprovalApprove)]
    [InlineData("reject", Operations.ApprovalReject)]
    public async Task A_verdict_carries_an_account_with_a_space_as_one_word(string verb, string operation)
    {
        using var cli = new CliRun();

        var exit = await cli.RunAsync("approval", verb, "apr_1", "--actor", "human:Ada Lovelace");

        Assert.Equal(ExitCodes.Success, exit);
        cli.AssertPosted(operation, "{\"approval_id\":\"apr_1\",\"actor\":{\"type\":\"human\",\"id\":\"Ada Lovelace\"}}");
    }
}
