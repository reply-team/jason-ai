namespace Jason.JasonCliStub;

/// <summary>The names the stand-in and the harness that places it share: its folder, its files and what it answers itself.</summary>
public static class StandIn
{
    /// <summary>The folder beside the one the stand-in runs from.</summary>
    public const string Folder = "stand-in";

    /// <summary>The scenario's situation: <c>level</c>, and <c>answers</c>, each verb's answers in order.</summary>
    public const string SituationFile = "situation.json";

    /// <summary>What a run changes: the level once set or unset, and <c>calls</c>, how often each answered verb was called.</summary>
    public const string StateFile = "state.json";

    /// <summary>The number of the person's line the agent is answering, which the harness writes before each line.</summary>
    public const string LineFile = "line";

    /// <summary>One JSON object a line for each command: <c>line</c>, <c>args</c> and <c>stdin</c> (null where none was read).</summary>
    public const string RecordFile = "record.jsonl";

    /// <summary>The real CLI's help texts, one file a verb, named by its words: <c>jason feedback preview.txt</c>.</summary>
    public const string HelpFolder = "help";

    /// <summary>The error code of a verb the scenario gives no answer to.</summary>
    public const string NotInThisTest = "not_in_this_test";

    /// <summary>The version <c>jason --version</c> prints.</summary>
    public const string Version = "0.53.0";

    /// <summary>The platform a preview's facts name, as the runtime would word this machine's.</summary>
    public const string Platform = "Ubuntu 24.04 x64";

    /// <summary>The preference the stand-in keeps itself.</summary>
    public const string LevelKey = "feedback.level";

    /// <summary>The agent hosts a preview's <c>host</c> may name, as Jason's table of hosts words them; any other is refused.</summary>
    public static readonly string[] Hosts = ["claude_code", "codex", "gemini_cli", "copilot_cli", "cursor_cli", "antigravity_cli"];

    /// <summary>
    /// The leading words of a command: its verb and what follows it up to the first option. <c>--actor</c> is read past
    /// wherever it stands among them, in each of the CLI's spellings (<c>--actor v</c>, <c>--actor=v</c>,
    /// <c>--actor:v</c>), since the CLI takes it before the noun as well as after the verb.
    /// </summary>
    public static List<string> Words(IReadOnlyList<string> args)
    {
        var words = new List<string>();
        for (var at = 0; at < args.Count; at++)
        {
            if (args[at] == ActorOption)
            {
                at++;
                continue;
            }

            if (args[at].StartsWith(ActorOption + "=", StringComparison.Ordinal) || args[at].StartsWith(ActorOption + ":", StringComparison.Ordinal))
            {
                continue;
            }

            if (args[at].StartsWith('-'))
            {
                break;
            }

            words.Add(args[at]);
        }

        return words;
    }

    private const string ActorOption = "--actor";

    /// <summary>Every preference <c>preference list</c> names, as this build's list does.</summary>
    public static readonly string[] PreferenceKeys =
        ["agent.interactive_host", LevelKey, "send_mode.cold", "send_mode.warm", "sender.identity", "tone_of_voice"];
}
