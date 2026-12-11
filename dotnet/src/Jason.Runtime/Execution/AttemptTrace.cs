namespace Jason.Runtime.Execution;

/// <summary>
/// The trace of an attempt whose child ended without reporting: what the host said, masked first and cut to its bound
/// after, so a secret the bound would cut in half is already gone. It is the host's own text, which may quote a web page
/// or an email, so it stays on the attempt: never in a message, a journal line or a log. The two parts, what was said
/// and what was warned, are told apart by an empty line.
/// </summary>
public static class AttemptTrace
{
    /// <summary>How many characters of each part are kept, its last ones: enough to explain, not enough to store a log.</summary>
    public const int PartLength = 4096;

    /// <summary>The trace, or null where the child said nothing.</summary>
    /// <param name="finalMessage">
    /// The last thing the agent itself said, where its host's output says which that is; it stands in place of
    /// <paramref name="stdout"/>.
    /// </param>
    /// <param name="stdout">The end of the child's standard output, redacted as it was read.</param>
    /// <param name="stderr">The end of the child's standard error, redacted as it was read.</param>
    /// <param name="redactor">
    /// Masks the final message: it was read out of a JSON line, and a spelling the line's own redaction did not know is
    /// plain text once it is read.
    /// </param>
    public static string? Of(string? finalMessage, string stdout, string stderr, TokenRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(redactor);

        var said = End(finalMessage is null ? stdout : redactor.Redact(finalMessage));
        var warned = End(stderr);
        return (said.Length, warned.Length) switch
        {
            (0, 0) => null,
            (_, 0) => said,
            (0, _) => warned,
            _ => said + Environment.NewLine + Environment.NewLine + warned,
        };
    }

    /// <summary>The last <see cref="PartLength"/> characters of a part, without the blank lines around it and never from the middle of a character.</summary>
    private static string End(string part)
    {
        var text = part.Trim();
        var start = Math.Max(0, text.Length - PartLength);
        if (start < text.Length && char.IsLowSurrogate(text[start]))
        {
            start++;
        }

        return text[start..];
    }
}
