using System.CommandLine;

namespace Jason.Cli;

/// <summary>
/// The verbs the CLI refuses inside a run, where the environment names an attempt (<c>JASON_ATTEMPT_ID</c>), as the
/// runtime refuses a run the operations that change Jason itself: the ones that write this installation — its executable,
/// its skills, its UI, its plugins, its runtime and its logon registration — carry it off the machine or onto it, start
/// a program in a terminal, or open the person's browser on a form. Refused locally, before anything is read, written or asked; every read stays, and outside a
/// run nothing changes.
/// </summary>
/// <remarks>
/// A higher bar, not a boundary, as the runtime's refusal is. Most of these act on the machine without asking the runtime
/// anything, so only the CLI can refuse them; the ones that ask it — the runtime's stop, drain and resume — are refused
/// here before the request, as the runtime would refuse the request.
/// </remarks>
public static class RunVerbs
{
    /// <summary>Every refused verb, by its words.</summary>
    public static IReadOnlyList<string> Writes { get; } =
    [
        "install",
        "uninstall",
        "export",
        "import",
        "update apply",
        "update rollback",
        "skills install",
        "skills update",
        "ui install",
        "plugin install",
        "plugin update",
        "plugin remove",
        "plugin new",
        "plugin submit",
        "session open",
        "runtime start",
        "runtime stop",
        "runtime restart",
        "runtime drain",
        "runtime resume",
        "runtime autostart enable",
        "runtime autostart disable",
    ];

    /// <summary>The sentence a refused verb is answered with, on standard error, but <c>plugin submit</c> (<see cref="SubmitSentence"/>).</summary>
    public const string Sentence =
        "Inside a run (JASON_ATTEMPT_ID names an attempt) this is refused before anything is read, written or asked: it changes this installation, and nothing inside a run changes Jason itself; the person does it in Jason's window or a terminal.";

    /// <summary>
    /// The sentence <c>plugin submit</c> is refused with: it changes nothing on this machine, so it says why in its own
    /// words, that it hands the person's browser the plugin store's form.
    /// </summary>
    public const string SubmitSentence =
        "Inside a run (JASON_ATTEMPT_ID names an attempt) this is refused before anything is read or asked: it opens the person's browser on the plugin store's form, or prints that form's address for them to open, and nothing inside a run opens a page in the person's browser; the person does it in a terminal.";

    /// <summary>What the help of <c>plugin submit</c> says of the bar, in its own words as its refusal is.</summary>
    public const string SubmitHelp =
        "From inside a run (the environment names an attempt) this is refused: nothing inside a run opens a page in the person's browser.";

    /// <summary>The sentence <paramref name="verb"/> is refused with: <see cref="SubmitSentence"/> for <c>plugin submit</c>, else <see cref="Sentence"/>.</summary>
    public static string SentenceFor(string verb) => verb == "plugin submit" ? SubmitSentence : Sentence;

    /// <summary>What the help of <paramref name="verb"/> says of the bar: <see cref="SubmitHelp"/> for <c>plugin submit</c>, else <see cref="ActorOption.ChangesJasonInsideARun"/>.</summary>
    public static string HelpFor(string verb) => verb == "plugin submit" ? SubmitHelp : ActorOption.ChangesJasonInsideARun;

    /// <summary>Whether <paramref name="verb"/> is refused for a call whose environment is <paramref name="env"/>: inside a run, one of <see cref="Writes"/>.</summary>
    public static bool Refuses(CliEnvironment env, string verb)
    {
        ArgumentNullException.ThrowIfNull(env);
        return env.AttemptFromEnvironment() is { Length: > 0 } && Writes.Contains(verb, StringComparer.Ordinal);
    }

    /// <summary>Appends the rule to the description of every refused verb, so its <c>--help</c> states it.</summary>
    internal static void Describe(Command root)
    {
        ArgumentNullException.ThrowIfNull(root);
        foreach (var verb in Writes)
        {
            var command = verb.Split(' ').Aggregate((Command)root, (at, name) => at.Subcommands.Single(sub => sub.Name == name));
            command.Description = string.IsNullOrEmpty(command.Description)
                ? HelpFor(verb)
                : command.Description + " " + HelpFor(verb);
        }
    }
}
