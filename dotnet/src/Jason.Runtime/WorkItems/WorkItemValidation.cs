using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Runtime.Approvals;
using Jason.Runtime.Audiences;
using Jason.Runtime.Campaigns;
using Jason.Runtime.Configuration;
using Jason.Runtime.Domain;
using Jason.Runtime.Routing;

namespace Jason.Runtime.WorkItems;

/// <summary>
/// What a caller may ask a work item to be. Every rule collects into one <see cref="ValidationErrors"/> rather
/// than throwing at the first problem, so a caller fixing a create call learns everything wrong with it at once;
/// no message repeats the submitted value.
/// </summary>
internal static partial class WorkItemValidation
{
    /// <summary>Where an argument problem is reported: the reserved context key, with the failing JSON pointer appended.</summary>
    private const string InputField = "context." + WorkItemService.InputKey;

    private const string ConversationReply = "conversation.reply";

    /// <summary>Role names are the roster's own spelling: lowercase with hyphens, as in <c>deliverability-specialist</c>.</summary>
    public static Regex RoleName { get; } = RoleNamePattern();

    /// <summary>A vendor-neutral operation is dotted lowercase, as in <c>campaign.get</c>.</summary>
    public static Regex OperationName { get; } = OperationNamePattern();

    /// <param name="profileExists">
    /// Whether the registry holds a profile of the name this request asks for. The caller reads it, because
    /// every rule in here is a reading of what was sent and nothing else.
    /// </param>
    /// <param name="killGraceMs">
    /// How long the invoker gives a child to stop once its budget is spent, which is part of the shortest lease
    /// a provider operation can be run under.
    /// </param>
    public static void ValidateCreate(WorkItemCreateRequest request, bool roleExists, bool profileExists, int killGraceMs, PatternTiming timing, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(errors);

        if (string.IsNullOrWhiteSpace(request.CampaignId))
        {
            errors.Add("campaign_id", "required", "campaign_id is required.");
        }

        if (request.Kind is null)
        {
            errors.Add("kind", "required", "kind is required.");
        }
        else if (request.Kind == WorkItemKind.AiRole)
        {
            ValidateRole(request.Role, roleExists, errors);
            if (request.Operation is not null)
            {
                errors.Add("operation", "not_allowed", "operation belongs to provider_op work; ai_role work names a role.");
            }
        }
        else
        {
            if (ValidateOperation(request.Operation, errors) is { } operation)
            {
                AudienceReadService.RefuseAsWork(operation, errors);
                ValidateProviderOperation(operation, request.Context?[WorkItemService.InputKey], timing, errors);
                CampaignAudiences.RefuseWritten(operation, request.Context?.ContainsKey(CampaignAudiences.ContextKey) == true, errors);
                FollowsDecision.RefuseWritten(operation, request.Context?.ContainsKey(FollowsDecision.Key) == true, errors);
                ValidateProviderTimeout(operation, request.TimeoutSeconds, killGraceMs, errors);
            }

            if (request.Role is not null)
            {
                errors.Add("role", "not_allowed", "role belongs to ai_role work; provider_op work names an operation.");
            }

            if (request.ResultFormat is not null)
            {
                errors.Add("result_format", "not_allowed", "result_format belongs to ai_role work; a provider operation answers in its own shape.");
            }
        }

        ValidateExecutionProfile(request.ExecutionProfile, profileExists, errors);
        ValidateWindow(request.NotBefore?.UtcDateTime, request.DueAt?.UtcDateTime, errors);
        ValidateOverrides(request.TimeoutSeconds, request.HeartbeatSeconds, request.MaxAttempts, errors);

        // A provider_op has already been told it may not carry one at all; measuring it too would report the
        // same field twice for a single mistake.
        if (request.Kind != WorkItemKind.ProviderOp)
        {
            ValidateResultFormat(request.ResultFormat, timing, errors);
        }

        ValidateWaitOn(request.WaitOn, errors);
        Doubts.ValidateCreate(request, errors);
        SendReview.RefuseAtCreate(request.Context, errors);
        ValidateReason(request.Reason, errors);
    }

    /// <summary>
    /// The items a create waits on, by their shape: at least one where the field is given, at most a wait's limit, each
    /// named once and none blank. Whether each is an item of the same campaign is read against the database at create.
    /// </summary>
    public static void ValidateWaitOn(IReadOnlyList<string>? waitOn, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (waitOn is null)
        {
            return;
        }

        if (waitOn.Count == 0)
        {
            errors.Add("wait_on", "invalid", "wait_on names at least one work item, or is left out.");
            return;
        }

        if (waitOn.Count > WorkItemWaitRequest.MaxWaitItems)
        {
            errors.Add("wait_on", "too_many", string.Create(CultureInfo.InvariantCulture, $"wait_on names at most {WorkItemWaitRequest.MaxWaitItems} work items."));
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < waitOn.Count; index++)
        {
            var field = string.Create(CultureInfo.InvariantCulture, $"wait_on[{index}]");
            if (string.IsNullOrWhiteSpace(waitOn[index]))
            {
                errors.Add(field, "invalid", "wait_on names a work item by its id, as wi_....");
            }
            else if (!seen.Add(waitOn[index].Trim()))
            {
                errors.Add(field, "duplicate", "wait_on names each work item once.");
            }
        }
    }

    /// <summary>The per-item overrides of the kind's defaults; null means "use the default" and is always allowed.</summary>
    public static void ValidateOverrides(int? timeoutSeconds, int? heartbeatSeconds, int? maxAttempts, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (timeoutSeconds is { } timeout && timeout is < 30 or > 86400)
        {
            errors.Add("timeout_seconds", "invalid", "timeout_seconds must be between 30 and 86400.");
        }

        if (heartbeatSeconds is { } heartbeat && heartbeat != 0 && heartbeat is < 10 or > 3600)
        {
            errors.Add("heartbeat_seconds", "invalid", "heartbeat_seconds must be 0 (no heartbeat) or between 10 and 3600.");
        }

        if (maxAttempts is { } attempts && attempts is < 1 or > 10)
        {
            errors.Add("max_attempts", "invalid", "max_attempts must be between 1 and 10.");
        }
    }

    /// <summary>A window that closes before it opens can never be run, so it is refused rather than stored.</summary>
    public static void ValidateWindow(DateTime? notBefore, DateTime? dueAt, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (notBefore is { } start && dueAt is { } deadline && deadline <= start)
        {
            errors.Add("due_at", "due_before_start", "due_at must be later than not_before.");
        }
    }

    /// <summary>
    /// The shape an answer must have, as a schema in the dialect this build publishes — the same one operation
    /// contracts are written in, so there is one shape language here and not two. It is a schema rather than a
    /// free-form sketch because the runtime enforces it when the answer arrives: a shape nothing can check is a
    /// request an executor may satisfy with a paragraph, and this is where that stops being possible. Its patterns are
    /// probed here too, as a plugin's binding patterns are when its package loads: one that cannot finish matching the
    /// probes on a warm engine, twice, is refused now, where its author can fix it, rather than left to time out against
    /// the answer at the end of the work.
    /// </summary>
    public static void ValidateResultFormat(JsonNode? resultFormat, PatternTiming timing, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(errors);
        if (resultFormat is null)
        {
            return;
        }

        // Weighed before it is read: the dialect check walks the document, and an unbounded document is not
        // something to walk first and measure afterwards.
        if (JsonSerializer.SerializeToUtf8Bytes(resultFormat, JasonJson.Options).Length > WorkItemService.MaxResultFormatBytes)
        {
            errors.Add(
                "result_format",
                "too_large",
                string.Create(CultureInfo.InvariantCulture, $"result_format must serialize to at most {WorkItemService.MaxResultFormatBytes} bytes."));
            return;
        }

        if (resultFormat is not JsonObject schema)
        {
            errors.Add("result_format", "invalid", "result_format must be a JSON object: a schema describing the answer.");
            return;
        }

        var problems = SchemaValidator.CheckDialect(schema);

        // Only a schema the dialect can run is probed: a pattern it refuses has nothing to time.
        if (problems.Count == 0)
        {
            problems = SchemaValidator.ProbePatterns(schema, timing);
        }

        foreach (var problem in problems)
        {
            errors.Add(
                string.IsNullOrEmpty(problem.Pointer) ? "result_format" : $"result_format{problem.Pointer}",
                problem.Reason,
                problem.Message);
        }
    }

    /// <summary>
    /// The profile the item asks to run under: a name, and therefore one the registry must already answer.
    /// A name nothing answers is refused where it is typed rather than discovered by the claim that could not
    /// resolve it.
    /// </summary>
    /// <remarks>
    /// A <em>disabled</em> profile is accepted here on purpose. Work is written long before it is claimed, and a
    /// profile taken out of service this morning may well be back by the time this item runs; the claim resolves
    /// the profile as it stands then, and refuses a disabled one there. Refusing it here would be refusing a
    /// name that is going to be perfectly good.
    /// </remarks>
    public static void ValidateExecutionProfile(string? executionProfile, bool profileExists, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrWhiteSpace(executionProfile))
        {
            return;
        }

        // One mistake, one message: a name too long to be stored is not also reported as a name nobody knows.
        if (executionProfile.Trim().Length > WorkItemService.MaxExecutionProfileLength)
        {
            errors.Add(
                "execution_profile",
                "too_long",
                string.Create(CultureInfo.InvariantCulture, $"execution_profile must be at most {WorkItemService.MaxExecutionProfileLength} characters."));
            return;
        }

        if (!profileExists)
        {
            errors.Add(
                "execution_profile",
                "unknown",
                "execution_profile must name an execution profile this runtime knows; create it with profile.create first.");
        }
    }

    public static void ValidateReason(string? reason, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (reason is not null && reason.Trim().Length > CampaignService.MaxReasonLength)
        {
            errors.Add(
                "reason",
                "too_long",
                string.Create(CultureInfo.InvariantCulture, $"reason must be at most {CampaignService.MaxReasonLength} characters."));
        }
    }

    private static void ValidateRole(string? role, bool roleExists, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            errors.Add("role", "required", "role is required for ai_role work.");
            return;
        }

        if (!RoleName.IsMatch(role.Trim()))
        {
            errors.Add(
                "role",
                "invalid",
                string.Create(CultureInfo.InvariantCulture, $"role must be lowercase letters, digits and hyphens, start with a letter and be at most {WorkItemService.MaxRoleLength} characters."));
            return;
        }

        // An unknown role would never be launchable, and a typo is far likelier than a role nobody added yet.
        if (!roleExists)
        {
            errors.Add("role", "unknown", "role must name a role this runtime knows; register it with role.add first.");
        }
    }

    /// <summary>
    /// What a published contract makes of a provider operation: the name must be one this build carries a
    /// contract for, and the caller's arguments must satisfy what that contract declares. Reading it while the
    /// item is being written is the whole point — otherwise a mistyped argument is discovered by the attempt
    /// that failed on it, hours later and with a plugin already called.
    /// </summary>
    public static void ValidateProviderOperation(string operation, JsonNode? input, PatternTiming timing, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(errors);

        if (OperationCatalog.Find(operation) is not { } contract)
        {
            errors.Add(
                "operation",
                "unknown",
                "operation must name an operation this runtime publishes a contract for: "
                    + string.Join(", ", OperationCatalog.All.Select(published => published.Id)) + ".");
            return;
        }

        ValidateInput(contract, input, timing, errors);
    }

    /// <summary>
    /// The arguments alone, for a patch that rewrites them. The operation itself is not patchable, so it is not
    /// measured again — and an item created by a build that published a contract this one does not is left alone
    /// here rather than stranded behind a field no patch can reach; the claim fails such an item closed anyway.
    /// </summary>
    public static void ValidateProviderInput(string operation, JsonNode? input, PatternTiming timing, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(errors);

        if (OperationCatalog.Find(operation) is { } contract)
        {
            ValidateInput(contract, input, timing, errors);
        }
    }

    /// <summary>
    /// A lease the runtime already knows cannot cover the run it is for. The child of a provider attempt is
    /// given the operation's own budget — never what is left of the lease — so an item that asks for less time
    /// than the operation declares could only ever end with the lease gone and the provider's answer unknown.
    /// It is refused rather than quietly raised: a number silently changed is one the planner still believes.
    /// </summary>
    /// <remarks>
    /// An item that names no lease of its own takes the kind's default, and
    /// <c>ProviderOpBudgetValidator</c> already holds that default to the same floor, so absence always passes.
    /// An operation this build publishes no contract for has no floor to measure against; such an item is
    /// refused where it is named, and an older row carrying one fails closed at the claim.
    /// </remarks>
    public static void ValidateProviderTimeout(string operation, int? timeoutSeconds, int killGraceMs, ValidationErrors errors)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(errors);

        if (timeoutSeconds is not { } lease || OperationCatalog.Find(operation) is not { } contract)
        {
            return;
        }

        var floor = ProviderOpBudgetValidator.FloorSeconds(contract.TimeoutMs, killGraceMs);
        if (lease >= floor)
        {
            return;
        }

        errors.Add(
            "timeout_seconds",
            "too_short",
            string.Create(
                CultureInfo.InvariantCulture,
                $"timeout_seconds must be at least {floor} for '{contract.Id}', which declares {contract.TimeoutMs} ms, plus the {killGraceMs} ms a child is given to stop."));
    }

    private static void ValidateInput(OperationContract contract, JsonNode? input, PatternTiming timing, ValidationErrors errors)
    {
        var declared = contract.ArgumentSchema;
        if (input is null)
        {
            // An item that carries no arguments is composed with an empty `args` object at claim, so an operation
            // that declares none required is already complete; one that declares any never will be.
            var required = Required(declared);
            if (required.Count > 0)
            {
                errors.Add(
                    InputField,
                    "required",
                    $"{InputField} must carry the arguments this operation declares as required: {string.Join(", ", required)}.");
            }

            return;
        }

        // The contract's reading, not the bare schema's: the provider's slot is set aside and held to being an object.
        var problems = contract.CheckArguments(input, timing);
        foreach (var problem in SchemaValidator.Verdicts(problems))
        {
            errors.Add(InputField + problem.Pointer, "invalid", problem.Message);
        }

        // A pattern that did not finish is no verdict on the arguments, so it is never reported as `invalid`: nothing
        // is written either way, and the request is answered as one to send again unless something else is wrong.
        foreach (var problem in problems.Where(problem => problem.Reason == SchemaValidator.PatternTimedOut))
        {
            errors.Unmeasured(InputField + problem.Pointer, problem.Message);
        }

        // Asked of arguments the contract takes, so what it reads is there to be read.
        if (problems.Count == 0)
        {
            ValidateMessageAnswered(contract, input, errors);
        }
    }

    /// <summary>
    /// A reply names the message it answers by the provider's identifier. The name Jason gives a message
    /// (<see cref="MessageName"/>) is none, and nor is the word that stands for an identifier that is not shown
    /// (<see cref="PlainValues.NotShown"/>): with either the provider would be asked for a message it does not hold.
    /// </summary>
    private static void ValidateMessageAnswered(OperationContract contract, JsonNode? input, ValidationErrors errors)
    {
        if (contract.Id == ConversationReply
            && input is JsonObject arguments
            && arguments["reply_to_message"] is JsonObject message
            && message["external_id"] is JsonValue identifier
            && identifier.TryGetValue(out string? name)
            && (MessageName.Is(name) || name == PlainValues.NotShown))
        {
            errors.Add(
                InputField + "/reply_to_message/external_id",
                "invalid",
                $"`{MessageName.Prefix}` and a moment is Jason's own name for a message, and `{PlainValues.NotShown}` stands in an answer for an identifier that is not shown; the provider knows neither: leave reply_to_message out, and the reply answers the thread's latest message, or name the message by the provider's identifier.");
        }
    }

    private static List<string> Required(JsonObject schema) =>
        schema["required"] is JsonArray names
            ? [.. names.Select(name => name?.GetValueKind() == JsonValueKind.String ? name.GetValue<string>() : null).OfType<string>()]
            : [];

    /// <summary>The operation as it will be stored when the name itself is well-formed, and null when it is not.</summary>
    private static string? ValidateOperation(string? operation, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(operation))
        {
            errors.Add("operation", "required", "operation is required for provider_op work.");
            return null;
        }

        var name = operation.Trim();
        if (name.Length > WorkItemService.MaxOperationLength || !OperationName.IsMatch(name))
        {
            errors.Add(
                "operation",
                "invalid",
                string.Create(CultureInfo.InvariantCulture, $"operation must be dotted lowercase words, such as campaign.get, and at most {WorkItemService.MaxOperationLength} characters."));
            return null;
        }

        return name;
    }

    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,63}\z")]
    private static partial Regex RoleNamePattern();

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)*\z")]
    private static partial Regex OperationNamePattern();
}
