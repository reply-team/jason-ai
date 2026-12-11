using Jason.Runtime.Execution;
using Jason.Runtime.Hosting;

namespace Jason.Runtime.Tests.Execution;

/// <summary>What an attempt that ended without a report keeps of what its host said: masked first, then cut to the bound.</summary>
public class AttemptTraceTests
{
    private const string Token = "tok-4f3a-canary";

    private static TokenRedactor Redactor => new(new RuntimeSecrets(Token));

    /// <summary>An empty line between the two parts, so a warning every run prints cannot read as the agent's last sentence.</summary>
    private static readonly string Break = Environment.NewLine + Environment.NewLine;

    [Fact]
    public void A_final_message_stands_in_place_of_the_raw_output_and_standard_error_follows_it()
    {
        var trace = AttemptTrace.Of("I could not reach the runtime.", "{\"type\":\"noise\"}\n", "a warning\n", Redactor);

        Assert.Equal("I could not reach the runtime." + Break + "a warning", trace);
    }

    [Fact]
    public void Without_a_final_message_the_raw_output_comes_first_and_standard_error_after_it()
    {
        Assert.Equal("said" + Break + "warned", AttemptTrace.Of(null, "said\r\n", "warned\r\n", Redactor));
        Assert.Equal("said", AttemptTrace.Of(null, "said\n", string.Empty, Redactor));
        Assert.Equal("warned", AttemptTrace.Of(null, "\n", "warned\n", Redactor));
    }

    [Fact]
    public void A_host_that_said_nothing_leaves_no_trace()
    {
        Assert.Null(AttemptTrace.Of(null, string.Empty, " \n", Redactor));
    }

    [Fact]
    public void The_end_is_what_is_kept_and_the_bound_holds_for_each_part()
    {
        var trace = AttemptTrace.Of(new string('a', 10_000) + "the last word", "unused", new string('b', 10_000) + "the last warning", Redactor)!;

        Assert.Equal((2 * AttemptTrace.PartLength) + Break.Length, trace.Length);
        Assert.Contains("the last word" + Break + "b", trace, StringComparison.Ordinal);
        Assert.EndsWith("the last warning", trace, StringComparison.Ordinal);
        Assert.Equal(AttemptTrace.PartLength, AttemptTrace.Of(null, new string('a', 10_000), string.Empty, Redactor)!.Length);
    }

    /// <summary>
    /// The secret stands where the bound would cut it in two. Cut first, the half that is left is no longer the secret the
    /// mask knows and would be kept; masked first, nothing of it is there to cut.
    /// </summary>
    [Fact]
    [Critical(Family.S3, "what a host said is redacted before it is cut")]
    public void A_secret_the_bound_would_cut_in_half_leaves_neither_half()
    {
        var trace = AttemptTrace.Of(Token + new string('x', AttemptTrace.PartLength - 6), string.Empty, string.Empty, Redactor)!;

        Assert.DoesNotContain(Token[^6..], trace, StringComparison.Ordinal);
        Assert.True(trace.Length <= AttemptTrace.PartLength);
    }

    [Fact]
    public void The_bound_never_leaves_half_of_a_character()
    {
        var trace = AttemptTrace.Of("\U0001F600" + new string('x', AttemptTrace.PartLength - 1), string.Empty, string.Empty, Redactor)!;

        Assert.Equal(new string('x', AttemptTrace.PartLength - 1), trace);
    }
}
