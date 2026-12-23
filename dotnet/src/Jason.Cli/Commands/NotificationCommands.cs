using System.CommandLine;
using System.Text.Json.Nodes;
using Jason.Cli.Human;
using Jason.Contracts.Api;

namespace Jason.Cli.Commands;

/// <summary>
/// The <c>notification</c> verb group: one notification channel turned on or off, a notification plugin named as a
/// channel with where it delivers, and one channel sent a test, one verb per operation. There is no verb for every channel
/// at once — notifications as a whole are switched by a line of the settings file — and none for what the operating system
/// itself holds off, which is the person's own switch there.
/// </summary>
public static class NotificationCommands
{
    /// <summary>What both verbs say of the channels, where a person sees them, and what is not switched here.</summary>
    private const string Channels =
        "A channel is the toast, the operating system's own notification, or a notification plugin named in the settings file, by its id; "
        + "jason runtime status --human says each on its Notify: line. "
        + "Written to the settings file and in force at once, with no restart. "
        + "Notifications as a whole are switched by Notifications:Enabled in the settings file, not here, and what the operating system itself holds off is switched in its own settings. ";

    public static Command Build(CliEnvironment env, Option<string?> actor)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(actor);

        var notification = new Command(
            "notification",
            "How Jason tells you that something waits for you: turn one notification channel on or off, name a notification plugin as one with where it delivers, or send one channel a test.");
        notification.Subcommands.Add(Switch(
            env,
            actor,
            "enable",
            "Turn one notification channel on. A plugin channel is turned on only where it could deliver: the answer says what is missing where it could not. ",
            Operations.NotificationEnable));
        notification.Subcommands.Add(Switch(
            env,
            actor,
            "disable",
            "Turn one notification channel off. The other channels are left as they are. ",
            Operations.NotificationDisable));
        notification.Subcommands.Add(Name(env, actor));
        notification.Subcommands.Add(Test(env, actor));
        return notification;
    }

    /// <summary>
    /// Names one notification plugin as a channel with its binding, given inline or from a file; neither given sends none,
    /// which the runtime takes as the empty binding a plugin that needs none is named with.
    /// </summary>
    private static Command Name(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "name",
            "Name one notification plugin as a channel, with the binding that says where it delivers: written whole to Notifications:Plugins:<id>:Binding "
                + "in the settings file and in force at once, with no restart. The binding is checked first as a notification would check it, as the settings "
                + "file will hand it to the plugin, and one a notification would not be tried with is refused with nothing written. The channel's switch is "
                + "left as it is, so a plugin named for the first time is on. A binding names an account and never a credential, and its values are never "
                + "journaled. " + ActorOption.NoDefaultForAnAct + " " + ActorOption.ChangesJasonInsideARun);
        var channel = new Argument<string>("channel") { Description = "The id of a notification plugin installed here — for example ntfy." };
        var binding = new Option<string?>("--binding")
        {
            Description = "Where the plugin delivers, as a JSON object its own schema takes, such as {\"topic\":\"my-alerts\"}. "
                + "Leave it and --binding-file out for a plugin that needs none.",
        };
        var bindingFile = new RequestFileOption("--binding-file")
        {
            Description = "The binding, read from a file holding a JSON object — or - for standard input.",
        };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(channel);
        foreach (var option in (Option[])[binding, bindingFile, reason, human])
        {
            command.Options.Add(option);
        }

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var given = await BindingAsync(env, parseResult.GetValue(binding), parseResult.GetValue(bindingFile), cancellationToken).ConfigureAwait(false);
            var body = RequestBody.Empty()
                .Set("channel", parseResult.GetValue(channel))
                .Set("binding", given)
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
            ActorOption.Named(
                body,
                "notification name",
                "the CLI will not put this account's name on a change of how Jason tells a person that something waits for them",
                $"name who does it, e.g. {ActorOption.Name} human:<Name>");

            return await OperationRunner
                .RunAsync(env, Operations.NotificationName, body, new RunOptions(parseResult.GetValue(human), NotificationRenderers.Channels), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>Sends one channel a test, now, and prints what it did; any outcome is an answer, so it exits 0.</summary>
    private static Command Test(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "test",
            "Send one notification channel a test now, and say what it did: delivered, or failed with the code and the detail. The channel is tried "
                + "whether it is turned on or not, once, with no quiet time, no floor between notifications and no second try, and the test counts toward "
                + "nothing: it is journaled as notification_tested, never as a notification that reached anybody. Whatever the channel did is an answer, so "
                + "the command exits 0: read channel.outcome. Refused while Notifications:Enabled is false in the settings file, and for a channel a "
                + "notification would not be tried on, saying what is missing. " + ActorOption.NoDefault + " " + ActorOption.RefusedInsideARun);
        var channel = new Argument<string>("channel") { Description = "toast, or the id of a notification plugin named in the settings — for example ntfy." };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(channel);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var body = RequestBody.Empty()
                .Set("channel", parseResult.GetValue(channel))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
            ActorOption.Named(body, "notification test", "a test notification is a person's own check of a channel");

            return OperationRunner.RunAsync(
                env, Operations.NotificationTest, body, new RunOptions(parseResult.GetValue(human), NotificationRenderers.Test), cancellationToken);
        });

        return command;
    }

    private static async Task<JsonObject?> BindingAsync(CliEnvironment env, string? inline, string? file, CancellationToken cancellationToken)
    {
        if (inline is not null && file is not null)
        {
            throw new UsageException("Give the binding with --binding or --binding-file, not both.");
        }

        if (file is not null)
        {
            return await RequestBody.FromFileAsync(env, "--binding-file", file, arrayProperty: null, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return VerbOptions.Object(inline, "--binding");
        }
        catch (UsageException refused)
        {
            // Windows PowerShell 5.1 takes the inner double quotes out of a native command's argument, so a binding typed
            // inline there arrives as text that is no JSON; a file carries it past any shell's quoting.
            throw new UsageException(refused.Message + " " + BindingFromAFile);
        }
    }

    private const string BindingFromAFile =
        "A shell that takes the quotes out of an argument, Windows PowerShell 5.1 among them, leaves text that is not one: "
        + "give the binding from a file with --binding-file <path>, or - for standard input.";

    /// <summary>Enable and disable take the same things and differ only in which operation they call.</summary>
    private static Command Switch(CliEnvironment env, Option<string?> actor, string verb, string description, string operation)
    {
        var command = new Command(verb, description + Channels + ActorOption.NoDefaultForAnAct + " " + ActorOption.ChangesJasonInsideARun);
        var channel = new Argument<string>("channel") { Description = "toast, or the id of a notification plugin — for example ntfy." };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(channel);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var body = RequestBody.Empty()
                .Set("channel", parseResult.GetValue(channel))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
            ActorOption.Named(
                body,
                $"notification {verb}",
                "the CLI will not put this account's name on a change of how Jason tells a person that something waits for them",
                $"name who does it, e.g. {ActorOption.Name} human:<Name>");

            return OperationRunner.RunAsync(
                env, operation, body, new RunOptions(parseResult.GetValue(human), NotificationRenderers.Channels), cancellationToken);
        });

        return command;
    }
}
