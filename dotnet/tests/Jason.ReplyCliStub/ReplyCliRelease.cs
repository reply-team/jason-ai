using System.Text.RegularExpressions;

namespace Jason.ReplyCliStub;

/// <summary>
/// The reply-cli release this stand-in answers as, which is the oldest one the official package accepts: the first that
/// names the moment a direct send goes out after and the key it is made under, answers the send's reference, and reads a
/// send back by it, with <c>direct-send get</c>, and the first that reads Reply's change feed, with <c>inbox changes</c>,
/// all from 0.17.0; the first that reads <c>REPLY_CLIENT</c>, the name a call says it came through, from 0.17.2; the
/// first that reads and cancels a LinkedIn send Reply holds for later by its <c>linkedin-scheduled-</c> reference, names a
/// cancel of a send Reply is sending, a cancel Reply could not confirm and a sending schedule that cannot time a send
/// each by a code of its own, and passes on the moment Reply expects to send one waiting for its schedule, from 0.18.0;
/// and the first with Live Data and the contact lists a search fills — <c>live-data preview|start|get|list|delete|
/// filter-values</c> and <c>contact-list create|get|delete|contacts</c> — from 0.20.0; and the first that prints a
/// mailbox's two limits on a direct email by a code of its own, <c>email.limit_reached</c> with which limit under
/// <c>details.limit</c>, a mailbox that cannot send direct emails at all as <c>email.sending_disabled</c> at 403, and
/// whether a send bounced, its kind and its moment, on <c>direct-send get</c>, from 0.22.0; and the first that sends a
/// direct email as a follow-up in the thread of an earlier one, <c>contact send-email --follows</c>, with a code of its own
/// for each refusal of it, and prints the email a send follows on <c>direct-send get</c>, from 0.23.0; and the first that
/// keeps the sign-in when a token refresh fails for a passing reason and lets one process at a time refresh it, from
/// 0.23.1, and the first that on Windows waits a few seconds for a credentials file another program holds, from 0.23.2,
/// which this stand-in, refreshing no token, has nothing of; and the first whose <c>auth logout</c> ends the sign-in at
/// Reply's sign-in server too, from 0.24.0, which it has nothing of either, answering no <c>auth logout</c>; and the first
/// whose <c>auth login</c> asks who signs in every time and clears a profile's team pin the new sign-in cannot use, from
/// 0.25.0, which it has nothing of either, answering no <c>auth login</c>. It is named once, here; the tests hold the
/// package's manifest, its README and its changelog to it, so moving the release is this line and the sentences they
/// read.
/// </summary>
public static partial class ReplyCliRelease
{
    public const string Version = "0.25.0";

    /// <summary>
    /// The User-Agent this release sends to Reply: <c>reply-cli/&lt;version&gt;</c>, with the program named by
    /// <c>REPLY_CLIENT</c> before it when the value is one product token and its version, and the plain one otherwise.
    /// A value of any other shape is left out, silently, exactly as the CLI leaves it out, so a value the CLI would
    /// drop is seen dropped here rather than read as sent.
    /// </summary>
    public static string UserAgent(string? client)
    {
        var own = "reply-cli/" + Version;
        return client is not null && Client().IsMatch(client) ? client + " " + own : own;
    }

    // Copied from reply-cli 0.17.2, src/config.ts, the `CLIENT` pattern: one product token and its version. Its `$` is
    // JavaScript's, the end of the input, which is `\z` here; .NET's `$` would also take a value ending in a newline.
    [GeneratedRegex(@"\A[a-z][a-z0-9-]{0,31}/[0-9A-Za-z.+-]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Client();
}
