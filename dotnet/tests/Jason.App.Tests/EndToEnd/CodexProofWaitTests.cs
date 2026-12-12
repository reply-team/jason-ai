using System.Text.Json.Nodes;

namespace Jason.App.Tests.EndToEnd;

/// <summary>When the proof of the Codex host stops waiting for a run: never before its child has ended, but where none was started.</summary>
public class CodexProofWaitTests
{
    private static JsonNode Attempt(string launch) => JsonNode.Parse($$"""{"id":"att_1","launch":{{launch}}}""")!;

    [Fact]
    public void A_child_that_has_ended_ends_the_wait()
    {
        Assert.True(CodexProofRun.Over("succeeded", Attempt("""{"pid":1,"exit_code":0}""")));
        Assert.True(CodexProofRun.Over("failed", Attempt("""{"pid":1,"exit_code":1}""")));
    }

    /// <summary>The role's own word that the item succeeded is not the end of Codex: its logs and its trace are still written.</summary>
    [Theory]
    [InlineData("succeeded")]
    [InlineData("failed")]
    [InlineData("running")]
    public void A_child_still_running_does_not_end_the_wait(string status) =>
        Assert.False(CodexProofRun.Over(status, Attempt("""{"pid":1,"exit_code":null}""")));

    [Fact]
    public void An_item_that_failed_before_any_child_was_started_ends_the_wait()
    {
        Assert.True(CodexProofRun.Over("failed", Attempt("null")));
        Assert.True(CodexProofRun.Over("failed", null));
    }

    [Fact]
    public void An_item_that_has_not_ended_and_has_no_child_yet_does_not_end_the_wait()
    {
        Assert.False(CodexProofRun.Over("running", Attempt("null")));
        Assert.False(CodexProofRun.Over("succeeded", Attempt("null")));
    }
}
