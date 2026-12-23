// Narrow on purpose: only what a screen reads. Statuses are strings because the recorded fixtures are JSON, and
// `satisfies` holds these shapes to them (src/test/fixtures.ts).
export type ActorRef = { type: string; id: string | null };
export type Page<T> = { items: T[]; next_cursor: string | null };
export type ErrorDetail = { field: string; code: string; message: string };
export type ErrorBody = { code: string; message: string; retryable: boolean; details?: ErrorDetail[] };
export type ErrorEnvelope = { error: ErrorBody };

export type ApprovalSummary = {
    id: string;
    work_item_id: string;
    campaign_id: string;
    operation: string;
    status: string;
    reason: string;
    plugin_id: string;
    requested_at: string;
    decided_at: string | null;
    decided_by: ActorRef | null;
    campaign_name: string;
    contact_name: string | null;
    /** The send-mode preferences nobody has set yet; absent from a runtime older than the send modes. */
    send_modes_unset?: string[];
};
export type Approval = ApprovalSummary & {
    subject: Record<string, unknown>;
    preview: Record<string, unknown>;
    decision_reason: string | null;
};
/** One page of the provider's accounts a send can go from, read for a campaign (`sender.list`). */
export type SenderListRequest = {
    campaign_id: string;
    owners: string;
    sender_channel?: string;
    limit?: number;
    offset?: number;
};
export type SenderAccount = {
    external_id: string;
    channel: string;
    /** The sending name the provider holds for the account now; null where it holds none. */
    name: string | null;
    address: string | null;
    status: string;
    owner: string;
};
export type SenderListResponse = { plugin_id: string; items: SenderAccount[]; has_more: boolean };
export type ApprovalListRequest = {
    status?: string;
    statuses?: string[];
    campaign_id?: string;
    limit?: number;
    cursor?: string;
};
export type ApprovalDecisionRequest = { approval_id: string; actor: ActorRef; reason?: string };

export type DecisionOption = { label: string; detail: string | null };
export type DecisionReference = { kind: string | null; id: string };
/** The conversation a question is about, as the runtime recorded it at the raise. */
export type DecisionThread = { plugin_id: string; thread_id: string };
export type DecisionSummary = {
    id: string;
    campaign_id: string;
    work_item_id: string;
    status: string;
    question: string;
    raised_at: string;
    answered_at: string | null;
    answered_by: ActorRef | null;
    campaign_name: string;
    contact_name: string | null;
    /**
     * What the question is about: the thread the runtime woke its own responder for and vouches for, or null. Absent from
     * a runtime older than the field, which says nothing of it.
     */
    thread?: DecisionThread | null;
};
export type Decision = DecisionSummary & {
    attempt_id: string;
    options: DecisionOption[] | null;
    references: DecisionReference[] | null;
    answer: string | null;
    chosen_option: string | null;
};
export type DecisionListRequest = {
    status?: string;
    statuses?: string[];
    campaign_id?: string;
    limit?: number;
    cursor?: string;
};
export type DecisionAnswerRequest = {
    decision_id: string;
    actor: ActorRef;
    answer: string;
    option?: string;
    reason?: string;
};

export type SystemInfo = {
    runtime_version: string;
    api_version: string;
    instance_id: string;
    pid: number;
    started_at: string;
    data_dir: string;
    database: { applied_migrations: string[]; newly_applied: string[]; backup_file: string | null };
    dispatcher: {
        state: string;
        tick_seconds: number;
        max_parallel: number;
        running_attempts: number;
        last_scan_at: string | null;
        scans: number;
        summons: number;
    };
    plugins: { active_count: number; snapshot_id: string; loaded_at: string; last_reload_activated: boolean | null };
    routes: {
        snapshot_id: string;
        activated_at: string;
        global_default_plugin: string | null;
        global_override_count: number;
        campaign_route_count: number;
        /** How many of the two counts above name a channel; absent from a runtime older than channel routes. */
        channel_route_count?: number;
    };
    update?: { available: boolean; version: string; checked_at: string; release_notes_url: string | null } | null;
    listening?: { port: number; configured_port: number } | null;
    ui?: {
        source: string;
        directory: string;
        version: string | null;
        api_version: string | null;
        api_version_matches: boolean;
        digest: string | null;
        problem: string | null;
    } | null;
    harness?: {
        root: string;
        root_state: string;
    } | null;
    notifications?: NotificationsInfo | null;
    /** The installation's send mode for a cold and for a warm contact; absent from a runtime older than the send modes. */
    send_modes?: { cold: ModeInForce; warm: ModeInForce };
    /** How each package the running release publishes stands against what is installed; absent from an older runtime. */
    released_plugins?: ReleasedPlugin[] | null;
};

/** One package the running release publishes, against the one installed under its id. */
export type ReleasedPlugin = {
    id: string;
    /** `current`, `behind`, `differs` or `not_installed`. */
    state: string;
    released: { version: string; digest: string };
    installed: { version: string; digest: string } | null;
};

/** One capability as `plugin.list` says it: what the manifest asks for, and what the person granted. */
export type CapabilityGrant = { requested: string[]; granted: string[] };

/** A plugin as `plugin.list` lists it: its manifest's facts, what it asks for and is granted, and its state. */
export type ListedPlugin = {
    id: string;
    version: string;
    /** `provider`, `notification` or `subscriber`. */
    kind: string;
    name: string | null;
    description: string | null;
    homepage: string | null;
    digest: string;
    operations: string[];
    capabilities: {
        exec: { requested: { name: string }[]; granted: string[] } | null;
        http: CapabilityGrant | null;
        env: CapabilityGrant | null;
        api: CapabilityGrant | null;
        subscriptions: CapabilityGrant | null;
        any_granted_host?: boolean;
        files?: { append: boolean; granted: string[] } | null;
    };
    /** `valid` or `unavailable`. */
    status: string;
    problems: PluginProblem[];
    /** The schema a binding to this plugin must satisfy, as its manifest declares it; null where it declares none. */
    binding_schema?: Record<string, unknown> | null;
    /** The settings the manifest declares and which keys are set, never a value; absent from a runtime before them. */
    config?: PluginConfig;
};

/**
 * A plugin's settings as `plugin.list` says them: the manifest's entries (null where it has no section), every key that
 * holds a value in force, the declared variables granted and present, and each required key it will read that neither
 * gives (null where nothing is declared). Names only: no member can hold a value.
 */
export type PluginConfig = {
    declared: PluginConfigEntry[] | null;
    set: string[];
    variables: string[];
    missing: string[] | null;
};

/** One setting a manifest declares. `label`, `help` and `values` are the package author's text, shown as text only. */
export type PluginConfigEntry = {
    key: string;
    label: string;
    secret: boolean;
    required: boolean;
    help: string | null;
    variable: string | null;
    /** The key read instead where the binding names a destination: `{destination}` and a suffix. */
    destination_key: string | null;
    /** The only texts it takes, 2 to 16; `["true","false"]` exactly is a switch. */
    values?: string[] | null;
    /**
     * For an entry with `values`, the one of them the value in force equals; absent where none is set, or where the value
     * in force is none of them ("set to something else": the key is in `set`).
     */
    value?: string | null;
};

/** `plugin.set_config`: one setting's value, which travels in this body and nowhere else. */
export type PluginSetConfigRequest = { plugin_id: string; key: string; value: string };

/** `plugin.unset_config`. */
export type PluginUnsetConfigRequest = { plugin_id: string; key: string };

/** `notification.name`: a plugin named as a channel with its binding, replaced whole. */
export type NotificationNameRequest = { channel: string; binding: Record<string, string> };

/** `notification.test`. */
export type NotificationTestRequest = { channel: string };

/** What one channel did with one notification, as a journal line records it. */
export type ChannelOutcome = {
    channel: string;
    kind: string;
    /** `delivered`, `silenced`, `failed` or `not_attempted`. */
    outcome: string;
    code?: string;
    class?: string;
    reason?: string;
    detail?: string;
    attempts?: number;
};

/** `notification.test`'s answer: the test's id, whether the channel is switched on, and what it did. */
export type NotificationTestResponse = { notification_id: string; on: boolean; channel: ChannelOutcome };

/** One problem a manifest or a load has, with the runtime's words. */
export type PluginProblem = { code: string; path: string | null; message: string };

/** What the last reload of the plugins did: whether it was activated, and what it refused. */
export type ReloadReport = {
    at: string;
    source: string;
    activated: boolean;
    candidates: { directory: string; id: string | null; status: string; problems: PluginProblem[] }[];
    routes: { route: string; code: string; message: string }[];
    subscriptions: { setting: string; code: string; message: string }[];
};

/** `plugin.list`, and the answer of `plugin.grant`, `plugin.revoke` and `plugin.reload`. */
export type PluginRegistry = {
    snapshot: { id: string; loaded_at: string; source: string; plugin_count: number };
    plugins: ListedPlugin[];
    last_reload: ReloadReport | null;
    activated: boolean;
};

/** `plugin.grant` and `plugin.revoke`: one entry of one capability of one plugin. */
export type PluginGrantRequest = { plugin_id: string; capability: string; entry: string };

/** Where one subscribed journal kind stands, as `subscription.list` and `subscription.rewind` answer it. */
export type SubscriptionKind = {
    kind: string;
    chain: string[];
    cursor: string | null;
    head: string | null;
    lag: number;
    waiting_on: string[];
    in_flight: { run: string; line: string; started_at: string; retry_at: string | null } | null;
    rest_until: string | null;
};

/** One run of a kind's chain, as `subscription.runs` answers it. */
export type SubscriptionRun = {
    id: string;
    kind: string;
    line: string;
    /** `running`, `succeeded`, `failed` or `superseded`. */
    status: string;
    started_at: string;
    ended_at: string | null;
    /** Each invocation of a handler; `outcome`, `code` and `duration_ms` once it ended. */
    handlers: { plugin_id: string; started_at: string; outcome?: string; code?: string | null; duration_ms?: number }[];
    failure: { plugin_id: string; class: string; code: string } | null;
    /** What the chain's handlers said they did, by plugin id (a HubSpot handler's `outcome` and `reason`, say). */
    envelope?: Readonly<Record<string, unknown>> | null;
};

/** What `system.info` says of the notification channels: whether they are on, and what each did with the last one. */
export type NotificationsInfo = {
    enabled: boolean;
    channels: NotificationChannel[];
    last_notification_id: string | null;
    last_at: string | null;
};

export type NotificationChannel = {
    channel: string;
    kind: string;
    on: boolean;
    /** `delivered`, `silenced`, `failed` or `not_attempted`; null before anything was sent. */
    outcome: string | null;
    reason: string | null;
    code: string | null;
    class: string | null;
    at: string | null;
    /** The toast's: `available`, or `no_desktop`. */
    presence?: string | null;
    /**
     * A plugin channel's: `ready`, or why a notification given to it now would not be tried (`unavailable`, `not_declared`,
     * `binding_invalid`); null for the toast, absent from a runtime older than the switch.
     */
    readiness?: string | null;
    /** What is missing where the channel is not ready, in the runtime's words. */
    readiness_detail?: string | null;
};

/** The body of `notification.enable` and `notification.disable`: one channel, `toast` or a plugin's id. */
export type NotificationSwitchRequest = { channel: string; reason?: string };
export type Plugin = {
    id: string;
    version: string;
    kind: string;
    operations: string[];
    status: string;
    digest: string;
};
/** A route by channel: operation, then channel, then the plugin. It is never the operation's own route. */
export type ChannelRoutes = Record<string, Record<string, { plugin_id: string }>>;
export type Routes = {
    routing_snapshot_id: string;
    plugin_snapshot_id: string;
    global: {
        default: { plugin_id: string } | null;
        operations: Record<string, { plugin_id: string }>;
        channels: ChannelRoutes;
    };
    campaigns: { campaign_id: string; channels: ChannelRoutes }[];
};
export type RouteResolveRequest = { campaign_id: string; operation: string; channel?: string };
/** Where one operation of one campaign would go: the plugin the active routes name, and whether it could run it. */
export type RouteResolution = {
    operation: string;
    campaign_id: string;
    plugin_id: string | null;
    scope: string | null;
    /** The account the route names, in the plugin's own words: its binding as the route holds it; null where it names none. */
    binding: Record<string, unknown> | null;
    usable: boolean;
    /** What the claim would refuse the route for, in the claim's own codes; none when it is usable. */
    problems: ErrorDetail[];
    /** The channel the answer was resolved for; null when none was named. */
    channel: string | null;
};
export type UiToken = { id: string; issued_to: string; issued_at: string; last_used_at: string | null };
export type UiTokens = { items: UiToken[] };
export type UiRevokeRequest = { token_id?: string; all?: boolean };
export type UiRevoke = { revoked: number };
export type UiSession = { token: string; token_id: string; actor_id: string; api_version: string; instance_id: string };

export type AttemptError = {
    code: string;
    message: string;
    retriable: boolean;
    class?: string;
    details?: ErrorDetail[];
};
export type WorkItemSummary = {
    id: string;
    campaign_id: string;
    contact_id: string | null;
    kind: string;
    role: string | null;
    operation: string | null;
    execution_profile: string | null;
    status: string;
    eligible: boolean;
    priority: number;
    not_before: string | null;
    due_at: string | null;
    retry_after: string | null;
    created_by: ActorRef;
    attempt_count: number;
    current_attempt_id: string | null;
    last_error: AttemptError | null;
    created_at: string;
    updated_at: string;
    finished_at: string | null;
    campaign_name: string;
    contact_name: string | null;
    running_since?: string | null;
};
export type AttemptProvenance = { plugin_id: string | null; plugin_version: string | null; operation: string | null };
export type Attempt = {
    id: string;
    number: number;
    status: string;
    command: string;
    execution_profile: string | null;
    error: AttemptError | null;
    launch: { exit_code: number | null } | null;
    claimed_at: string;
    started_at: string | null;
    finished_at: string | null;
    provenance?: AttemptProvenance;
};
export type ReportSummary = { id: string; received_at: string; reporter: ActorRef; effect: string; summary: string };
export type WorkItem = WorkItemSummary & {
    max_attempts: number | null;
    context: Record<string, unknown>;
    attempts?: Attempt[];
    external_reports?: ReportSummary[];
};
export type WorkItemFilterRequest = {
    campaign_id?: string;
    contact_id?: string;
    status?: string[];
    kind?: string;
    role?: string;
    order?: string;
    since?: string;
    until?: string;
};
export type WorkItemListRequest = WorkItemFilterRequest & { limit?: number; cursor?: string };
export type WorkItemCount = { total: number };
export type WorkItemUpdateRequest = {
    work_item_id: string;
    priority?: number;
    not_before?: string | null;
    due_at?: string | null;
    set?: Record<string, unknown>;
    reason?: string;
    actor?: ActorRef;
};
export type WorkItemCancelRequest = { work_item_id: string; reason?: string; actor?: ActorRef };
export type JournalEntry = {
    id: string;
    ts: string;
    actor: ActorRef;
    kind: string;
    key: string | null;
    old: unknown;
    new: unknown;
    reason: string | null;
    campaign_id: string | null;
    work_item_id: string | null;
    contact_id: string | null;
    campaign_name: string | null;
    contact_name: string | null;
    work_item_kind: string | null;
    work_item_role: string | null;
    work_item_operation: string | null;
    actor_role: string | null;
};
export type JournalListRequest = {
    campaign_id?: string;
    work_item_id?: string;
    contact_id?: string;
    kinds?: string[];
    /** Keeps the lines at or after this moment, ISO-8601 UTC. */
    since?: string;
    limit?: number;
    cursor?: string;
};
export type CampaignSummary = {
    id: string;
    name: string;
    status: string;
    /** When the agent was made and last changed, as `campaign.list` says them; absent where only the state was read. */
    created_at?: string;
    updated_at?: string;
};
export type CampaignListRequest = { query?: string; include_archived?: boolean; limit?: number; cursor?: string };
export type Campaign = CampaignSummary & {
    project_id: string;
    folder_path: string | null;
    context: Record<string, unknown>;
    external_ids: ExternalId[];
    execution_profile: string | null;
    review_seconds?: number;
    created_at: string;
    updated_at: string;
    archived_at: string | null;
    /** The campaign's own send modes, each null where it sets none; absent from a runtime older than the send modes. */
    send_modes?: { cold: string | null; warm: string | null };
    /** The mode a send to a cold or a warm contact goes under now, and where it comes from. */
    send_modes_in_force?: { cold: ModeInForce; warm: ModeInForce };
};
/** A send mode in force: `automatic` or `every_message`, from the `campaign`, the `preference` or the `default`. */
export type ModeInForce = { mode: string; source: string };
/** `campaign.set_send_mode`: a mode word sets the agent's own, null gives it back, an absent member is left alone. */
export type CampaignSetSendModeRequest = {
    campaign_id: string;
    cold?: string | null;
    warm?: string | null;
    actor?: ActorRef;
    reason?: string;
};
export type Project = { id: string; name: string; slug: string; default: boolean; folder_path: string | null };
export type CampaignTransitionRequest = { campaign_id: string; reason?: string; actor?: ActorRef };
/** The most campaigns one read names in `campaign_ids`: the runtime refuses more. */
export const campaignIdsLimit = 100;
export type CampaignSummaryRequest = { campaign_ids?: string[]; exclude_archived_contacts?: boolean };
export type CampaignSummaryRow = {
    campaign_id: string;
    people: number;
    waiting: number;
    failed: number;
    working: number;
    new: number;
    idle: number;
    sequence: number;
    out: number;
    /** The members whose line is paused. Absent from a runtime that does not count it. */
    paused?: number;
    /** The members whose line is ended; new and idle leave them out. Absent from a runtime that does not count it. */
    finished?: number;
    removed: number;
    sequence_linked: boolean;
};
/** The same counts across every campaign asked, each person counted once however many of them count the person. */
export type CampaignSummaryTotal = Omit<CampaignSummaryRow, 'campaign_id' | 'sequence_linked'>;
export type CampaignSummaryResponse = { campaigns: CampaignSummaryRow[]; total: CampaignSummaryTotal };
export type CampaignActivityRequest = {
    campaign_ids?: string[];
    since: string;
    until: string;
    exclude_archived_contacts?: boolean;
};
export type CampaignActivityRow = {
    campaign_id: string;
    people: number;
    added: number;
    worked_on: number;
    contacted: number;
    replied: number;
    bounced: number;
    opted_out: number;
    removed: number;
};
export type CampaignActivityTotal = Omit<CampaignActivityRow, 'campaign_id'>;
/** The replies a role judged between two instants, `since` included and `until` not: without campaigns, every one that is not archived. */
export type ReplyCountRequest = { campaign_ids?: string[]; since: string; until: string };
/** One word of a verdict, with the replies carrying it and the conversations they are in. */
/** The word of a verdict that says a conversation is interested: the one the Dashboard and an agent's Results both count by. */
export const interestedWord = 'interested';
export type ReplyCountCategory = { category: string; replies: number; threads: number };
export type ReplyCountTotal = { replies: number; threads: number; categories: ReplyCountCategory[] };
export type ReplyCountResponse = {
    campaigns: (ReplyCountTotal & { campaign_id: string })[];
    total: ReplyCountTotal;
};
export type CampaignActivityResponse = { campaigns: CampaignActivityRow[]; total: CampaignActivityTotal };
/** What each bucket of a series is: an hour, a day or a Monday-to-Sunday week of the zone. */
export type ActivityPeriod = 'hour' | 'day' | 'week';
export type CampaignActivityByPeriodRequest = {
    campaign_ids?: string[];
    count: string;
    period: string;
    since: string;
    until: string;
    zone?: string;
    exclude_archived_contacts?: boolean;
};
/** One count with the bucket as its period: people once within it, so buckets may add up to more than campaign.activity's total over the window. */
export type ActivityBucket = { start: string; end: string; value: number };
export type CampaignActivityByPeriodResponse = { period: string; zone: string; buckets: ActivityBucket[] };
/** What a listed person is counted for: an approval or a question waiting, a failure, or what happened in the period. */
export type MembershipWhy = {
    kind: string;
    text: string | null;
    code: string | null;
    at: string | null;
    approval_id: string | null;
    decision_id: string | null;
};
/** A campaign that lists the person, and what it counts them for when a count was asked. */
export type CountedIn = { campaign_id: string; why?: MembershipWhy };
/** A person listed once: the first of their memberships' state and why, and every campaign that lists them. */
export type MembershipItem = {
    contact: Contact;
    state: string;
    added_at: string;
    updated_at: string;
    why?: MembershipWhy;
    counted: CountedIn[];
    /** The touches the person has had in the first campaign, as the ceiling of touches counts them. */
    touches?: number;
    /** When the last of them was; null with none. Both absent from a runtime that does not count touches. */
    last_touch_at?: string | null;
};
export type ListContactsRequest = {
    campaign_id?: string;
    campaign_ids?: string[];
    state?: string;
    summary?: string;
    activity?: string;
    since?: string;
    until?: string;
    query?: string;
    limit?: number;
    cursor?: string;
    exclude_archived_contacts?: boolean;
};
export type Role = { id: string; name: string; builtin: boolean };
export type Channel = { channel: string; value: string; primary: boolean };
export type ExternalId = {
    plugin_id: string;
    kind: string;
    value: string;
    recorded_at: string;
    recorded_by_attempt_id?: string;
    diverged_value?: string | null;
    diverged_at?: string | null;
};
export type ContactCampaign = {
    campaign_id: string;
    campaign_name: string;
    state: string;
    added_at: string;
    updated_at: string;
    /**
     * The counts of campaign.summary that count the person in this campaign now; an excluded membership is in removed
     * alone. Absent from a runtime that does not say where a person stands.
     */
    standing?: string[];
};
export type Contact = {
    id: string;
    first_name: string | null;
    last_name: string | null;
    company: string | null;
    title: string | null;
    channels: Channel[];
    time_zone?: string | null;
    custom?: Record<string, unknown>;
    external_ids?: ExternalId[];
    created_at?: string;
    archived_at?: string | null;
    /** Read beside the record by contact.get, contact.list and campaign.list_contacts only. */
    campaigns?: ContactCampaign[] | null;
    last_activity?: JournalEntry | null;
};
export type ContactListRequest = {
    query?: string;
    campaign_id?: string;
    order?: string;
    /** Keeps the people one count of campaign.summary counts; refused beside channel or value. */
    summary?: string;
    include_archived?: boolean;
    limit?: number;
    cursor?: string;
};
/** A thread as the provider lists it; the runtime passes it through untouched. */
export type Thread = {
    external_id: string;
    channel: string | null;
    subject: string | null;
    preview?: string | null;
    last_activity_at?: string | null;
    unread: boolean | null;
    has_meeting_intent?: boolean | null;
};
export type Message = {
    external_id: string | null;
    direction: string;
    sent_at: string | null;
    from: string | null;
    to: string[] | null;
    subject: string | null;
    body: string | null;
    truncated: boolean;
};
export type ContactThreadsRequest = { contact_id: string; plugin_id?: string; limit?: number; offset?: number };
export type ContactThreads = { plugin_id: string; items: Thread[]; has_more: boolean };
export type ContactThreadRequest = {
    contact_id: string;
    plugin_id?: string;
    thread_id: string;
    limit?: number;
    offset?: number;
};
export type ContactThread = { plugin_id: string; thread: Thread; messages: Message[]; has_more: boolean };
export type AddContactsRequest = {
    campaign_id: string;
    contacts: { contact_id: string }[];
    reason?: string;
    actor?: ActorRef;
};
/** One person of a list given as payloads, as `campaign.add_contacts` takes one: only the values given. */
export type ListContact = {
    first_name?: string;
    last_name?: string;
    company?: string;
    title?: string;
    time_zone?: string;
    channels?: { channel: string; value: string }[];
    custom?: Record<string, string>;
};
/** A list added as payloads, each matched by `match_by` so a person held is found and none is added twice. */
export type ListAddRequest = {
    campaign_id: string;
    match_by: string;
    contacts: ListContact[];
    reason: string;
    actor?: ActorRef;
};
export type AddContactsResult = {
    campaign_id: string;
    summary: { added: number; already_member: number; rejected: number };
    items: {
        index: number;
        status: string;
        contact_id: string | null;
        /** Whether the runtime made the person, rather than finding one it held; absent from an earlier runtime. */
        contact_created?: boolean;
        state: string | null;
        error: { code: string; message: string; details?: { field: string; code: string; message: string }[] } | null;
    }[];
};
// The person panel: what it reads and what its acts send, as the runtime takes and answers them.
export type ContactChannel = Channel & { label?: string | null; data?: unknown };
export type ChannelInput = { channel: string; value: string; label?: string | null; primary?: boolean; data?: unknown };
export type ContactUpdateRequest = {
    contact_id: string;
    first_name?: string | null;
    last_name?: string | null;
    company?: string | null;
    title?: string | null;
    time_zone?: string | null;
    channels?: ChannelInput[];
    reason?: string;
    actor?: ActorRef;
};
export type Suppression = { id: string; channel: string; value: string; reason: string | null; created_at: string };
export type SuppressionListRequest = { channel: string; value?: string; limit?: number; cursor?: string };
export type SuppressionRequest = { channel: string; value: string; reason?: string; actor?: ActorRef };
export type SuppressionRemoved = { channel: string; value: string; removed: boolean };
export type RemoveContactsRequest = { campaign_id: string; contact_ids: string[]; reason?: string; actor?: ActorRef };
export type RemoveContactsResult = {
    campaign_id: string;
    summary: { removed: number; not_member: number; already_excluded: number; rejected: number };
    items: {
        index: number;
        status: string;
        contact_id: string | null;
        error: { code: string; message: string } | null;
    }[];
};
export type WorkItemCreateRequest = {
    campaign_id: string;
    kind: string;
    role?: string;
    operation?: string;
    contact_id?: string;
    context?: Record<string, unknown>;
    reason?: string;
    actor?: ActorRef;
};
export type WorkItemGetRequest = { work_item_id: string };
/** A work item as workitem.get answers it, with what it produced once it finished. */
export type WorkItemWithResult = WorkItem & { result: unknown };
/** The installation's daily limits of launches, as Needs you reads them: the day's end and how many items are held. */
export type LaunchesListRequest = Record<string, never>;
export type LaunchesList = { day: { end: string }; held: number };
export type LaunchesLiftRequest = { reason?: string; actor: ActorRef };
/** A lift as it stands: when the limits hold again, in which zone, and how many held items it let go. */
export type LaunchesLift = { until: string; time_zone: string; released: number; already_lifted: boolean };
