using System.CommandLine;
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
            + "email addresses, phone numbers and LinkedIn addresses, and keys, tokens and passwords; Jason's own ids, codes, "
            + "commands and versions stay. The words Jason, Claude and Reply, however capitalised, are never masked alone: a "
            + "contact Jason Pike is masked as Jason Pike or Pike, and a company called Reply not at all. After masking, the "
            + "runtime adds Jason's version, the system, the plugin and its version, and the host. The answer is the item as it "
            + "would go (title and description), how much of each kind was masked, the account it would go under and the others "
            + "it could, and a mark that jason feedback send takes within a day. Show the person the title and the description "
            + "whole, and send only on their word. With no account that sends feedback, account is null and hand_over says where "
            + "the person posts the item themselves, and that the place is public. A preview that masking cannot make clean is "
            + "refused with feedback_unmasked and gives no mark: word the item otherwise. Any text the person wrote goes as a JSON "
            + "object on standard input, --file -, never as an option: other processes on this machine can read a command line.");
        var kind = new Option<string?>("--kind") { Description = $"What the item is: {Choices.Spoken(FeedbackContract.Kinds)}." };
        var title = new Option<string?>("--title") { Description = "One line saying what the item is about." };
        var text = new Option<string?>("--text") { Description = "The item, as you wrote it with the person: what happened or what they want, and what they expected." };
        var words = new Option<string?>("--words") { Description = "The person's own words, quoted as they said them, under the text." };
        var host = new Option<string?>("--host") { Description = $"The agent host the person works in, where it is one of {AgentHosts.Vocabulary}; any other is refused." };
        var plugin = new Option<string?>("--plugin") { Description = "With --binding, another account to send under than the one the runtime chooses: one of the accounts a preview lists." };
        var binding = new Option<string?>("--binding") { Description = "That account's binding, as a JSON object, as the preview lists it." };
        var file = VerbOptions.File("The object may hold kind, title, text, words, host, plugin and binding.");
        var human = VerbOptions.Human();
        foreach (var option in (Option[])[kind, title, text, words, host, plugin, binding, file, human])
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
            + "without making a request, with where they post the item themselves, in public. Sending a mark again makes no second request: one that went is "
            + "answered with what it made, and one whose request may have been made (feedback_outcome_unknown) is not sent "
            + "again by its mark; do not preview the same item again to send it either, since a new preview is a new mark and "
            + "would make a second request: if the first was made, its answer comes by the provider's email. A limit or a busy "
            + "provider (feedback_limit_reached, feedback_busy) is retryable and says when. A mark is known for a day, and only "
            + "to the runtime that previewed it: after a restart, preview again, but never an item whose send ended in "
            + "feedback_outcome_unknown, request_timed_out or runtime_unreachable, since it may have gone. If this command "
            + "stops waiting, the send still runs to its end; send the mark again to read what it made. "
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
}
