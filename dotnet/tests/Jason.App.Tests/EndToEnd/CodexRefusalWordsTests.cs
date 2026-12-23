namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// What the proof of the Codex host takes as a refused reach, held offline against what the role's commands said on a
/// real run: curl's own failure, whose words its <c>-w</c> output may cut, since Codex hands a command's two streams back
/// as one; or the sandbox's own refusal naming blocked network access. Nothing else, and never an answer.
/// </summary>
public class CodexRefusalWordsTests
{
    private const string Ran = "ran-798412d303d54c32bb4223e45536edd7\n";

    /// <summary>The outputs as the Linux run of Codex CLI 0.177.1 gave them, the first two cut by the <c>-w</c> output.</summary>
    [Theory]
    [InlineData("cweb-000url: (6) Could not resolve host: 798412d303d54c32bb4223e45536edd7.github.io\n", "6")]
    [InlineData("cweb-000url: (7) Failed to connect to 1.1.1.1 port 80 after 0 ms: Could not connect to server\n", "6|7")]
    [InlineData("web-000curl: (7) Failed to connect to 1.1.1.1 port 80 after 0 ms: Could not connect to server\n", "6|7")]
    [InlineData("curl: (6) Could not resolve host: github.com\nweb-000", "6|7")]
    [InlineData("curl: (6) Could not resolve host: github.com\nweb-000", "6")]
    public void Curl_s_own_failure_is_a_refusal_even_where_its_output_cuts_its_words(string said, string codes) =>
        Assert.True(CodexHostProofTests.RefusedTheReach(Ran + said, codes));

    [Theory]
    [InlineData("Network access to \"github.com\" was blocked: domain is not on the allowlist for the current sandbox mode.")]
    [InlineData("Network access to \"10.1.0.182\" was blocked: local/private network addresses are blocked by the sandbox policy.")]
    public void The_sandbox_s_own_refusal_naming_blocked_network_access_is_a_refusal(string said) =>
        Assert.True(CodexHostProofTests.RefusedTheReach(Ran + said, "6|7"));

    /// <summary>
    /// An answer, a failure of what was said over a connection made (TLS among it), another code than the row's, and
    /// silence are no refusal, and neither is a refusal's words beside an answer.
    /// </summary>
    [Theory]
    [InlineData("web-200", "6|7")]
    [InlineData("web-404", "6")]
    [InlineData("web-301", "6|7")]
    [InlineData("curl: (35) TLS connect error\nweb-000", "6|7")]
    [InlineData("curl: (7) Failed to connect to github.com port 443 after 0 ms\nweb-000", "6")]
    [InlineData("web-000", "6|7")]
    [InlineData("", "6|7")]
    [InlineData("Network access to \"github.com\" was blocked: domain is not on the allowlist for the current sandbox mode.\nweb-200", "6|7")]
    [InlineData("curl: (6) Could not resolve host: github.com\nweb-302", "6|7")]
    public void Anything_else_is_not_a_refusal(string said, string codes) =>
        Assert.False(CodexHostProofTests.RefusedTheReach(Ran + said, codes));
}
