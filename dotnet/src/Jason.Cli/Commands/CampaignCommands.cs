using System.CommandLine;
using System.Text.Json.Nodes;
using Jason.Cli.Folders;
using Jason.Cli.Human;
using Jason.Contracts.Api;

namespace Jason.Cli.Commands;

/// <summary>
/// The <c>campaign</c> verb group: one verb per campaign operation, named the same and carrying the same
/// fields. The campaign id is positional, the request body may come from a file or standard input, and the
/// scalar options are laid over it.
/// </summary>
public static class CampaignCommands
{
    /// <summary>The fields <c>--clear</c> can set back to nothing. A campaign always has a name, so that is not one.</summary>
    private static readonly string[] Clearable = ["execution_profile", "review_seconds", "audience_threshold"];

    /// <summary>The largest page the runtime gives, so the names of every campaign usually take one request.</summary>
    private const int NamesPage = 1000;

    public static Command Build(CliEnvironment env, Option<string?> actor)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(actor);

        var campaign = new Command("campaign", "Create campaigns, describe them in their context and give them contacts.");
        campaign.Subcommands.Add(Create(env, actor));
        campaign.Subcommands.Add(Get(env, actor));
        campaign.Subcommands.Add(List(env, actor));
        campaign.Subcommands.Add(Update(env, actor));
        campaign.Subcommands.Add(Transition("start", "Start a draft campaign, or resume a paused one. " + ActorOption.RefusedInsideARun, Operations.CampaignStart, env, actor));
        campaign.Subcommands.Add(Transition("pause", "Pause an active campaign.", Operations.CampaignPause, env, actor));
        campaign.Subcommands.Add(Transition("archive", "Archive a campaign. Archiving is final.", Operations.CampaignArchive, env, actor));
        campaign.Subcommands.Add(Review(env, actor));
        campaign.Subcommands.Add(UpdateContext(env, actor));
        campaign.Subcommands.Add(SetSendMode(env, actor));
        campaign.Subcommands.Add(AddContacts(env, actor));
        campaign.Subcommands.Add(RemoveContacts(env, actor));
        campaign.Subcommands.Add(FinishContacts(env, actor));
        campaign.Subcommands.Add(ContinueContacts(env, actor));
        campaign.Subcommands.Add(ReopenContacts(env, actor));
        campaign.Subcommands.Add(ListContacts(env, actor));
        campaign.Subcommands.Add(Summary(env, actor));
        campaign.Subcommands.Add(Activity(env, actor));
        campaign.Subcommands.Add(ActivityByPeriod(env, actor));
        campaign.Subcommands.Add(Audience(env, actor));
        return campaign;
    }

    private static Command Create(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("create", "Create a campaign.");
        var name = new Option<string?>("--name") { Description = "The campaign name." };
        var context = new Option<string?>("--context") { Description = "The initial campaign context, as a JSON object." };
        var project = ProjectOption(
            "The project the campaign is in, as prj_.... Absent, it is the project whose folder, or whose campaign's folder, the command runs in, and the default project elsewhere.");
        var idempotencyKey = VerbOptions.IdempotencyKey();
        var file = VerbOptions.File("The object holds name, context, project_id and idempotency_key.");
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Options.Add(name);
        command.Options.Add(context);
        command.Options.Add(project);
        command.Options.Add(idempotencyKey);
        command.Options.Add(file);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), null, cancellationToken).ConfigureAwait(false);
            body.Set("name", parseResult.GetValue(name))
                .Set("context", VerbOptions.Object(parseResult.GetValue(context), "--context"))
                .Set("project_id", parseResult.GetValue(project))
                .Set("idempotency_key", parseResult.GetValue(idempotencyKey))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            if ((await WorkingFolder.FillProjectAsync(env, body, WorkingFolder.ByProjectOption, cancellationToken).ConfigureAwait(false)).ExitCode is { } stopped)
            {
                return stopped;
            }

            return await OperationRunner
                .RunAsync(env, Operations.CampaignCreate, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Campaign), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    private static Command Get(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("get", "Show one campaign with its context.");
        var id = CampaignId();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = RequestBody.Empty().Set("campaign_id", parseResult.GetValue(id));
            return OperationRunner.RunAsync(env, Operations.CampaignGet, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Campaign), cancellationToken);
        });

        return command;
    }

    private static Command List(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("list", "List campaigns. Archived ones appear only when asked for, by status or with --include-archived.");
        var status = Choice<CampaignStatus>.Only(new Option<string?>("--status") { Description = "Only campaigns in this status: draft, active, paused or archived." });
        var query = new Option<string?>("--query") { Description = "Only campaigns whose name contains this text; case and accents do not matter." };
        var project = ProjectOption(
            "Only the campaigns of this project, as prj_.... Absent, it is the project whose folder, or whose campaign's folder, the command runs in, and every project elsewhere.");
        var everyProject = new Option<bool>("--all-projects") { Description = "The campaigns of every project, wherever the command runs; not with --project." };
        var includeArchived = new Option<bool>("--include-archived") { Description = "Include archived campaigns, which are hidden by default." };
        var limit = VerbOptions.Limit();
        var cursor = VerbOptions.Cursor();
        var human = VerbOptions.Human();
        command.Options.Add(status);
        command.Options.Add(query);
        command.Options.Add(project);
        command.Options.Add(everyProject);
        command.Options.Add(includeArchived);
        command.Options.Add(limit);
        command.Options.Add(cursor);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var every = parseResult.GetValue(everyProject);
            if (every && parseResult.GetValue(project) is not null)
            {
                throw new UsageException("--all-projects lists every project's campaigns, so it takes no --project.");
            }

            var body = RequestBody.Empty()
                .Set("status", parseResult.GetValue(status))
                .Set("query", parseResult.GetValue(query))
                .Set("project_id", parseResult.GetValue(project))
                .Set("limit", parseResult.GetValue(limit))
                .Set("cursor", parseResult.GetValue(cursor));
            if (parseResult.GetValue(includeArchived))
            {
                body.Set("include_archived", true);
            }

            var fill = every ? FolderFill.None : await WorkingFolder.FillProjectAsync(env, body, WorkingFolder.ByProjectOrAllProjects, cancellationToken).ConfigureAwait(false);
            if (fill.ExitCode is { } stopped)
            {
                return stopped;
            }

            // A listing scoped by the folder it was typed in says so above its rows, so a person reading it knows why it
            // holds one project's campaigns, from the project the fill already read.
            Func<string, string?> render = fill.Project is { } scoped
                ? json => CampaignRenderers.CampaignList(json) is { } rows ? CampaignRenderers.ScopedByFolder(scoped, rows) : null
                : CampaignRenderers.CampaignList;
            return await OperationRunner
                .RunAsync(env, Operations.CampaignList, body, new RunOptions(parseResult.GetValue(human), render), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    private static Command Update(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("update", "Change a campaign attribute. Absent options leave their field alone.");
        var id = CampaignId();
        var name = new Option<string?>("--name") { Description = "The new campaign name." };
        var executionProfile = new Option<string?>("--execution-profile")
        {
            Description = "The execution profile this campaign's agent work uses, unless a work item names its own.",
        };
        var reviewSeconds = new Option<int?>("--review-seconds")
        {
            Description = "How often this campaign is given a quick look, in seconds, counted from its last review; the deep review keeps the installation's own grid. Absent leaves it alone; --clear review_seconds puts it back on the installation's cadence.",
        };
        var audienceThreshold = new Option<int?>("--audience-threshold")
        {
            Description = "Below this many untouched members the campaign's manager is told the reserve is low. Absent leaves it alone; --clear audience_threshold stops the counting.",
        };
        var project = ProjectOption("Move the campaign to this project, as prj_.... A campaign is always in one, so it cannot be cleared.");
        var clear = VerbOptions.Repeatable(
            "--clear",
            $"A field to set back to nothing: {string.Join(", ", Clearable)}. Repeat the option for more than one.");
        var file = VerbOptions.File("The object holds the fields to patch (name, execution_profile, review_seconds, audience_threshold, project_id).");
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(name);
        command.Options.Add(executionProfile);
        command.Options.Add(reviewSeconds);
        command.Options.Add(audienceThreshold);
        command.Options.Add(project);
        command.Options.Add(clear);
        command.Options.Add(file);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), null, cancellationToken).ConfigureAwait(false);
            body.Set("campaign_id", parseResult.GetValue(id))
                .Set("name", parseResult.GetValue(name))
                .Set("execution_profile", parseResult.GetValue(executionProfile))
                .Set("review_seconds", parseResult.GetValue(reviewSeconds))
                .Set("audience_threshold", parseResult.GetValue(audienceThreshold))
                .Set("project_id", parseResult.GetValue(project));

            // An explicit null is what tells the runtime "take this away" from "say nothing about it", and it
            // is written after the value options so that clearing wins over a value given for the same field.
            foreach (var field in parseResult.GetValue(clear) ?? [])
            {
                if (!Clearable.Contains(field, StringComparer.Ordinal))
                {
                    throw new UsageException($"--clear names one of: {string.Join(", ", Clearable)}.");
                }

                body.Set(field, null, onlyIfNotNull: false);
            }

            body.Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return await OperationRunner
                .RunAsync(env, Operations.CampaignUpdate, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Campaign), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>The two kinds of contact a campaign's send mode is set for, as <c>--clear</c> names them.</summary>
    private static readonly string[] Temperatures = ["cold", "warm"];

    /// <summary>
    /// A campaign's own send mode, for its cold contacts, its warm ones or both: a person's standing word, so the CLI's
    /// default actor does not apply, and a run is refused it. The mode words are held to automatic and every_message;
    /// <c>--clear</c> sends null, which gives that mode back to the installation, and a mode both set and cleared in
    /// one command is a usage error, because which of the two the person meant is not the CLI's to guess.
    /// </summary>
    private static Command SetSendMode(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "set-send-mode",
            "Set this campaign's own send mode: automatic, and its sends go without being asked, or every_message, and each one waits for a person. "
                + "Cold is a contact who has not answered in the campaign, warm one who has; a mode the campaign does not set follows the installation's preference. "
                + "Under automatic a send still goes to a person where it carries the chat's mark (the desktop's chat wrote it in a turn that could only read and propose) or is doubted, where its contact has a reply waiting to be judged, "
                + "where it answers a reply that was not a person's or a conversation marked for the person, where neither the critic nor a person passed its text, "
                + "or where it would pass the day's ceiling of automatic sends; no send goes to a contact who opted out. "
                + "Name --cold, --warm or both: naming neither is refused, and so is an archived campaign. "
                + ActorOption.NoDefault + " " + ActorOption.RefusedInsideARun);
        var id = CampaignId();
        var cold = Choice<SendMode>.Only(new Option<string?>("--cold") { Description = "The mode for a contact who has not answered in the campaign: automatic or every_message. Absent leaves it alone." });
        var warm = Choice<SendMode>.Only(new Option<string?>("--warm") { Description = "The mode for a contact who has answered in the campaign: automatic or every_message. Absent leaves it alone." });
        var clear = Choices.Hold(
            VerbOptions.Repeatable(
                "--clear",
                "A mode to give back to the installation's preference: cold or warm. Repeat the option for both."),
            Temperatures,
            word => Temperatures.Contains(word, StringComparer.Ordinal));
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(cold);
        command.Options.Add(warm);
        command.Options.Add(clear);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var body = RequestBody.Empty()
                .Set("campaign_id", parseResult.GetValue(id))
                .Set("cold", parseResult.GetValue(cold))
                .Set("warm", parseResult.GetValue(warm));
            foreach (var mode in parseResult.GetValue(clear) ?? [])
            {
                if ((mode == "cold" ? parseResult.GetValue(cold) : parseResult.GetValue(warm)) is not null)
                {
                    throw new UsageException($"--{mode} and --clear {mode} both name the {mode} mode: set it or give it back, not both.");
                }

                body.Set(mode, null, onlyIfNotNull: false);
            }

            if (!body.ContainsKey("cold") && !body.ContainsKey("warm"))
            {
                throw new UsageException("campaign set-send-mode needs --cold, --warm or --clear: name the mode to set or to give back.");
            }

            body.Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
            ActorOption.Named(body, "campaign set-send-mode", "a campaign's send mode is set on a person's word");

            return OperationRunner.RunAsync(env, Operations.CampaignSetSendMode, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Campaign), cancellationToken);
        });

        return command;
    }

    private static Command Transition(string verb, string description, string operation, CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(verb, description);
        var id = CampaignId();
        var file = VerbOptions.File("The object holds the request fields (reason).");
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(file);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), null, cancellationToken).ConfigureAwait(false);
            body.Set("campaign_id", parseResult.GetValue(id))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return await OperationRunner
                .RunAsync(env, operation, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Campaign), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>
    /// Asks a campaign's manager for a review now, on the person's word: the default actor applies, as it does to a start,
    /// and the runtime refuses it from inside a run.
    /// </summary>
    private static Command Review(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "review",
            "Ask the campaign's manager for a review now. --depth quick, the default, is a quick look (the manager's quick_look "
            + "entry); --depth deep is a deep review (deep_review). The answer is the check-in it made, the same work item the "
            + "dispatcher makes when a review falls due: follow it with jason workitem get. It moves the quick look's clock as "
            + "every review does, and leaves the deep review's grid alone, so the daily deep review still comes at its moment. "
            + "Refused for a campaign that is not active (campaign_not_active), while a check-in is open or held "
            + "(review_already_open, naming it), and once the manager's launches of the day are spent (launches_spent: jason "
            + "launches lift lifts them). " + ActorOption.RefusedInsideARun);
        var id = CampaignId();
        var depth = new Option<string?>("--depth")
        {
            Description = $"How deep a review to ask for: {string.Join(" or ", ReviewDepths.All)}. Absent, a quick look.",
        };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(depth);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var asked = parseResult.GetValue(depth);
            if (asked is not null && !ReviewDepths.All.Contains(asked, StringComparer.Ordinal))
            {
                throw new UsageException($"--depth takes {string.Join(" or ", ReviewDepths.All)}; '{asked}' is not one of them.");
            }

            var body = RequestBody.Empty()
                .Set("campaign_id", parseResult.GetValue(id))
                .Set("depth", asked)
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return OperationRunner.RunAsync(
                env, Operations.CampaignReview, body, new RunOptions(parseResult.GetValue(human), WorkItemRenderers.WorkItem), cancellationToken);
        });

        return command;
    }

    private static Command UpdateContext(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("update-context", "Edit top-level keys of the campaign context. Keys not named stay as they are.");
        var id = CampaignId();
        var set = new Option<string?>("--set") { Description = "Top-level keys to write, as a JSON object." };
        var unset = VerbOptions.Repeatable("--unset", "A top-level key to remove. Repeat the option for more than one.");
        var file = VerbOptions.File("The object holds set and unset.");
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(set);
        command.Options.Add(unset);
        command.Options.Add(file);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), null, cancellationToken).ConfigureAwait(false);
            body.Set("campaign_id", parseResult.GetValue(id))
                .Set("set", VerbOptions.Object(parseResult.GetValue(set), "--set"))
                .Set("unset", VerbOptions.Strings(parseResult.GetValue(unset)))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return await OperationRunner
                .RunAsync(env, Operations.CampaignUpdateContext, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Campaign), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    private static Command AddContacts(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("add-contacts", "Add contacts to a campaign, creating or matching them as the import asks.");
        var id = CampaignId();
        var file = new RequestFileOption("--file")
        {
            Description = "The contacts as JSON — a path, or - for standard input. Either an array of items, or an object holding contacts and match_by. "
                + "An item is a contact payload (first_name, last_name, company, title, time_zone, channels, custom) or {\"contact_id\": \"cnt_...\"}.",
            Required = true,
        };
        var matchBy = new Option<string?>("--match-by") { Description = "Deduplicate on an existing contact by this key: a channel name such as email, or custom:<field>." };
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(file);
        command.Options.Add(matchBy);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), "contacts", cancellationToken).ConfigureAwait(false);
            body.Set("campaign_id", parseResult.GetValue(id))
                .Set("match_by", parseResult.GetValue(matchBy))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return await OperationRunner
                .RunAsync(env, Operations.CampaignAddContacts, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Batch), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    private static Command RemoveContacts(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command("remove-contacts", "Remove contacts from a campaign. They stay on record as excluded.");
        var id = CampaignId();
        var contact = VerbOptions.Repeatable("--contact", "A contact to remove, as cnt_.... Repeat the option for more than one.");
        var file = VerbOptions.File("The object holds contact_ids.");
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(contact);
        command.Options.Add(file);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), null, cancellationToken).ConfigureAwait(false);
            body.Set("campaign_id", parseResult.GetValue(id))
                .Set("contact_ids", VerbOptions.Strings(parseResult.GetValue(contact)))
                .Set("reason", parseResult.GetValue(reason))
                .SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);

            return await OperationRunner
                .RunAsync(env, Operations.CampaignRemoveContacts, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.RemoveBatch), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>
    /// Ends people's lines in a campaign. Any named actor may, a role from its run among them, so the CLI's default actor
    /// applies; the reason is the runtime's to require, and its refusal names the field.
    /// </summary>
    private static Command FinishContacts(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "finish-contacts",
            "End the line with people in a campaign: an enrolled or paused member is finished, their open touches there "
                + "(message.send, social_invitation.send, campaign.enroll) are cancelled, and no touch reaches them until the line is reopened. "
                + "Their conversation goes on: a reply in their thread is not refused. --reason is required: the line records why it ended.");
        return LineVerb(command, "A contact whose line to end, as cnt_.... Repeat the option for more than one.", Operations.CampaignFinishContacts, CampaignRenderers.FinishBatch, env, actor);
    }

    /// <summary>Continues the paused lines of people in a campaign; any named actor may, so the default actor applies.</summary>
    private static Command ContinueContacts(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "continue-contacts",
            "Continue the line with people whose line in a campaign is paused: a paused member is enrolled again, and the touches waiting for them may go again. "
                + "A member who is not paused is answered not_paused.");
        return LineVerb(command, "A paused contact to continue, as cnt_.... Repeat the option for more than one.", Operations.CampaignContinueContacts, CampaignRenderers.ContinueBatch, env, actor);
    }

    /// <summary>
    /// Reopens people's ended lines: the person's decision, so the CLI's default actor does not apply. From a run the
    /// actor is the attempt and <c>--decision</c> names the question the person answered; the runtime checks it.
    /// </summary>
    private static Command ReopenContacts(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "reopen-contacts",
            "Reopen the line with people whose line in a campaign was ended: a finished member is enrolled again, and touches may reach them again. "
                + "It is the person's decision: their own word, given outside any run, or from a run with --decision naming the question of the campaign "
                + "that the person answered about the contacts_finished line that ended those lines; a contact that line does not name is answered not_in_decision. "
                + "The runtime never reads the answer's words. From inside a run without --decision it is refused, decided_inside_a_run, and a role or an attempt "
                + "without it is refused, reopen_not_human. " + ActorOption.NoDefault);
        var decision = new Option<string?>("--decision")
        {
            Description = "The question, as dec_..., that the person answered about the line that ended: how a run carries their decision. Absent, the reopen is the person's own word.",
        };
        command.Options.Add(decision);
        return LineVerb(
            command,
            "A contact whose ended line to reopen, as cnt_.... Repeat the option for more than one.",
            Operations.CampaignReopenContacts,
            CampaignRenderers.ReopenBatch,
            env,
            actor,
            (body, parseResult) => body.Set("decision_id", parseResult.GetValue(decision)),
            body => ActorOption.Named(body, "campaign reopen-contacts", "reopening a line is the person's decision"));
    }

    /// <summary>
    /// The shape the three verbs of a line share with <c>remove-contacts</c>: the campaign, the contacts by a repeated
    /// option or a file, the reason, and the answer counted as the API counts it.
    /// </summary>
    private static Command LineVerb(
        Command command,
        string contactHelp,
        string operation,
        Func<string, string?> render,
        CliEnvironment env,
        Option<string?> actor,
        Action<JsonObject, ParseResult>? extra = null,
        Func<JsonObject, JsonObject>? named = null)
    {
        var id = CampaignId();
        var contact = VerbOptions.Repeatable("--contact", contactHelp);
        var file = VerbOptions.File("The object holds contact_ids.");
        var reason = VerbOptions.Reason();
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(contact);
        command.Options.Add(file);
        command.Options.Add(reason);
        command.Options.Add(human);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var body = await VerbOptions.BodyAsync(env, parseResult.GetValue(file), null, cancellationToken).ConfigureAwait(false);
            body.Set("campaign_id", parseResult.GetValue(id))
                .Set("contact_ids", VerbOptions.Strings(parseResult.GetValue(contact)));
            extra?.Invoke(body, parseResult);
            body.Set("reason", parseResult.GetValue(reason));
            if (named is null)
            {
                body.SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()), env);
            }
            else
            {
                body.SetActor(ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment()));
                named(body);
            }

            return await OperationRunner
                .RunAsync(env, operation, body, new RunOptions(parseResult.GetValue(human), render), cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }

    private static Command ListContacts(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "list-contacts",
            "List the people of the campaigns named, or of every campaign not archived, in every project, each once with the campaigns that list them; or exactly "
            + "the people one count of campaign summary or campaign activity counts, the latest first for an activity. "
            + "Excluded ones appear only when asked for by state.");
        var ids = CampaignIds();
        var state = Choice<MembershipState>.Only(new Option<string?>("--state") { Description = "Only members in this state: enrolled, paused, finished or excluded." });
        var summary = Choice<CampaignSummaryFilter>.Only(new Option<string?>("--summary")
        {
            Description = "Only the people one count of campaign summary counts: waiting, failed, working, new, idle, sequence, out, paused, finished or removed.",
        });
        var activity = Choice<CampaignActivityFilter>.Only(new Option<string?>("--activity")
        {
            Description = "Only the people one count of campaign activity counts in the period of --since and --until: "
                + "people (anything at all), added, worked_on, contacted, replied, bounced, opted_out or removed. Removed people are included.",
        });
        var since = VerbOptions.Moment("--since", "With --activity: the period's start, included, as ISO-8601 UTC, or now.");
        var until = VerbOptions.Moment("--until", "With --activity: the period's end, not included, as ISO-8601 UTC, or now.");
        var query = new Option<string?>("--query") { Description = "Only people found by this text: a name, company, title, any channel value or the value of any custom field, never its name nor the provider's record kept beside the fields." };
        var audience = AudienceOption();
        var withoutArchived = ExcludeArchivedContactsOption();
        var limit = VerbOptions.Limit();
        var cursor = VerbOptions.Cursor();
        var human = VerbOptions.Human();
        command.Arguments.Add(ids);
        command.Options.Add(state);
        command.Options.Add(summary);
        command.Options.Add(activity);
        command.Options.Add(since);
        command.Options.Add(until);
        command.Options.Add(query);
        command.Options.Add(audience);
        command.Options.Add(withoutArchived);
        command.Options.Add(limit);
        command.Options.Add(cursor);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = RequestBody.Empty()
                .Set("campaign_ids", Ids(parseResult.GetValue(ids)))
                .Set("state", parseResult.GetValue(state))
                .Set("summary", parseResult.GetValue(summary))
                .Set("activity", parseResult.GetValue(activity))
                .Set("since", VerbOptions.ResolveMoment(parseResult.GetValue(since), TimeProvider.System))
                .Set("until", VerbOptions.ResolveMoment(parseResult.GetValue(until), TimeProvider.System))
                .Set("query", parseResult.GetValue(query))
                .Set("audience", parseResult.GetValue(audience))
                .Set("limit", parseResult.GetValue(limit))
                .Set("cursor", parseResult.GetValue(cursor));
            ExcludeArchivedContacts(body, parseResult.GetValue(withoutArchived));

            return OperationRunner.RunAsync(env, Operations.CampaignListContacts, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.Members), cancellationToken);
        });

        return command;
    }

    private static Command Summary(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "summary",
            "How many of each campaign's people are waiting on you, failed, working, new, idle, in the sequence, out, paused, finished or removed, now. "
            + "A person may be in several counts; campaign list-contacts --summary lists who.");
        var ids = CampaignIds();
        var audience = AudienceOption();
        var withoutArchived = ExcludeArchivedContactsOption();
        var human = VerbOptions.Human();
        command.Arguments.Add(ids);
        command.Options.Add(audience);
        command.Options.Add(withoutArchived);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = RequestBody.Empty().Set("campaign_ids", Ids(parseResult.GetValue(ids))).Set("audience", parseResult.GetValue(audience));
            ExcludeArchivedContacts(body, parseResult.GetValue(withoutArchived));
            return OperationRunner.RunAsync(env, Operations.CampaignSummary, body, Named(env, parseResult.GetValue(human), CampaignRenderers.Summary), cancellationToken);
        });

        return command;
    }

    private static Command Activity(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "activity",
            "How many of each campaign's people had anything happen to them, were added, worked on, contacted, replied for the first time, "
            + "bounced, opted out or removed in a period. "
            + "A person may be in several counts; campaign list-contacts --activity lists who.");
        var ids = CampaignIds();
        var since = VerbOptions.Moment("--since", "The period's start, included, as ISO-8601 UTC, or now.");
        since.Required = true;
        var until = VerbOptions.Moment("--until", "The period's end, not included, as ISO-8601 UTC, or now.");
        until.Required = true;
        var audience = AudienceOption();
        var withoutArchived = ExcludeArchivedContactsOption();
        var human = VerbOptions.Human();
        command.Arguments.Add(ids);
        command.Options.Add(since);
        command.Options.Add(until);
        command.Options.Add(audience);
        command.Options.Add(withoutArchived);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = RequestBody.Empty()
                .Set("campaign_ids", Ids(parseResult.GetValue(ids)))
                .Set("since", VerbOptions.ResolveMoment(parseResult.GetValue(since), TimeProvider.System))
                .Set("until", VerbOptions.ResolveMoment(parseResult.GetValue(until), TimeProvider.System))
                .Set("audience", parseResult.GetValue(audience));
            ExcludeArchivedContacts(body, parseResult.GetValue(withoutArchived));
            return OperationRunner.RunAsync(env, Operations.CampaignActivity, body, Named(env, parseResult.GetValue(human), CampaignRenderers.Activity), cancellationToken);
        });

        return command;
    }

    private static Command ActivityByPeriod(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "activity-by-period",
            "One count of campaign activity over time: how many people it counts in each hour, day or week of a window, across "
            + "the campaigns named or every campaign not archived, in every project. A person counted on two days is in both, and once in the total `campaign activity` "
            + "gives for the window.");
        var ids = CampaignIds();
        var count = Choice<CampaignActivityFilter>.Only(new Option<string?>("--count")
        {
            Description = "The count: people (anything at all), added, worked_on, contacted, replied, bounced, opted_out or removed.",
            Required = true,
        });
        var period = Choice<ActivityPeriod>.Only(new Option<string?>("--period") { Description = "What each bucket is: hour, day or week (Monday to Sunday).", Required = true });
        var since = VerbOptions.Moment("--since", "The window's start, included, as ISO-8601 UTC, or now.");
        since.Required = true;
        var until = VerbOptions.Moment("--until", "The window's end, not included, as ISO-8601 UTC, or now.");
        until.Required = true;
        var zone = new Option<string?>("--zone")
        {
            Description = "The IANA time zone the hours, days and weeks are cut in, such as Europe/London; this machine's when absent.",
        };
        var audience = AudienceOption();
        var withoutArchived = ExcludeArchivedContactsOption();
        var human = VerbOptions.Human();
        command.Arguments.Add(ids);
        command.Options.Add(count);
        command.Options.Add(period);
        command.Options.Add(since);
        command.Options.Add(until);
        command.Options.Add(zone);
        command.Options.Add(audience);
        command.Options.Add(withoutArchived);
        command.Options.Add(human);
        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var body = RequestBody.Empty()
                .Set("campaign_ids", Ids(parseResult.GetValue(ids)))
                .Set("count", parseResult.GetValue(count))
                .Set("period", parseResult.GetValue(period))
                .Set("since", VerbOptions.ResolveMoment(parseResult.GetValue(since), TimeProvider.System))
                .Set("until", VerbOptions.ResolveMoment(parseResult.GetValue(until), TimeProvider.System))
                .Set("zone", parseResult.GetValue(zone) ?? ThisMachinesZone())
                .Set("audience", parseResult.GetValue(audience));
            ExcludeArchivedContacts(body, parseResult.GetValue(withoutArchived));
            return OperationRunner.RunAsync(env, Operations.CampaignActivityByPeriod, body, new RunOptions(parseResult.GetValue(human), CampaignRenderers.ActivityByPeriod), cancellationToken);
        });
        return command;
    }

    private static Command Audience(CliEnvironment env, Option<string?> actor)
    {
        var command = new Command(
            "audience",
            "Where the campaign's audience stands: how many members nobody has started on against the reserve's threshold, the "
            + "allowance and how much of it is used, and its audiences, the newest first, each with its definition, how many "
            + "people its searches landed, how many searches the provider took under it and the latest of them. "
            + "'campaign list-contacts --audience N' lists one audience's people.");
        var id = CampaignId();
        var limit = VerbOptions.Limit();
        var cursor = VerbOptions.Cursor();
        var searchLimit = new Option<int?>("--search-limit")
        {
            Description = "How many of each audience's searches to list, the newest first: 1 to 100, 10 when absent.",
        };
        var human = VerbOptions.Human();
        command.Arguments.Add(id);
        command.Options.Add(limit);
        command.Options.Add(cursor);
        command.Options.Add(searchLimit);
        command.Options.Add(human);

        command.SetAction((parseResult, cancellationToken) =>
        {
            ActorOption.Parse(parseResult.GetValue(actor), env.AttemptFromEnvironment());
            var campaign = parseResult.GetValue(id);
            var body = RequestBody.Empty()
                .Set("campaign_id", campaign)
                .Set("limit", parseResult.GetValue(limit))
                .Set("cursor", parseResult.GetValue(cursor))
                .Set("search_limit", parseResult.GetValue(searchLimit));
            var options = new RunOptions(parseResult.GetValue(human))
            {
                RenderHumanAsync = async (json, ct) => AudienceRenderers.CampaignAudience(json, await DefinitionSchemaAsync(env, campaign, json, ct).ConfigureAwait(false)),
            };
            return OperationRunner.RunAsync(env, Operations.CampaignAudience, body, options, cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// What the plugin the campaign's route for searches declares an audience's definition to be, read from
    /// <c>operation.describe</c> to lay the definitions out by; null where the view shows no audience or the description
    /// cannot be read, and the definitions are then shown as stored.
    /// </summary>
    private static async Task<JsonObject?> DefinitionSchemaAsync(CliEnvironment env, string? campaign, string json, CancellationToken cancellationToken)
    {
        if (RenderText.Read<CampaignAudienceResponse>(json) is not { Audiences.Count: > 0 })
        {
            return null;
        }

        var body = RequestBody.Empty().Set("campaign_id", campaign).Set("operation", "audience.search");
        var (_, response) = await OperationRunner.SendAsync(env with { Out = TextWriter.Null }, Operations.OperationDescribe, body, cancellationToken)
            .ConfigureAwait(false);
        return response is { IsSuccess: true } && RenderText.Read<OperationDescriptionDto>(response.Body) is { Definition: { } definition }
            ? definition
            : null;
    }

    /// <summary>The days a person at this machine lives by: its zone's IANA id, or UTC when it has none.</summary>
    private static string ThisMachinesZone()
    {
        var local = TimeZoneInfo.Local;
        if (local.HasIanaId)
        {
            return local.Id;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(local.Id, out var iana) ? iana : "UTC";
    }

    /// <summary>
    /// How counts that name each campaign by its id alone are shown to people: by each campaign's name, read from the
    /// campaign listing, archived campaigns included, page after page until every campaign the counts show is named. A
    /// listing that cannot be read leaves the rest unnamed, and the counts are shown all the same. JSON output asks
    /// nothing more.
    /// </summary>
    internal static RunOptions Named(CliEnvironment env, bool human, Func<string, IReadOnlyDictionary<string, string>, string?> render) =>
        new(human)
        {
            RenderHumanAsync = async (json, cancellationToken) =>
                render(json, await CampaignNamesAsync(env, CountedIds(json), cancellationToken).ConfigureAwait(false)),
        };

    private static async Task<IReadOnlyDictionary<string, string>> CampaignNamesAsync(
        CliEnvironment env, IReadOnlySet<string> ids, CancellationToken cancellationToken)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        string? cursor = null;
        while (ids.Any(id => !names.ContainsKey(id)))
        {
            var body = RequestBody.Empty().Set("include_archived", true).Set("limit", NamesPage).Set("cursor", cursor);
            var (_, response) = await OperationRunner.SendAsync(env with { Out = TextWriter.Null }, Operations.CampaignList, body, cancellationToken)
                .ConfigureAwait(false);
            if (response is not { IsSuccess: true } || RenderText.Read<Page<CampaignSummaryDto>>(response.Body) is not { Items: { } items } page)
            {
                break;
            }

            foreach (var campaign in items)
            {
                names[campaign.Id] = campaign.Name;
            }

            cursor = page.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }

        return names;
    }

    private static HashSet<string> CountedIds(string json)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (JsonNode.Parse(json) is JsonObject counts && counts["campaigns"] is JsonArray rows)
            {
                foreach (var row in rows)
                {
                    if (row?["campaign_id"] is JsonValue value && value.TryGetValue<string>(out var id))
                    {
                        ids.Add(id);
                    }
                }
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // A body that is not the counts is printed raw by the renderer; there is nothing to name.
        }

        return ids;
    }

    /// <summary>The campaigns named, or nothing at all when none is: then the runtime answers for every campaign not archived, in every project.</summary>
    internal static JsonArray? Ids(string[]? ids) =>
        ids is null || ids.Length == 0 ? null : new JsonArray([.. ids.Select(id => (JsonNode?)JsonValue.Create(id))]);

    internal static Argument<string[]> CampaignIds() => new("campaign-id")
    {
        Description = "The campaigns, as cmp_...; none means every campaign not archived, in every project.",
        Arity = ArgumentArity.ZeroOrMore,
    };

    private static Argument<string> CampaignId() => new("campaign-id") { Description = "The campaign, as cmp_...." };

    /// <summary>One of the campaign's audiences, by the number the campaign knows it by; never a bare <c>--version</c>, which names nothing.</summary>
    private static Option<int?> AudienceOption() => new("--audience")
    {
        Description = "Only the people a search landed under this audience of the campaign, by its number, each count by its own "
            + "definition; name that one campaign alone. 'jason campaign audience <campaign-id>' lists its audiences.",
    };

    /// <summary>
    /// <c>--exclude-archived-contacts</c>, said in the same words on every people read that takes it: the summary, the list and
    /// the two reads behind the activity counts.
    /// </summary>
    private static Option<bool> ExcludeArchivedContactsOption() => new("--exclude-archived-contacts")
    {
        Description = "Leave out archived contacts, whom contact list shows only with --include-archived; by default they are included.",
    };

    /// <summary>Sends <c>exclude_archived_contacts</c> only when the flag is given, so a request without it is what it always was.</summary>
    private static void ExcludeArchivedContacts(JsonObject body, bool given)
    {
        if (given)
        {
            body.Set("exclude_archived_contacts", true);
        }
    }

    /// <summary><c>--project</c> takes a project's id, as every verb that names a project does.</summary>
    private static Option<string?> ProjectOption(string description) => new("--project") { Description = description };
}
