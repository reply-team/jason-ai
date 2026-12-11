using Jason.Contracts.Api;
using Jason.Contracts.Hosts;
using Jason.Runtime.Execution.Hosts;

namespace Jason.Runtime.Tests.Execution;

/// <summary>
/// Which line of a host's own output is the agent's final message. Only Claude Code and Codex say; a line that is not
/// what it should be says nothing and stops nothing, because the pump that reads it must drain the pipe to its end.
/// </summary>
public class HostFinalMessageTests
{
    private static readonly IAgentHost Codex = new CodexHost(null, null, null, windows: false, home: "/home/someone");

    private static readonly IAgentHost Claude = new ClaudeCodeHost();

    [Fact]
    public void Claude_code_says_its_final_message_in_its_result_line()
    {
        Assert.Equal(
            "The command was \"denied\".\nI stopped.",
            Claude.FinalMessage("""{"duration_ms":9,"subtype":"success","result":"The command was \"denied\".\nI stopped.","type":"result"}"""));
    }

    /// <summary>The shapes are those of exec_events.rs at the host's tag rust-v0.166.0.</summary>
    [Fact]
    public void Codex_says_its_message_in_a_completed_item_and_a_failure_in_the_turn_that_failed()
    {
        Assert.Equal(
            "The sandbox refused jason.",
            Codex.FinalMessage("""{"type":"item.completed","item":{"id":"item_3","type":"agent_message","text":"The sandbox refused jason."}}"""));
        Assert.Equal(
            "unexpected status 401",
            Codex.FinalMessage("""{"type":"turn.failed","error":{"message":"unexpected status 401"}}"""));
    }

    /// <summary>
    /// The stream's own error is a <c>ThreadErrorEvent</c> under the tag <c>error</c>, its <c>message</c> in the event
    /// itself (<c>exec/src/exec_events.rs</c> at rust-v0.166.0, <c>ThreadEvent::Error</c>, lines 34 to 36 and 90 to 94).
    /// </summary>
    [Fact]
    public void Codex_says_the_error_the_stream_itself_ends_on()
    {
        Assert.Equal("stream disconnected", Codex.FinalMessage("""{"type":"error","message":"stream disconnected"}"""));
        Assert.Null(Codex.FinalMessage("""{"type":"error","message":"  "}"""));
        Assert.Null(Codex.FinalMessage("""{"type":"error","error":{"message":"not where the event keeps it"}}"""));
        Assert.Null(Claude.FinalMessage("""{"type":"error","message":"stream disconnected"}"""));
    }

    /// <summary>Only Claude Code and Codex have a reader, so only theirs lose the raw end of a stream of events.</summary>
    [Fact]
    public void Only_claude_code_and_codex_have_a_reader_of_their_final_message()
    {
        Assert.True(Claude.ReadsFinalMessage);
        Assert.True(Codex.ReadsFinalMessage);
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Jason.Runtime.Hosting.Modules.DispatcherModule.AddDispatcherModule(services);
        using var provider = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        var readers = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<IAgentHost>(provider)
            .Where(host => host.ReadsFinalMessage).Select(host => host.Kind).Order().ToList();

        Assert.Equal([AgentHostKind.ClaudeCode, AgentHostKind.Codex], readers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain words about a result")]
    [InlineData("""["result"]""")]
    [InlineData("\"result\"")]
    [InlineData("""{"type":"result","result":""")]
    [InlineData("""{"type":"result","result":null}""")]
    [InlineData("""{"type":"result","result":{"text":"not a string"}}""")]
    [InlineData("""{"type":"result","result":"  "}""")]
    [InlineData("""{"type":"result","result":"\ud800"}""")]
    [InlineData("""{"type":7,"result":"a number for a type"}""")]
    [InlineData("""{"type":"user","message":{"content":"{\"type\":\"result\",\"result\":\"quoted from a page\"}"},"result":"not the last"}""")]
    public void A_line_that_is_not_claude_codes_final_message_says_nothing(string line) => Assert.Null(Claude.FinalMessage(line));

    [Theory]
    [InlineData("")]
    [InlineData("agent_message")]
    [InlineData("""{"type":"item.started","item":{"type":"agent_message","text":"half of it"}}""")]
    [InlineData("""{"type":"item.completed","item":{"type":"reasoning","text":"agent_message"}}""")]
    [InlineData("""{"type":"item.completed","item":"agent_message"}""")]
    [InlineData("""{"type":"item.completed","item":{"type":"agent_message"}}""")]
    [InlineData("""{"type":"item.completed","item":{"type":"agent_message","text":"cut sho""")]
    [InlineData("""{"type":"turn.failed","error":"words"}""")]
    public void A_line_that_is_not_codexs_final_message_says_nothing(string line) => Assert.Null(Codex.FinalMessage(line));

    /// <summary>The line itself, not only a string in it, holds half of a surrogate pair: the parser refuses it, and that stops nothing.</summary>
    [Fact]
    public void A_line_that_holds_half_of_a_character_says_nothing()
    {
        var half = "\ud800";

        Assert.Null(Claude.FinalMessage("""{"type":"result","result":"half """ + half + """ of one"}"""));
        Assert.Null(Codex.FinalMessage("""{"type":"item.completed","item":{"type":"agent_message","text":"half """ + half + """ of one"}}"""));
    }

    [Theory]
    [InlineData(AgentHostKind.GeminiCli)]
    [InlineData(AgentHostKind.CopilotCli)]
    [InlineData(AgentHostKind.CursorCli)]
    [InlineData(AgentHostKind.AntigravityCli)]
    public void No_other_host_is_read(AgentHostKind kind)
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Jason.Runtime.Hosting.Modules.DispatcherModule.AddDispatcherModule(services);
        using var provider = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        var host = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<IAgentHost>(provider).Single(each => each.Kind == kind);

        Assert.Null(host.FinalMessage("""{"type":"result","result":"words"}"""));
        Assert.Null(host.FinalMessage("""{"type":"item.completed","item":{"type":"agent_message","text":"words"}}"""));
    }
}
