using System.CommandLine;
using System.Text.Json.Nodes;
using Jason.Cli.Human;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Hosts;

namespace Jason.Cli.Commands;

/// <summary>
/// The <c>feedback</c> verb group: a person's feedback on Jason, to the team that makes it. <c>preview</c> composes one
/// item, masked, and shows it as it would go, sending nothing; <c>send</c> sends what a preview showed, by its mark, once
/// the person has read it.
/// </summary>
public static class FeedbackCommands
{
    public static Command Build(CliEnvironment env, Option<string?> actor)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(actor);

        var feedback = new Command("feedback", "Your feedback on Jason, to the team that makes it: preview one item, masked, as it would go, then send it on your word.");
        feedback.Subcommands.Add(Preview(env, actor));
        feedback.Subcommands.Add(Send(env, actor));
        return feedback;
    }

    private static Command Preview(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "preview",
            "Compose one item of feedback for the team that makes Jason, mask it, and show it as it would go. Nothing is sent "
            + "and nothing is recorded. The masking replaces this machine's and this account's names and folders, each contact's "
            + "names, company and ways to be reached (Contact-N and Company-N, the same throughout the item), anybody else's "
            + "email and LinkedIn addresses, and phone numbers in international or North American form, and keys, tokens and "
            + "passwords; Jason's own ids, codes, commands and versions stay, but a value the installation keeps secret "
            + "is masked inside them too, and one in a secret's place, as after token: or --password, may be masked "
            + "as a secret. The words Jason, Claude and Reply, however capitalised, are never masked alone: a contact "
            + "Jason Pike is masked as Jason Pike or Pike, and a company called Reply not at all. After masking, the "
            + "runtime adds Jason's version, the system, the plugin and its version, and the host. The answer is the item as it "
            + "would go (title and description), how much of each kind was masked, the account it would go under and the others "
            + "it could, and a mark that jason feedback send takes within a day. Show the person the title and the description "
            + "whole, and send only on their word. With no account that sends feedback, account is null and hand_over says where "
            + "the person posts the item themselves, and that the place is public. A preview that masking cannot make clean is "
            + "refused with feedback_unmasked and gives no mark: word the item otherwise. Any text the person wrote goes as a JSON "
            + "object on standard input, --file -, never as an option: other processes on this machine can read a command line. "
            + "A file goes with the item by --attach, or the object's files, a list of paths: at most ten, each a file of 1 byte "
            + "to 25 MB, made absolute here from the folder this command runs in. A file goes as it is: nothing in it is masked, "
            + "and nothing reads it before it goes. The answer lists each by name and size, and files_masked false says so; tell "
            + "the person, and name each file, before they say to send. A path, unlike the person's words, may be given as an "
            + "option. A file refused is named by its base name and the rule it broke, never its folder.");
        var kind = new Option<string?>("--kind") { Description = $"What the item is: {Choices.Spoken(FeedbackContract.Kinds)}." };
        var title = new Option<string?>("--title") { Description = "One line saying what the item is about." };
        var text = new Option<string?>("--text") { Description = "The item, as you wrote it with the person: what happened or what they want, and what they expected." };
        var words = new Option<string?>("--words") { Description = "The person's own words, quoted as they said them, under the text." };
        var host = new Option<string?>("--host") { Description = $"The agent host the person works in, where it is one of {AgentHosts.Vocabulary}; any other is refused." };
        var plugin = new Option<string?>("--plugin") { Description = "With --binding, another account to send under than the one the runtime chooses: one of the accounts a preview lists." };
        var binding = new Option<string?>("--binding") { Description = "That account's binding, as a JSON object, as the preview lists it." };
        var attach = VerbOptions.Repeatable(
            "--attach",
            "A file that goes with the item as it is, unmasked: its path, absolute or from the folder this command runs in. Repeat it for each file, at most ten, each of 1 byte to 25 MB.");
        var file = VerbOptions.File("The object may hold kind, title, text, words, host, plugin, binding and files, a list of paths.");
        var human = VerbOptions.Human();
        foreach (var option in (Option[])[kind, title, text, words, host, plugin, binding, attach, file, human])
        {
            command.Options.Add(option);
        }

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), arrayProperty: null, cancellationToken).ConfigureAwait(false);
            body
                .Set("kind", parseResult.GetValue(kind))
                .Set("title", parseResult.GetValue(title))
                .Set("text", parseResult.GetValue(text))
                .Set("words", parseResult.GetValue(words))
                .Set("host", parseResult.GetValue(host))
                .Set("plugin", parseResult.GetValue(plugin))
                .Set("binding", VerbOptions.Object(parseResult.GetValue(binding), "--binding"));
            Attach(body, parseResult.GetValue(attach), env.WorkingDirectory);

            return await OperationRunner
                .RunAsync(env, Operations.FeedbackPreview, body, new RunOptions(parseResult.GetValue(human), FeedbackRenderers.Preview), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    private static Command Send(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "send",
            "Send the item a preview showed, by its mark, to the team that makes Jason: exactly the title and the description "
            + "it showed, under the account it named. Run it only once the person has read the item and said to send it. The "
            + "answer's outcome is sent, with the request the provider made, whose answer comes to the person by the "
            + "provider's email; or handed_over, where there is no account, or the provider refused the person or failed "
            + "without making a request, with where they post the item themselves, in public. With files, the provider makes "
            + "the request first and then adds each file, and files says of each whether it was attached, not_attached, or "
            + "unknown where no answer says: a request made is sent whatever became of its files, and the item is never sent "
            + "again for a file that did not go. A file that is gone, is no longer a file or changed size since the preview "
            + "stops the send before anything goes, with feedback_file_changed: preview again. feedback_files_unsupported says "
            + "the plugin's tools cannot add a file and nothing was sent: update them as its message says and send the mark "
            + "again, or preview the item without its files. With files a send may take minutes: give this command the time "
            + "where your host lets you set one. Sending a mark again makes no second request: one that went is "
            + "answered with what it made, and one whose request may have been made (feedback_outcome_unknown) is not sent "
            + "again by its mark; do not preview the same item again to send it either, since a new preview is a new mark and "
            + "may make a second request: if the first was made, its answer comes by the provider's email. A limit or a busy "
            + "provider (feedback_limit_reached, feedback_busy) is retryable and says when. A mark is known for a day, and only "
            + "to the runtime that previewed it: after a restart, preview again, but never an item whose send ended in "
            + "feedback_outcome_unknown, request_timed_out or runtime_unreachable, since it may have gone. If this command "
            + "stops waiting, or its host stops it, the send still runs to its end; send the mark again to read what it made. "
            + ActorOption.RefusedInsideARun);
        var mark = new Argument<string>("mark") { Description = "The mark a preview answered, fbk_..." };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(mark);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var body = RequestBody.Empty()
                .Set("mark", parseResult.GetValue(mark))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return OperationRunner.RunAsync(
                env, Operations.FeedbackSend, body, new RunOptions(parseResult.GetValue(human), FeedbackRenderers.Send), cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// The files go by absolute path, made here from the folder this command runs in: the runtime reads a path against no
    /// folder of its own. --attach wins over the object's files, as every option wins over the object.
    /// </summary>
    private static void Attach(JsonObject body, string[]? attached, string? workingDirectory)
    {
        if (attached is { Length: > 0 })
        {
            body["files"] = new JsonArray([.. attached.Select(path => (JsonNode?)Absolute(path, workingDirectory))]);
            return;
        }

        if (body["files"] is JsonArray given)
        {
            for (var index = 0; index < given.Count; index++)
            {
                if (given[index] is JsonValue value && value.TryGetValue<string>(out var path))
                {
                    given[index] = Absolute(path, workingDirectory);
                }
            }
        }
    }

    /// <summary>
    /// A path made absolute from the folder the command runs in. One with a NUL, which no file system holds and from which
    /// no path can be made, goes as given, for the runtime to refuse by its rule.
    /// </summary>
    private static string Absolute(string given, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(given) || given.Contains('\0', StringComparison.Ordinal) || Path.IsPathFullyQualified(given))
        {
            return given;
        }

        return workingDirectory is { } start
            ? Path.GetFullPath(given, start)
            : throw new UsageException("A file's path is relative, and the folder this command runs in cannot be read to read it from: give an absolute path.");
    }
}
