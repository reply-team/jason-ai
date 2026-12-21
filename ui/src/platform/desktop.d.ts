/**
 * The seam between the page and Jason Desktop: what the desktop's preload puts on `window.jasonDesktop`, and all of
 * it. In a browser it is absent, and the page draws one sentence (`src/own-place.ts`). The page is served from the
 * runtime's loopback origin in both; the desktop's main process checks every call's sender against that origin, so the
 * page checks nothing here. Every promise rejects with an Error whose message the page shows as text.
 */
export {};

/**
 * The journal kinds the Feed takes: a reply observed, an approval or a question waiting, an approval approved or
 * rejected, a question answered, a campaign created, started, paused or archived, work that stopped, and work that
 * succeeded where it was a send or the work of one of five roles (`DesktopFeedOperation`, `DesktopFeedRole`). Each is a
 * kind the runtime writes itself.
 */
export type DesktopFeedKind =
    | 'inbound_reply_observed'
    | 'approval_requested'
    | 'decision_raised'
    | 'campaign_created'
    | 'campaign_started'
    | 'campaign_paused'
    | 'workitem_failed'
    | 'workitem_expired'
    | 'provider_blocked'
    | 'approval_approved'
    | 'approval_rejected'
    | 'decision_answered'
    | 'campaign_archived'
    | 'workitem_succeeded';

/** The operations whose success the Feed shows, as a send the provider took. */
export type DesktopFeedOperation = 'message.send' | 'conversation.reply' | 'social_invitation.send';

/** The shipped roles whose finished work the Feed shows. */
export type DesktopFeedRole = 'planner' | 'researcher' | 'copywriter' | 'analyst' | 'deliverability-specialist';

/**
 * A journal line as the page hands it to the Feed: its id, moment, kind, campaign and work item, as `journal.list` and
 * the journal's stream carry them, and nothing else of it.
 */
export interface DesktopFeedLine {
    id: string;
    ts: string;
    kind: DesktopFeedKind;
    campaign_id: string;
    work_item_id: string | null;
    /** On a `workitem_succeeded` line alone: the operation or the role, one of them, from the closed lists; else absent. */
    work_item_operation?: DesktopFeedOperation;
    work_item_role?: DesktopFeedRole;
}

/**
 * One line of the Feed as the desktop keeps it: identifiers, a kind, a moment and a count, never a person's text.
 * `journal_id` and `at` are the newest journal line's it stands for; `count` how many lines of its kind and campaign
 * followed one another into it.
 */
export interface DesktopLineEntry {
    kind: 'line';
    journal_kind: DesktopFeedKind;
    journal_id: string;
    at: string;
    campaign_id: string;
    work_item_id?: string;
    /** On a `workitem_succeeded` line, exactly one of these two; else neither. */
    operation?: DesktopFeedOperation;
    role?: DesktopFeedRole;
    count: number;
    /** Present, and true, once a turn of the Feed was given the line with this count; a fold that raises it removes it. */
    given?: true;
}

/**
 * A page a `jason-desktop://` link opens, as the desktop parsed it from a closed table of addresses: the Feed, one of the
 * console's panels, or a screen at one entity whose id the desktop held to its shape. A link opens that page and does
 * nothing else.
 */
export type DesktopLink =
    | { page: 'feed' }
    | { page: 'needs' }
    | { page: 'campaigns' }
    | { page: 'campaign'; id: string }
    | { page: 'approval'; id: string }
    | { page: 'question'; id: string }
    | { page: 'workitem'; id: string }
    | { page: 'person'; id: string };

/** A command from the desktop's menu, tray or keybindings. The page ignores one it does not know. */
export type DesktopCommand =
    | 'chat.new'
    | 'navigate.chat'
    | 'navigate.attention'
    | 'navigate.campaigns'
    | 'navigate.activity'
    | 'navigate.performance'
    | 'navigate.workitems'
    | 'navigate.people'
    | 'navigate.system'
    | 'navigate.settings'
    | 'navigate.connect'
    | 'navigate.update';

/**
 * How hard the model thinks, as the host's own flag: one of five levels, the same words on every host. The desktop
 * passes no other word, `ultracode` and `ultra` among them.
 */
export type DesktopEffort = 'low' | 'medium' | 'high' | 'xhigh' | 'max';

/** What `chat.send` takes besides the text: never a campaign, which the conversation the desktop keeps decides. */
export interface DesktopChatOptions {
    /** The agent host the turn runs on: the `id` of one of `setup.status().hosts` whose `drivesChat` is true. */
    host: string;
    /** A model the host offers, by the name the host takes; absent, the host's own default. */
    model?: string;
    /**
     * An effort the model named takes, one of its `DesktopModel.efforts`; absent, the host's own. The desktop refuses a
     * send whose effort the model does not take, and one with an effort and no model, before any host starts.
     */
    effort?: DesktopEffort;
    /**
     * The mode the turn was approved for: the plan card's go names `ask_first`. The desktop refuses the send, with a
     * `done` that says why and before any host starts, when the conversation is in another mode; absent, the turn runs
     * in the mode the conversation is in.
     */
    mode?: DesktopChatMode;
    /**
     * Present, and true, when the words are the ones the person typed in the message box. A message whose first word is
     * `/export` is written to a file only with it; without it the desktop answers a `done` saying to type it there.
     * The page sends it with such a message alone.
     */
    typed?: true;
}

/**
 * A chat's access mode, chosen per conversation from the menu beside the composer and kept on its record. `full_access`,
 * the mode of every new chat, the Feed's included, and of one whose record names none: it acts on this computer without
 * asking, with no confirmation; a turn on Codex or on a Claude Code below its floor runs in Ask first instead, said once,
 * and the chat keeps the mode. `ask_first`: the agent asks on a card before anything the desktop does not settle itself.
 * `plan_only`: it reads and proposes, and changes nothing. `auto_edit`: Ask first, except that the six file commands
 * (mkdir, touch, mv, cp, rm, rmdir) run with no card on paths in the chat's own folder; no confirmation, Claude Code only.
 */
export type DesktopChatMode = 'ask_first' | 'plan_only' | 'auto_edit' | 'full_access';

/**
 * `updates.item()`: the desktop's version, its update item as the menu shows it, what the last check found, and the
 * version it knows of and has not installed.
 */
export interface DesktopUpdateItem {
    /** The desktop's own version, as its About says it. */
    version: string;
    /** The menu's update item: its label and whether it can be pressed now; null where the menu shows none. */
    item: { label: string; enabled: boolean } | null;
    /**
     * What the check the person last asked for found, in the desktop's words, wherever it was asked from: replaced by
     * their next check, null once the item moves to another step, at a restart, and before any. A look the desktop makes
     * by itself never writes one. A desktop of an earlier version answers without it.
     */
    said?: string | null;
    /**
     * The version the desktop knows of and has not installed: from the look that found it, its own or the person's, until
     * it is installed; for the deb, the one the system installed until the restart that finishes it. Null where there is
     * none. The page marks Settings with it. A desktop of an earlier version answers without it.
     */
    newer?: string | null;
    /**
     * Which step of an update the item is at, as the updater has it: `offered` (a newer version waits to be downloaded),
     * `downloading`, or `downloaded` (waits to be installed); null at every other step (idle, checking, installing, the
     * deb's restart, a demo run). `newer` is the version of those three steps. A desktop of an earlier version answers
     * without it, and the page then shows no card: it never reads a step from the label.
     */
    step?: 'offered' | 'downloading' | 'downloaded' | null;
}

/** A model the chat's box offers on a host: `id` the name the host takes, `label` the words to show, and its efforts. */
export interface DesktopModel {
    id: string;
    label: string;
    /** The effort levels it takes; empty when it takes none, and then the box shows no effort for it. */
    efforts: DesktopEffort[];
}

/** What a conversation's last turn was sent with: its host, its model (null: the host's own) and its effort. */
export interface DesktopChosen {
    host: string;
    model: string | null;
    effort: DesktopEffort | null;
}

/**
 * One conversation the desktop keeps under its data directory: a campaign's, one per campaign, or a set-up chat about
 * no campaign yet, any number of them. Its id is the `chatId` every other chat call takes.
 */
export interface DesktopConversation {
    /** `conv_` and 26 Crockford base-32 characters, made by the desktop. */
    id: string;
    /** The campaign it is about: `cmp_` and its ULID; null for a set-up chat and for the Feed. */
    campaignId: string | null;
    /**
     * Present, and true, for the Feed: the person's main chat, one per desktop, into which the journal's lines come. It is
     * never renamed, removed or handed over to a campaign.
     */
    main?: true;
    /**
     * The name a person gave it, one line within sixty characters, which nothing replaces afterwards; else the
     * campaign's name, one line; else for a set-up chat a name of two to five words the desktop asked its model for
     * after the first turn, or the first sixty characters of the person's first message, or "New chat". A person's or a
     * model's text, shown as text.
     */
    title: string;
    /** When it last changed, ISO-8601 UTC. */
    updatedAt: string;
    /** Whether a turn of it runs now, so a page loaded again shows it running, with Stop. */
    running: boolean;
    /**
     * Its mode as the desktop holds it now. The line under the composer that says Full access is on is drawn from this,
     * from `chat.setMode`'s answer and from `mode` events, never from what the page asked for.
     */
    mode: DesktopChatMode;
    /**
     * Present, and true, when its turns run in a folder of its own, `<data>/desktop/chats/<id>/`: removing the
     * conversation moves that folder to `<data>/desktop/chat-full-ended/`, where it is kept seven days and then removed.
     * Absent for a conversation an earlier desktop made, whose turns run in the shared chat folder, and from an earlier
     * desktop.
     */
    ownFolder?: true;
    /**
     * Present, and true, for an agent's conversation the desktop made with its campaign at a click on New GTM agent
     * (`chat.createAgent`): while it is empty, its chat asks Start's question. Absent from an earlier desktop.
     */
    madeAtClick?: true;
}

/** What `chat.createAgent` answers: the agent's conversation, kept, and its campaign as the runtime made it. */
export interface DesktopAgentMade {
    conversation: DesktopConversation;
    campaign: { id: string; name: string };
}

/**
 * A call the desktop refused, answered as a value: `refused` is the desktop's sentence alone, for the page to show as
 * it is. A promise of the seam rejects only for what is no refusal.
 */
export interface DesktopRefusal {
    refused: string;
}

/**
 * Why a card of a Full access turn asks: `host_asked`, where Full access would have run it and the host asked all the
 * same; a card kept from an earlier desktop may carry a shell command's reason it was held for (`command.*`), or any
 * other request's by Ask first's card for it (`request.*`). The two codes that name a tool carry its name, and nothing
 * else of the request comes with any of them.
 */
export type DesktopFullAccessWhy =
    | {
          reason:
              | 'command.expansion'
              | 'command.escape'
              | 'command.glob'
              | 'command.brace'
              | 'command.group'
              | 'command.history'
              | 'command.comment'
              | 'command.tilde'
              | 'command.non_ascii'
              | 'command.control_character'
              | 'command.character'
              | 'command.operator'
              | 'command.background'
              | 'command.assignment'
              | 'command.here_document'
              | 'command.process_substitution'
              | 'command.quote'
              | 'command.array'
              | 'command.stop_parsing'
              | 'command.call_operator'
              | 'command.syntax'
              | 'command.unknown_shell'
              | 'command.command_prompt'
              | 'command.inline_code'
              | 'command.runner'
              | 'command.builtin'
              | 'command.servers'
              | 'command.directory_change'
              | 'command.reply'
              | 'command.guarded_name'
              | 'command.search'
              | 'command.local_jason'
              | 'command.holds_data'
              | 'command.link'
              | 'request.own_tool'
              | 'request.settings'
              | 'request.repository'
              | 'request.marker'
              | 'request.loads'
              | 'request.instructions'
              | 'request.server_list'
              | 'request.local_jason'
              | 'request.search'
              | 'request.windows_name'
              | 'request.tilde_path'
              | 'request.other'
              | 'host_asked';
      }
    | { reason: 'request.no_file_named' | 'request.unknown_tool'; tool: string };

/**
 * One thing the page drew, as the desktop kept it: text only, never markup, drawn by the same code as the live event it
 * stands for. A card keeps the answer it was given: `gone` when it no longer waited, null when it was never answered.
 */
export type DesktopKeptEntry =
    | { kind: 'user'; text: string }
    /**
     * `plan`, when present, marks the last words of a Plan only turn that ended well as its live plan. `at`, when
     * present, is the moment the desktop kept the words, ISO-8601 UTC: a card they hold was asked then. An earlier
     * desktop kept none.
     */
    | { kind: 'text'; text: string; plan?: true; at?: string }
    | { kind: 'step'; text: string; detail?: string }
    /** `why`, on a card of a Full access turn: why Full access asked. */
    | {
          kind: 'permission';
          title: string;
          detail: string;
          answer: 'allow' | 'always' | 'deny' | 'gone' | null;
          why?: DesktopFullAccessWhy;
      }
    | { kind: 'error'; text: string }
    | { kind: 'pick'; campaignIds: string[] }
    /** A line of the Feed, which only the Feed keeps. */
    | DesktopLineEntry
    /** Where the Feed's catch-up read back fewer lines than were written while the window was closed. */
    | { kind: 'gap' };

/** A conversation with what the page drew, oldest first, within 2 MB: `dropped` counts the oldest entries let go. */
export interface DesktopConversationRecord extends DesktopConversation {
    entries: DesktopKeptEntry[];
    dropped: number;
    /** What its last turn was sent with, for the box to show again; null before its first. */
    chosen: DesktopChosen | null;
}

/** One thing a running turn says, in the order the host says it. The chat id it belongs to comes beside it. */
export type DesktopChatEvent =
    /**
     * A step the agent took: `text` is the desktop's own plain words for it ("Ran a jason command", "Read a file"), and
     * `detail` the command, path, query or tool name it acted on, shown beneath them as text.
     */
    | { kind: 'step'; text: string; detail?: string }
    /**
     * A message of the agent's, whole: shown as its own bubble, as text. `at` is the moment the desktop kept it, as the
     * kept entry holds it; an earlier desktop says none.
     */
    | { kind: 'text'; text: string; at?: string }
    /**
     * The agent asks to do something the permission model does not settle on its own: `request` is the id to answer
     * by `chat.answer`, `title` the act in a few words, `detail` the command or path in full, and `remember` what
     * "always, in this chat" would cover, in words to print on its button, or null when it may not be offered. `why`,
     * on a card of a Full access turn only, says why Full access asks.
     */
    | {
          kind: 'permission';
          request: string;
          title: string;
          detail: string;
          remember: string | null;
          why?: DesktopFullAccessWhy;
      }
    /**
     * A request no longer waits: it was answered, it timed out, or the desktop no longer holds it. An answer sent for
     * it after this changes nothing.
     */
    | { kind: 'permission_gone'; request: string }
    /**
     * The set-up chat became the conversation of `campaignId`, named `title`: its turn made exactly that one campaign,
     * or the person picked it (`chat.attach`). Said before the turn's `done`.
     */
    | { kind: 'attached'; campaignId: string; title: string }
    /**
     * The turn starts a fresh session of the host, given a recap of the conversation's earlier messages: the host has
     * not seen this conversation (`host_changed`), or its session could not be resumed (`not_found`).
     */
    | { kind: 'fresh'; reason: 'host_changed' | 'not_found' }
    /**
     * The set-up chat's turn made campaigns the desktop does not hand over by itself: more than one, or while another
     * set-up chat's turn ran. The person picks one of `campaignIds` (`chat.attach`), or none. Said before `done`.
     */
    | { kind: 'pick'; campaignIds: string[] }
    /**
     * The conversation's title changed: a person renamed it (`chat.rename`), or the desktop named a set-up chat by what it
     * is about once its first turn ended well, which may come after that turn's `done`.
     */
    | { kind: 'renamed'; title: string }
    /**
     * The conversation's mode changed: a person chose it (`chat.setMode`), or the desktop put the chat back to Ask first,
     * because its turn ran on Codex, on a Claude Code too old for Full access, or showed a tool the desktop's check never
     * saw.
     */
    | { kind: 'mode'; mode: DesktopChatMode }
    /**
     * The Feed took a line: at its end, or, when `folded`, in place of its last line, which was of the same kind and
     * campaign. A line never starts a turn.
     */
    | { kind: 'line'; line: DesktopLineEntry; folded: boolean }
    /** The Feed's catch-up read back fewer lines than were written while the window was closed; newer ones follow. */
    | { kind: 'gap' }
    /**
     * A sentence the desktop says once, in its own words: a campaign's or project's folder left out of the chat because its
     * `.claude` holds skills, subagents or commands, or, with `folder`, the name of the folder a Full access grant worked in,
     * kept for seven days after Full access ended, which `chat.openFolder` opens. A notice is not kept with the
     * conversation.
     */
    | { kind: 'notice'; text: string; folder?: string }
    /**
     * The turn is over: `error` is null when it ended well, else the host's own words for why it did not. `plan` is
     * present, and true, when a turn in Plan only ended well with its words last, in a chat still in Plan only and not
     * the Feed: those words, the last `text` event, are its plan, which the page offers as a card. Every earlier plan is
     * no card any more once a turn has ended.
     */
    | { kind: 'done'; error: string | null; plan?: true };

/** What a turn runs in, by the mode a chat's record keeps, where that is another mode, and the desktop's sentence why. */
export type DesktopTurnSteps = Partial<Record<DesktopChatMode, { mode: DesktopChatMode; why: string }>>;

/** An agent host or a key provider the chat's dropdown lists, found on this machine or not. */
export interface DesktopHost {
    /**
     * What `chat.send`'s `host` names, and `setProviderKey`'s `providerId` for a key provider. A program's id is the
     * command that runs it, such as `claude`.
     */
    id: string;
    label: string;
    /** `program`: a program on this machine, such as Claude Code; `provider`: a key that runs through Claude Code. */
    kind: 'program' | 'provider';
    /** For a program, whether it was found; for a provider, whether its key is set. */
    found: boolean;
    /** The program's version as it reports it; null for a provider or a program not found. */
    version: string | null;
    /** Whether the chat runs on it. A host that does not is listed as running campaign work, not the chat. */
    drivesChat: boolean;
    /** The `programId` for `setup.installProgram` when the program is not found and npm is there to install it. */
    install: string | null;
    /**
     * When the Claude Code the host runs on is older than the oldest version the chat runs on, or its version could not
     * be read, the desktop's sentence that says so and how to update it; null otherwise. The chat lists such a host and
     * runs no turn on it, and the desktop refuses a turn sent to it whatever the page asked.
     */
    belowFloor: string | null;
    /**
     * Why Full access cannot be chosen for a chat on it, in the desktop's words: "Full access runs on Claude Code only."
     * on Codex, or the version Claude Code needs for it; null where it can be. The menu shows the item disabled with this.
     */
    fullAccess: string | null;
    /**
     * Why Auto-edit cannot be chosen for a chat on it, in the desktop's words, on Codex; null where it can be. The menu
     * shows the item disabled with this.
     */
    autoEdit: string | null;
    /**
     * What a turn on this host runs in, by the mode a chat's record keeps, where that is another mode, with the desktop's
     * sentence why: sent from the desktop's own window (`window`) and from a browser tab (`tab`, unreachable since 0.49.3);
     * a mode not named runs as itself. The desktop decides it as it decides the turn, so the page draws the mode the next
     * turn runs in, and why, and works none of it out (`drawnMode`). A host an earlier desktop listed hands none, and is
     * read as handing nothing.
     */
    runs: { window: DesktopTurnSteps; tab: DesktopTurnSteps };
    /**
     * The models the chat's box offers on it: Claude Code's aliases, the models Codex offered when last asked (kept by
     * the desktop and asked again at most once a day), or a key provider's own; empty for a host that offers none here.
     */
    models: DesktopModel[];
    /** Whether the box also takes a model's full name the person types, with no effort: Claude Code and Anthropic's key. */
    typedModel: boolean;
    /**
     * Where the host's models are asked of it (Codex) and no list was ever read, the desktop's one line saying so, and
     * that the turn uses the host's own default model; null otherwise. The box then offers the host's default alone.
     */
    modelsUnread: string | null;
    /**
     * The names of the person's own MCP servers, on Claude Code and Codex found on this computer: Claude Code's user
     * servers and the servers of Codex's config.toml, in the file's order, each cut at forty characters by the desktop.
     * Names and nothing else; empty for any other host, for a host not found, and where the file is not there or could not
     * be read. A name is the person's own text: the Connect page draws it as text and nothing else reads it.
     */
    ownServers: string[];
    /**
     * The name of the execution profile the agents' roles run on by default, where the default profile the runtime answers
     * in force is an enabled profile on this program and the chat can use the program: it drives the chat, is found here
     * and is at its version floor. Null otherwise, and for every key provider. The Connect row says it in one line.
     */
    runsRoles: string | null;
}

/** A sender of a Reply account, a mailbox or a LinkedIn account, as the Reply CLI lists it. */
export interface DesktopReplySender {
    id: string;
    channel: string;
    name: string;
    address: string;
    /**
     * The state Reply reports for the sender, as Reply wrote it (email: `connected`, `disconnected`, `unknown`;
     * LinkedIn: `enabled`, `disabled`, `cookieInvalid`, `dailyLimitReached`; or another word); empty when it reported none.
     */
    status: string;
}

/** A channel Reply lists senders for. */
export type DesktopReplyChannel = 'email' | 'linkedin';

/**
 * A fact of `DesktopReply` the desktop asked and could not read: the Reply CLI's version, the account's sign-in (or, with no
 * account to read, that none was read), and whether Jason's Reply plugin is valid and the global default.
 */
export type DesktopReplyFact = 'version' | 'auth' | 'route';

/**
 * The Reply connection as one card draws it: the Reply CLI, and of the accounts the default one, or the profile `default`'s
 * where no Reply account is the default (`DesktopSetup.accounts` holds them all). A page of an earlier version reads it,
 * and so does this page's chat until the chat's own part reads the accounts.
 */
export interface DesktopReply {
    /** Whether the Reply CLI was found, its version, and the `programId` that installs it when it was not. */
    cli: { found: boolean; version: string | null; install: string | null };
    signedIn: boolean;
    /** The address that account is signed in as; null when it is not. */
    user: string | null;
    /** Whether Jason's Reply plugin is valid and the global default route names that very account. */
    wired: boolean;
    accounts: DesktopReplySender[];
    /** The channels the Reply CLI says are not in this account's plan or role. */
    absent: DesktopReplyChannel[];
    /** The channels whose list could not be read, for any other reason. The other channel's rows stay in both cases. */
    unread: DesktopReplyChannel[];
    /**
     * The links made and not used yet (`reply account pending`), read for each channel that was listed; empty for a
     * channel whose read failed. Never with a link, which the Reply CLI does not print.
     */
    pending: DesktopReplyPending[];
    /**
     * The channels that were listed and whose links made and not used yet could not be read; the channel's accounts stay.
     * A channel the Reply CLI says has none is not named.
     */
    pendingUnread: DesktopReplyChannel[];
    /**
     * What the desktop asked and could not read, as closed words: the Reply CLI's version (`belowMinimum` is then still
     * set, so a page that reads no such word offers no act), the account's sign-in (`signedIn` is then false), said too
     * where no account could be read, and whether Jason's Reply plugin is valid and the global default (`wired` is then
     * false).
     */
    notRead: DesktopReplyFact[];
    /**
     * Where the Reply CLI is older than the one the account acts and Jason's Reply plugin need, the desktop's sentence
     * naming the update; the card then offers no act. Null otherwise.
     */
    belowMinimum: string | null;
    /**
     * What came of the update of the Reply CLI the desktop made at its start, as the desktop's one sentence: text only, for
     * that run of the application alone. Null where it made none; absent from a desktop of an earlier version.
     */
    startUpdate?: string | null;
    /**
     * Where the desktop's check of the Reply CLI at its start stands: `pending` until it has ended, `ended` once its
     * update was made, whatever came of it, once the desktop decided to make none, or once it waits no longer for the
     * machine set-up, the update still to come. The desktop says when it ends (`onChanged`). Absent from a desktop of an
     * earlier version.
     */
    startCheck?: 'pending' | 'ended';
}

/**
 * How a member of the seam names an account: its type, the provider, and its name, the Reply CLI profile's exactly,
 * `default` included. An account has no team of its own: the team is its profile's, in the Reply CLI. The desktop takes it
 * only as one its last read listed.
 */
export interface DesktopAccountRef {
    type: 'reply';
    name: string;
}

/** A Reply team an account's sign-in can act in: its id, digits only, and its name as Reply gives it, cut to 100 characters. */
export interface DesktopReplyTeam {
    id: string;
    name: string;
}

/** The Reply organization a team belongs to: its id, digits only, and its name as Reply gives it, cut to 100 characters. */
export interface DesktopReplyOrg {
    id: string;
    name: string;
}

/**
 * A team an account is bound to: its id, digits only, and its name as Reply gives it, empty where Reply gives it none, null
 * where it was not read. The page names a team only by a name.
 */
export interface DesktopBoundTeam {
    id: string;
    name: string | null;
    /**
     * The organization the team belongs to, as Reply named it after a sign-in: null for a team outside one; absent where
     * Reply has not said it, and from a desktop of an earlier version. The page names it after the team, in brackets, by
     * its name alone.
     */
    org?: DesktopReplyOrg | null;
}

/** A sign-in as the desktop's note of an account keeps it: the login, and the team it was bound to. */
export interface DesktopReplySignIn {
    user: string;
    team: DesktopBoundTeam;
}

/**
 * How the desktop found an account's sign-in changed from its note, until `setup.keepChange` or a sign-out: signed in as
 * another login (`login`); the same login, no longer in the noted team (`left`); the same login, bound to another of its
 * teams (`team`); or signed in as a login that could not be read, in its pin nor, asked, in one of its own teams
 * (`unknown`), which `setup.keepChange` refuses to keep until a read names it.
 */
export type DesktopAccountChange = 'login' | 'left' | 'team' | 'unknown';

/** What of the accounts as a whole the desktop asked and could not read: the Reply CLI's profiles, or the routes. */
export type DesktopAccountsFact = 'profiles' | 'routes';

/**
 * A global route to Jason's Reply plugin other than the default, as the mark of the account it names: the kind of work it
 * routes, by Jason's operation, and the channel where it is one channel's route of that operation.
 */
export type DesktopDefaultFor =
    { kind: 'operation'; operation: string } | { kind: 'channel'; operation: string; channel: string };

/** One Reply account: one profile of the Reply CLI, read under its own name alone, as Jason's work acts as it. */
export interface DesktopAccount extends DesktopAccountRef {
    /** Whether the global default route names this account: campaigns with no route of their own send through it. */
    default: boolean;
    /**
     * Every other global route to Jason's Reply plugin that names it, each a mark of its card; a route that names no profile
     * names the Reply CLI's current one.
     */
    defaultFor: DesktopDefaultFor[];
    /** Whether the Reply CLI holds the profile; false for one only a route names, of which nothing was asked. */
    held: boolean;
    /**
     * Whether a route to Jason's Reply plugin that names no profile follows it, it being the Reply CLI's current profile,
     * or might, the routes not read: it is not removed then (`setup.removeAccount`), since that route would move to another
     * Reply account.
     */
    followed: boolean;
    signedIn: boolean;
    /**
     * The address its sign-in's user goes by, Reply's where Reply names the user otherwise than the Reply CLI stored it;
     * null when it is not signed in, or its user is not known.
     */
    user: string | null;
    /**
     * The team it is bound to: its profile's pin in the Reply CLI, or for a key the key's own team, whatever is pinned; by
     * its id and the name Reply gives it or the desktop's note keeps. Null while it is not signed in, or signed in and bound
     * to none.
     */
    team: DesktopBoundTeam | null;
    /** Its senders, its mailboxes and LinkedIn accounts, as the Reply CLI lists them; empty unless it is signed in. */
    senders: DesktopReplySender[];
    /** As `DesktopReply`'s, of this account. */
    absent: DesktopReplyChannel[];
    unread: DesktopReplyChannel[];
    pending: DesktopReplyPending[];
    pendingUnread: DesktopReplyChannel[];
    /**
     * `auth` where its sign-in could not be read: `signedIn` is then false, and nothing is listed; `teams` where the teams
     * of its sign-in could not be read, its other reads standing; `login` where the Reply CLI could not say who a sign-in it
     * does not name is, once it was bound, `user` being null.
     */
    notRead: ('auth' | 'teams' | 'login')[];
    /**
     * The teams its sign-in can act in, where it can act in more than one and is bound to none of them: the choice the card
     * offers (`setup.chooseTeam`). Absent otherwise; its channels are in `unread` then.
     */
    teams?: DesktopReplyTeam[];
    /**
     * Among `teams`, the one its profile still pins where its team is picked afresh after `setup.keepChange`: campaigns whose
     * route names no team still send in it until one is chosen. Absent otherwise, and from a desktop of an earlier version.
     */
    pinned?: DesktopReplyTeam;
    /**
     * Who it was last seen signed in as, and in which team, as the desktop's note keeps it; null where nothing is noted.
     */
    lastSignIn: DesktopReplySignIn | null;
    /**
     * How the last read found its sign-in changed from what the note says; null where it did not. Until it is answered the
     * desktop takes no act on its senders, no connect and no choice of a team; for `login`, `left` and `unknown` it is bound to
     * no team and lists nothing, and for `team` it is bound to that team and lists as it now is.
     */
    change: DesktopAccountChange | null;
    /**
     * The API address its Reply CLI profile points at, where that is not Reply's production: the card marks it, with the
     * address in its hint. Absent on production, where it could not be read, and from a desktop of an earlier version.
     */
    nonProductionApi?: string;
    /**
     * Whether Change team is offered (`setup.changeTeam`): a browser's sign-in, bound to a team, its change answered and its
     * login named, whose login is in more than one team as the desktop last read them in this run. Absent where it is not,
     * and from a desktop of an earlier version.
     */
    changesTeam?: boolean;
}

/**
 * A team of a Reply account's login, as Change team offers it: its id, its name as Reply's list of the login's teams gives
 * it, empty where it gives none, the organization Reply names when asked in that team, null for a team outside one or
 * where Reply's answer names none, and absent where that answer could not be read, and whether the account is in it now.
 */
export interface DesktopLoginTeam {
    id: string;
    name: string;
    org?: DesktopReplyOrg | null;
    current: boolean;
}

/** Change team's read of a login's teams. */
export interface DesktopLoginTeams {
    teams: DesktopLoginTeam[];
}

/**
 * The Reply accounts, read at each status and kept nowhere: none without a Reply CLI at the minimum; else every profile the
 * Reply CLI holds and every profile a route to Jason's Reply plugin names, the default first, then the CLI's own order,
 * then the profiles only a route names.
 */
export interface DesktopAccounts {
    accounts: DesktopAccount[];
    /** What could not be read: no account where the profiles were not, none marked default where the routes were not. */
    notRead: DesktopAccountsFact[];
    /** Whether the routes were read and no global default is set at all, whatever its plugin. */
    noDefault: boolean;
}

/** A link made for connecting or reconnecting an account, and not used yet. */
export interface DesktopReplyPending {
    channel: DesktopReplyChannel;
    id: string;
    /** The name the link was made under; empty where Reply gave none. */
    name: string;
    kind: 'connect' | 'reconnect' | null;
    /** When it stops working, an ISO-8601 moment as Reply wrote it; null where Reply gave none. */
    expiresAt: string | null;
    expired: boolean;
}

/**
 * A link the Reply CLI made, opened in the person's browser by the desktop's main process. The page learns that it was
 * opened, when it stops working and its pending entry, where the CLI said; never the link, which is the person's secret.
 */
export interface DesktopReplyOpened {
    opened: true;
    channel: DesktopReplyChannel;
    kind: 'connect' | 'reconnect';
    linkKind: 'connection_link';
    expiresAt: string | null;
    pendingId: number | null;
}

/**
 * An act on a Reply account that ended without its effect: the desktop's sentence; the Reply CLI's code where it gave
 * one, which an unknown code carries in the sentence too; what the card may offer next (a forced delete after
 * `linkedin.account_in_use`, Reconnect after `linkedin.invalid_cookie`); and whether the card reads the list again to
 * show where things stand.
 */
export interface DesktopReplyRefusal {
    refused: string;
    code: string | null;
    offer: 'force' | 'reconnect' | null;
    reread: boolean;
}

/**
 * A link the Reply CLI made that expires and connects one mailbox or LinkedIn account, written to the clipboard by the
 * desktop's main process for the person to hand on to whoever owns it. The page learns that it was copied, when it stops
 * working and its pending entry; never the link.
 */
export interface DesktopReplyCopied {
    copied: true;
    channel: DesktopReplyChannel;
    kind: 'connect' | 'reconnect';
    linkKind: 'connection_link';
    expiresAt: string | null;
    pendingId: number | null;
}

/**
 * An act on a Reply account that the CLI did. `warning` is the desktop's one sentence where the act's end needs one, said
 * on the card under its Done: a Sign out that Reply's sign-in server did not confirm. Absent from a desktop of an earlier
 * version.
 */
export interface DesktopReplyDone {
    done: true;
    warning?: string;
}

/**
 * A plugin the release carries that the desktop can configure: the three notification channels (slack, telegram, ntfy)
 * and the journal forwarder. The desktop knows these four from a table of its own and reads no manifest.
 */
export interface DesktopPlugin {
    id: string;
    label: string;
    description: string;
    /**
     * The one value `configurePlugin`'s `target` sets, by the key the plugin reads it under: slack `channel`, telegram
     * `chat` and ntfy `topic` in its notification binding, the forwarder's `url` in its configuration. `label` names
     * the field.
     */
    target: { key: 'channel' | 'chat' | 'topic' | 'url'; label: string };
    /** What the token is called on the plugin's side, for the field's label; null where the desktop sets no token. */
    tokenLabel: string | null;
    /** The label of the server field for the one plugin that takes a server of its own (ntfy); null for the others. */
    serverLabel: string | null;
    /** A sentence for under the fields: what the desktop does not set for this plugin, and where that is set instead. */
    note: string | null;
    /** Whether the settings file holds the desktop's keys for this plugin. Neither the token nor the target comes back. */
    configured: boolean;
    /**
     * What the runtime answered for the plugin when it last read its plugins: whether its package and configuration
     * are valid, and how many grants it holds. Null while the runtime is not running or does not list the plugin.
     */
    runtime: { valid: boolean; grants: number } | null;
    /** Whether the plugin's notification binding is in the settings file; null for the forwarder, which has none. */
    binding: boolean | null;
}

/**
 * A refusal as the jason CLI prints it on standard output, the Runtime API's own envelope: a code to branch on, a sentence
 * to show, and the field problems where there are some.
 */
export interface DesktopCliRefusal {
    error: DesktopCliError;
}

export interface DesktopCliError {
    code: string;
    message: string;
    retryable: boolean;
    details?: { field: string; code: string; message: string }[];
}

/** Whether the runtime loaded what a package verb left: it did, it kept the plugins it had, or none answered. */
export type DesktopPluginLoad = 'activated' | 'rejected' | 'at_next_start';

/**
 * What `jason plugin install <id>` printed. After a reload that answered, the plugin as the runtime answered it (its
 * status, problems and capabilities, as `plugin.list` gives them) and the settings file a grant is written to; with no
 * runtime answering, none of them. `error` is the runtime's refusal of the reload, where it refused.
 */
export interface DesktopPluginInstalled {
    id: string;
    version: string;
    directory: string;
    digest: string;
    files: number;
    placed: 'new' | 'replaced' | 'already_in_place';
    load: DesktopPluginLoad;
    error?: DesktopCliError;
    status?: 'valid' | 'unavailable';
    problems?: { code: string; path: string; message: string }[];
    capabilities?: Record<string, unknown>;
    settings_file?: string;
}

/** What `jason plugin update [<id>]` printed: each package it looked at, and the reload where one was replaced. */
export interface DesktopPluginsUpdated {
    release: string;
    plugins: {
        id: string;
        installed: string | null;
        published: string;
        state: 'updated' | 'current' | 'left' | 'failed';
        reason: string | null;
    }[];
    load?: DesktopPluginLoad;
    error?: DesktopCliError;
}

/**
 * What `jason plugin remove <id>` printed. `settings_kept` names, by key and never by value, what the settings file
 * still holds for the id; `routes` and `refused_packages` what kept a refused reload from going without it; `left_at`
 * where the package is when it is neither deleted nor back in its place.
 */
export interface DesktopPluginRemoved {
    id: string;
    directory: string;
    removed: boolean;
    load: DesktopPluginLoad;
    error?: DesktopCliError;
    routes?: string[];
    settings_kept?: string[];
    settings_file?: string;
    refused_packages?: string[];
    left_at?: string;
}

/** A catalog entry's state: `ready` has a package; `coming_soon` is planned and not installable. */
export type DesktopCatalogState = 'ready' | 'coming_soon' | 'not_installable';

/** What `jason plugin search` printed with no words: every entry of the plugin store's catalog, brief. */
export interface DesktopPluginCatalog {
    catalog: string;
    generated_at: string | null;
    plugins: { id: string; name: string; state: DesktopCatalogState; kind: string; tags: string[] }[];
    /** How many entries of the file were no entry this Jason reads, and were left out. */
    skipped: number;
}

/**
 * What `jason plugin info <id>` printed: one entry of the catalog. On an entry that is not ready a package's fields
 * (version, digest, licence, stars) are null; `install_command` is set only for a ready entry of Jason's own.
 */
export interface DesktopPluginInfo {
    catalog: string;
    id: string;
    name: string;
    description: string;
    state: DesktopCatalogState;
    kind: string;
    author: string | null;
    source_type: string | null;
    category: string | null;
    tags: string[];
    version: string | null;
    digest: string | null;
    license: string | null;
    stars: number | null;
    repo: string | null;
    path: string | null;
    url: string | null;
    operations: string[];
    capabilities: {
        http: string[];
        http_any_granted_host: boolean;
        exec: string[];
        env: string[];
        api: string[];
        files: boolean;
        subscriptions: string[];
    } | null;
    install_command: string | null;
}

/** `setup.status()`: what the Connect cards show. */
export interface DesktopSetup {
    /** The agent hosts and key providers, found or not. */
    hosts: DesktopHost[];
    reply: DesktopReply;
    /** The Reply accounts, one per profile; absent from a desktop of an earlier version. */
    accounts?: DesktopAccounts;
    /** The version of the runtime the desktop drives; null while it is not running. */
    runtimeVersion: string | null;
    /** The version of the release the desktop carries. */
    bundleVersion: string;
    /**
     * When the runtime's version is not the bundle's, the desktop's sentence saying so, which names `jason update` as
     * the way to bring them together; null otherwise.
     */
    versionsDiffer: string | null;
    /** The plugins the release carries that the desktop can configure. */
    plugins: DesktopPlugin[];
    /**
     * Why the settings file could not be read, in the words of the desktop's parse or of the runtime's reload
     * (`settings_file_unreadable`); null when it could. While it cannot, no plugin is configured from here: the person
     * edits the file by hand and presses Reload.
     */
    settingsRefused: string | null;
}

/**
 * A place "Open in" can open the folder in, by the name the desktop knows it by: Claude Code or Codex as a new session in a
 * terminal, a plain terminal, an editor, the file manager, or Copy path. The page sends one of these names and never a
 * path.
 */
export type DesktopOpenInPlace =
    'claude' | 'codex' | 'terminal' | 'vscode' | 'cursor' | 'antigravity' | 'windsurf' | 'zed' | 'files' | 'copy';

/**
 * What the split button is drawn from: the places this computer has, in the order to show them, the one the button's main
 * part opens (the place used last, else Claude Code), and the folder's name, never its path.
 */
export interface DesktopOpenInAnswer {
    /**
     * A product's name (VS Code, Finder, Claude Code) is the label; a generic place (Terminal, Copy path) has an empty one and
     * the page's own word. `icon` is the application's own icon where the desktop could read it; absent, the page's glyph.
     */
    places: { id: DesktopOpenInPlace; label: string; icon?: DesktopOpenInIcon }[];
    default: DesktopOpenInPlace;
    folder: string;
    /** Present only when the chat the page named may be continued in a terminal. */
    continue?: DesktopOpenInContinue;
    /**
     * Present only in the person's own installation, never in the demo: the entry "Change Jason itself", which
     * `openIn.changeJason` opens. It names no host: one is chosen when the entry is chosen, the person's preference,
     * else the program In use, else Claude Code.
     */
    changeJason?: true;
    /**
     * Which `jason` the PATH an editor is started with finds by name: this window's, another, or none, with the way out the
     * desktop's Jason menu offers. Absent where the desktop cannot tell, or offers no PATH command: in the demo, say.
     */
    jason?: DesktopOpenInJason;
}

/**
 * An application's own icon, as the desktop read it from the application it found: pixels only, never a path or a file, so
 * the page paints them on a canvas and its content policy needs no image source. `rgba` is base64 of `width` x `height`
 * pixels, four bytes each, red, green, blue and alpha, not premultiplied.
 */
export interface DesktopOpenInIcon {
    width: number;
    height: number;
    rgba: string;
}

/**
 * Which `jason` the PATH finds by name, and the way out the Jason menu's Command Line really offers: `put` places `jason`,
 * `name` places this window's Jason as `jason-desktop` (the other keeps `jason`), `point` points a command of the desktop's
 * back at this window's Jason, each by `act`, the code of the menu's act that does it, whose words are the page's
 * (`openIn.act.*`, the menu's label letter for letter); `type` says `jason-desktop` already finds this window's Jason. No
 * way where the desktop offers none that would help. No sentence comes from the desktop.
 */
export type DesktopOpenInJason =
    | { found: 'this' }
    | { found: 'none'; way?: 'put'; act?: 'put_jason' }
    | {
          found: 'other';
          way?: 'name' | 'point' | 'type';
          act?: 'put_jason_desktop' | 'point_jason' | 'point_jason_desktop';
      };

/**
 * The entry that continues the chat in front in a terminal: the host whose own conversation it continues, by its product's
 * name, and whether a turn of the chat runs now, while which the entry is drawn disabled. The session's id never reaches
 * the page.
 */
export interface DesktopOpenInContinue {
    host: 'claude' | 'codex';
    label: string;
    running: boolean;
}

export interface JasonDesktop {
    /** The operating system, as Node names it. */
    platform: 'darwin' | 'win32' | 'linux';
    /** Calls `handler` with each command; the function it returns stops that. */
    onCommand(handler: (command: DesktopCommand) => void): () => void;
    theme: {
        /** The theme the desktop keeps, or null when the person never told it one; the page reads it before its first paint. */
        get(): Promise<'system' | 'light' | 'dark' | null>;
        /**
         * Tells the desktop the theme the person chose, `system`, `light` or `dark`, which it keeps and shows in its own
         * window and starting page. The page calls it as it starts and whenever the choice changes.
         */
        set(choice: 'system' | 'light' | 'dark'): Promise<void>;
    };
    updates: {
        /**
         * The key of the desktop's update item as a person reads it ("Ctrl+Shift+D", "Cmd+Shift+D" on a Mac), where the
         * item can act; null where it says "Updates Come to an Installed Build" or "Updates Come Through the Package", where
         * the key does nothing. The page names the key only when this says one; a desktop before it names none.
         */
        key(): Promise<string | null>;
        /**
         * The desktop's version and its update item as its menu shows it now: the same label, enabled when the menu's
         * is. `item` is null where the menu shows no update item.
         */
        item(): Promise<DesktopUpdateItem>;
        /**
         * Presses the update item as a click in the menu does: the same act, the same boxes and refusals of the
         * desktop's own. `label` is the label the page drew; the desktop presses only while its item is enabled and says
         * that very label, and otherwise does nothing, so a click lands only on the step the person saw. The page learns
         * what came of it through `onChanged`. With `ask`, a press at the downloaded step first asks the desktop's own
         * question (the one its key asks) and installs only on "Restart and Install"; at any other step it asks nothing.
         */
        press(label: string, options?: { ask?: boolean }): Promise<void>;
        /** Calls `handler` whenever what `item()` answers may have changed; the function it returns stops that. */
        onChanged(handler: () => void): () => void;
    };
    dailyTrends: {
        /** Whether the desktop keeps the Dashboard's daily trends as shown (true) or hidden (false), or null when the person never chose; the page reads null as shown. */
        get(): Promise<boolean | null>;
        /** Tells the desktop the person's choice, which it keeps. The page calls it whenever the switch is flipped. */
        set(on: boolean): Promise<void>;
    };
    mode: {
        /**
         * Which installation this run of the desktop is on: `live`, the person's own, or `demo`, the second installation
         * of sample data beside it, as the record in the person's installation said when the desktop started. The page
         * reads it once as it loads. `unopened` is the desktop's sentence when the record said Demo and the demo's
         * directory could not be made or used, so this run is on the person's own installation and the record says Live
         * again; null otherwise. `preparing` is true while the demo's sample is still being made behind the page, which
         * `onPreparing` then says false of once it is ready.
         */
        get(): Promise<{ mode: 'live' | 'demo'; unopened: string | null; preparing: boolean }>;
        /**
         * Writes the mode to the record in the person's installation and then starts the desktop again, which runs on
         * the installation it names: null once written and the new start asked for; the desktop's refusal, with nothing
         * started, when the record could not be written. Any other word is rejected.
         */
        set(mode: 'live' | 'demo'): Promise<DesktopRefusal | null>;
        /**
         * Whether the demo's sample is being made, said by the desktop when that changes. A desktop since 0.45 makes no
         * sample: it answers `preparing: false` and never sends the event. Answers the way to stop listening.
         */
        onPreparing(handler: (preparing: boolean) => void): () => void;
    };
    openIn: {
        /**
         * The places this computer can open a folder in, for the folder of the campaign `campaignId` names (its recorded
         * folder) or, with none, the harness root; the desktop's refusal, with a sentence, when that folder is not recorded
         * or not on this computer. In the demo the folders are the demo installation's. With `chatId`, the chat in front,
         * the answer also carries the entry that continues it in a terminal, where that chat may be continued.
         */
        targets(campaignId?: string, chatId?: string): Promise<DesktopOpenInAnswer | DesktopRefusal>;
        /**
         * Opens that folder in the place `target` names, which the desktop holds against its own list; `campaignId` is the
         * campaign of the chat that is open, or absent. The page never sends a path. Null once opened (or copied); a refusal
         * for a place not on this computer, a campaign whose folder is not there, or a program that could not be started. The
         * place is kept as the next default, Copy path excepted, unless `options` says `keep: false`: an agent's Open folder,
         * which leaves the window's Open in where it was.
         */
        open(
            target: DesktopOpenInPlace,
            campaignId?: string,
            options?: { keep?: boolean },
        ): Promise<DesktopRefusal | null>;
        /**
         * Continues the chat `chatId` names in a new terminal, with the host's own conversation: the desktop reads the host
         * and the session from its own record of the chat and opens the terminal in the folder the chat's turns run in. The
         * page sends the chat's id alone. Null once the terminal was opened; a refusal for a chat that may not be continued,
         * one whose turn runs, or the command line's own sentence when it refused. Never the next default.
         */
        continueChat(chatId: string): Promise<DesktopRefusal | null>;
        /**
         * Opens the person's own AI on Jason itself, "Change Jason itself", in a new terminal: the desktop runs
         * `jason session open --setup` for the host the person's preference names, else the program In use, else Claude
         * Code, and else the host the desktop finds. The page sends nothing. Null once the terminal was opened; a refusal in the demo, with no host to open, or in the command line's
         * own sentence. Never the next default.
         */
        changeJason(): Promise<DesktopRefusal | null>;
    };
    pairing: {
        /**
         * Tells the desktop the id of the UI token the page holds now, once it has paired: never the token, which the
         * desktop refuses. The desktop then revokes the one the window held before, so the window keeps one pairing.
         */
        paired(tokenId: string): Promise<void>;
    };
    chat: {
        /**
         * Starts a turn of the conversation `chatId`, an id `chat.create` or `chat.list` gave; null once started, or a
         * refusal for a conversation the desktop does not keep. Every other end of a turn, a refused one included, is a
         * `done` event.
         */
        send(chatId: string, text: string, options: DesktopChatOptions): Promise<DesktopRefusal | null>;
        /** Stops the chat's running turn; a `done` event follows. Nothing running is nothing to stop. */
        stop(chatId: string): Promise<void>;
        /**
         * Answers a `permission` event once: `allow` lets the act happen, and `always` with it allows the same act for
         * the rest of this chat, held in memory only and never into the next. A second answer is refused, and an
         * answer to a request no longer held changes nothing; either way a `permission_gone` event says so.
         */
        answer(chatId: string, requestId: string, decision: { allow: boolean; always: boolean }): Promise<void>;
        /** Calls `handler` with every event of every chat; the function it returns stops that. */
        onEvent(handler: (chatId: string, event: DesktopChatEvent) => void): () => void;
        /**
         * The conversations the desktop keeps, the one changed last first; one never sent to is not kept, but for an
         * agent's made at a click on New GTM agent, kept from the click.
         */
        list(): Promise<DesktopConversation[]>;
        /** One conversation with what the page drew; an id the desktop does not keep is refused. */
        open(chatId: string): Promise<DesktopConversationRecord | DesktopRefusal>;
        /**
         * A conversation to start in: with a campaign, that campaign's own conversation, found or made with its name;
         * without one, a new chat about no campaign: with `begun` the word `start`, one begun from Start's box, which its
         * header says is where a campaign is set up; without it, the Chats plus's plain chat about no agent. A
         * conversation newly made is in Full access, its `mode` saying so in this answer.
         */
        create(campaignId?: string, begun?: 'start'): Promise<DesktopConversation | DesktopRefusal>;
        /**
         * New GTM agent's click: the desktop makes a campaign in the default project, "New agent N" after the highest
         * number such a name carries, archived agents included, under the key `clickId` gives it, and its conversation,
         * kept from now. `clickId` is the page's `crypto.randomUUID()` for that click: the same id again asks the same
         * create, by the same name, so a retry never makes a second agent. Clicks are made one after another. Refused, in
         * the desktop's words, while the runtime is away or when the create made nothing; nothing is made then. A desktop
         * before 0.49.4 has no such member.
         */
        createAgent(clickId: string): Promise<DesktopAgentMade | DesktopRefusal>;
        /** Removes a conversation and its record: null once done. Refused while its turn runs. */
        remove(chatId: string): Promise<DesktopRefusal | null>;
        /**
         * "Start fresh": the hosts' sessions are dropped, and the entries, the campaign and the mode kept; null once done.
         * Refused while its turn runs.
         */
        restart(chatId: string): Promise<DesktopRefusal | null>;
        /**
         * Makes a set-up chat the conversation of a campaign its last `pick` named; its `attached` event comes before
         * this answers. Refused while its turn runs, for a conversation already about a campaign, for a campaign that has
         * a conversation, and for one the pick did not name.
         */
        attach(chatId: string, campaignId: string): Promise<DesktopConversation | DesktopRefusal>;
        /**
         * Renames a conversation, a set-up chat's or a campaign's, to a person's name: one line, with nothing unseen,
         * within sixty characters. Nothing replaces that name afterwards, and the campaign's own name is not changed. Its
         * `renamed` event comes before this answers. Refused for a conversation never sent to, and for a name with
         * nothing that shows.
         */
        rename(chatId: string, title: string): Promise<DesktopConversation | DesktopRefusal>;
        /**
         * Chooses a conversation's mode, on `host`, the `DesktopHost.id` the next turn runs on, and keeps it on the
         * conversation's record. `full_access` is given with no confirmation, and refused where it cannot apply (Codex, a
         * host that does not drive the chat, a Claude Code too old for it), in the desktop's words. A change to a narrower
         * mode stops a turn that runs in a wider one. A `mode` event comes before this answers whenever the mode changed.
         * Refused for a conversation the desktop does not keep.
         */
        setMode(chatId: string, mode: DesktopChatMode, host: string): Promise<DesktopConversation | DesktopRefusal>;
        /**
         * The Open folder button of a `notice` that carries a `folder`: shows that ended Full access folder in the system's
         * file manager. Only a folder of that name the desktop keeps is opened; anything else is refused.
         */
        openFolder(name: string): Promise<DesktopRefusal | null>;
        /**
         * The Feed, made on the first ask, with the journal lines the page hands it: each line of a kind the Feed takes,
         * about a campaign, with every id in its shape, and not taken before, goes at its end and is said as a `line`
         * event; any other is left out. No turn starts. An ask with `catchUp`, which the page makes at each load and when
         * its stream started afresh, also reads back the lines written since a few seconds before the Feed's newest. At
         * most 200 lines a call; more is refused.
         */
        feed(lines: DesktopFeedLine[], options?: { catchUp: true }): Promise<DesktopConversation | DesktopRefusal>;
        /**
         * A card the AI asked for in the chat did not draw: the desktop writes one line of its log, `chat_card_refused`,
         * with the card's kind (one of the six, or `unknown`) and why (`kind_unknown`, `too_long`, `malformed` or
         * `schema`), and nothing of what the block held; a value outside those lists writes nothing.
         */
        cardRefused(chatId: string, kind: string, failure: string): Promise<null | DesktopRefusal>;
        /**
         * Where a file dropped on the message box is on this computer, read by the desktop's preload from the file itself
         * (Electron's `webUtils.getPathForFile`), so the box can put the path in as a terminal does: answered at once,
         * with no call to the desktop's main process. Empty for a file that is not on this computer, and for one a page
         * made.
         */
        pathOf(file: File): string;
    };
    links: {
        /**
         * The link the desktop holds for the page, a cold start's or one that came while no page took links; null when
         * none waits. From this call on, while this page is loaded, links come by `onOpen`.
         */
        take(): Promise<DesktopLink | null>;
        /** Calls `handler` with each link that comes while this page is loaded; the function it returns stops that. */
        onOpen(handler: (link: DesktopLink) => void): () => void;
    };
    setup: {
        status(): Promise<DesktopSetup>;
        /**
         * Signs a Reply account in through the browser: the one `account` names, the default where it names none (or the
         * profile `default` where no Reply account is the default), its profile made in the Reply CLI first where only a
         * route names it. Then Jason's Reply plugin is placed and granted, and where no global default is set at all, that
         * account becomes the default.
         */
        connectReply(account?: DesktopAccountRef): Promise<void>;
        /** The same with a Reply API key the person pasted, for an account the browser sign-in does not reach. */
        connectReplyWithKey(key: string, account?: DesktopAccountRef): Promise<void>;
        /** Keeps a key provider's key in the operating system's keychain; an empty key removes it. */
        setProviderKey(providerId: string, key: string): Promise<void>;
        /** Installs a program by a `DesktopHost.install` or `DesktopReply.cli.install` id, with npm. */
        installProgram(programId: string): Promise<void>;
        /**
         * Puts the agents' roles on a program found here by default, `claude` or `codex`: an enabled execution profile on
         * it is named the default with `jason profile set-default`, the desktop's own first, else the one there is, and
         * where there is none one is made under the desktop's own name. Refused, in the runtime's words where it refused,
         * for several profiles on it and none the desktop's own, and for a default a JASON_ variable sets. What the card
         * shows afterwards is read again from `status()`.
         */
        useProgram(programId: string): Promise<void>;
        /**
         * Configures one of `status().plugins` in one edit of the settings file. It writes `Plugins:Config:<id>` (the
         * token where the plugin reads one from there; the forwarder's `url` from `target`), `Plugins:Grants:<id>:Http`,
         * and for the three notification plugins `Notifications:Plugins:<id>:Binding` with `target` under the plugin's
         * own key. Every key the desktop does not own is kept and the file is written whole beside itself and renamed
         * over; a file the desktop cannot parse is refused, never overwritten.
         *
         * A value absent keeps what the file holds; an empty one removes it: `token: ""` removes the token key and
         * `server: ""` the binding's server, putting the grant back to `["*"]`. `target: ""` is refused, since every
         * plugin's binding requires its target. `server` is ntfy's alone (the plugin whose `serverLabel` is set; any
         * other is refused as validation), checked before anything is written against the binding's own pattern and
         * the host rule, `https`, or `http` only to localhost, 127.0.0.1 or ::1; it goes into the binding beside the
         * topic, and the grant becomes the URL's host, with its port when that is not the scheme's default.
         *
         * Then the runtime reads its plugins again and the desktop reads them back. With no values at all the call
         * opens the file for nothing and only does that, which is what Reload is; a refusal the reload answers is what
         * `status().settingsRefused` then says. `status()` says what the runtime answered, which is "configured", never
         * that anything was delivered. No token ever comes back.
         */
        configurePlugin(
            pluginId: string,
            settings: { token?: string; target?: string; server?: string },
        ): Promise<void>;
        /**
         * Disconnects one of the three notification plugins (slack, telegram, ntfy; the journal forwarder and any other
         * id are refused), so that it is no longer a channel that is on: `Plugins:Config:<id>` and the entry under
         * `Notifications:Plugins:<id>` are removed whole, except that an entry whose `Enabled` is false keeps it and loses
         * only its `Binding`, and a section left empty is dropped. Its grant, `Plugins:Grants:<id>`, stays, except the
         * Http grant derived from a server of the plugin's own, which goes with the server; every other key and its
         * package stay. Then the runtime reads its plugins again, as after `configurePlugin`; a settings file the desktop
         * cannot parse or keep is refused, never overwritten.
         */
        disconnectPlugin(pluginId: string): Promise<void>;
        /**
         * The Plugins page's acts on packages and its reads of the plugin store's catalog. Each runs one verb of the jason
         * the desktop carries, with a file and its arguments and never through a shell, and answers the JSON that verb
         * printed, a body or the envelope of its refusal, whatever it exited with: the page reads `error` and `load` to
         * know how it ended. A run that printed no JSON object (a jason that could not be started, say) rejects with what
         * it said. An id that is not a plain plugin id (a lowercase letter, then 1 to 63 lowercase letters, digits or
         * dashes) rejects before anything runs.
         *
         * `installPlugin` runs `jason plugin install <id>`, from the release feed the desktop's settings name: only a
         * package the release publishes is placed, and the CLI refuses any other id as `plugin_not_published`. Placing
         * one writes no setting and grants nothing.
         */
        installPlugin(pluginId: string): Promise<DesktopPluginInstalled | DesktopCliRefusal>;
        /** `jason plugin update`: with no id, every package placed here that the release publishes; with one, that one. */
        updatePlugins(pluginId?: string): Promise<DesktopPluginsUpdated | DesktopCliRefusal>;
        /** `jason plugin remove <id>`: its grants, configuration and notification entry stay in the settings file. */
        removePlugin(pluginId: string): Promise<DesktopPluginRemoved | DesktopCliRefusal>;
        /**
         * The acts on packages wait for one another and for every other change of the setup, and `onChanged` is told
         * after each. The two reads change nothing and tell nothing: `pluginCatalog` is `jason plugin search` with no
         * words, the whole catalog, and `pluginInfo` is `jason plugin info <id>`. Offline, each answers the CLI's
         * `plugin_catalog_unreachable`.
         */
        pluginCatalog(): Promise<DesktopPluginCatalog | DesktopCliRefusal>;
        pluginInfo(pluginId: string): Promise<DesktopPluginInfo | DesktopCliRefusal>;
        /**
         * Connects a new sender by a link the Reply CLI makes, which the desktop opens in the person's browser: a
         * LinkedIn account under `name` (one line, 1 to 100 characters), a mailbox for its `provider`. `copy` asks the
         * desktop to put the link on the clipboard instead of opening it, for the person to hand on. Each act on a sender
         * acts in the Reply account `account` names, one `DesktopSetup.accounts` lists, and in the default one where it
         * names none, as a page of an earlier version asks; the sender it names is one of that account's `senders`.
         */
        replyConnect(
            channel: DesktopReplyChannel,
            options: ({ name: string } | { provider: 'gmail' | 'office365' }) & {
                copy?: boolean;
            },
            account?: DesktopAccountRef,
        ): Promise<DesktopReplyOpened | DesktopReplyCopied | DesktopReplyRefusal>;
        /** Reconnects a sender, the same way, with `copy` as above. */
        replyReconnect(
            channel: DesktopReplyChannel,
            senderId: string,
            options?: { copy?: boolean },
            account?: DesktopAccountRef,
        ): Promise<DesktopReplyOpened | DesktopReplyCopied | DesktopReplyRefusal>;
        /**
         * A mailbox's daily limit: read without `daily`, set to it with one, after the person's yes in the desktop's
         * own box.
         */
        replyLimits(
            senderId: string,
            daily?: number,
            account?: DesktopAccountRef,
        ): Promise<{ daily: number | null } | DesktopReplyRefusal>;
        /** Pauses a LinkedIn account, after the person's yes in the desktop's own box. */
        replyPause(senderId: string, account?: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /** Resumes a LinkedIn account, after the person's yes in the desktop's own box. */
        replyResume(senderId: string, account?: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /** Lets a mailbox its provider stopped send again, after the person's yes in the desktop's own box. */
        replyUnblock(senderId: string, account?: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Deletes a sender from Reply, after the person's yes in the desktop's own box. `force` deletes
         * a LinkedIn account sequences use, only after a delete of it answered the offer `force`, and after a box of
         * its own.
         */
        replyDelete(
            channel: DesktopReplyChannel,
            senderId: string,
            options?: { force?: boolean },
            account?: DesktopAccountRef,
        ): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Make default, only while Jason has no global default: the Reply account `DesktopSetup.accounts` lists becomes it.
         * Jason's Reply plugin and its grant are placed where they are missing, and the runtime writes the route (`jason
         * route set --global`) by the account's profile. Where a default is set by then, whatever its plugin or account,
         * nothing is changed: the desktop never moves a default. A refusal is the desktop's sentence, and the runtime
         * writes nothing it refuses. Absent from a desktop of an earlier version.
         */
        makeDefault(account: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Pins a team the account's last read offered (`teams`) on its profile in the Reply CLI (`reply --profile <name> team
         * use <id>`), with no question first, and notes it as the account's. The account then reads as that team. An account
         * bound to a team already is refused: Change team moves one (`changeTeam`); so is one whose `change` is not answered.
         * A refusal is the desktop's own sentence. Absent from a desktop of an earlier version.
         */
        chooseTeam(account: DesktopAccountRef, teamId: string): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Add Reply account: a profile made in the Reply CLI under exactly `name` (`reply profile add`), with nothing of an
         * account's own; it is the next status's card, not signed in. Refused before it is made, in the desktop's sentence,
         * for a name that is empty after trimming, longer than the 64 characters a route's binding holds, begins with a
         * hyphen, holds a control character or a line break, is `default`, or is one the Reply CLI holds. Absent from a
         * desktop of an earlier version.
         */
        addAccount(name: string): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Sign out of a Reply account `DesktopSetup.accounts` lists, after the person's yes in the desktop's own box, which
         * says that the Reply CLI itself signs it out and, where a route names it, that campaigns sending through it stop
         * (`reply --profile <name> auth logout`). No route changes. Done with a `warning` where Reply's sign-in server did not
         * confirm that it ended the sign-in, which the CLI removes on this computer all the same. Absent from a desktop of
         * an earlier version.
         */
        signOut(account: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Remove a Reply account `DesktopSetup.accounts` lists whose profile the Reply CLI holds, never `default`, after
         * the person's yes in the desktop's own box, which says that the Reply CLI itself deletes its profile and its
         * sign-in and, where a route names it, that campaigns sending through it stop and its card stays (`reply profile
         * delete <name> --yes`). No route changes. Absent from a desktop of an earlier version.
         */
        removeAccount(account: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Keep it, for an account the last read found with a `change`: bound to another of its teams, the account as it now
         * is becomes the one the desktop's note keeps; otherwise its team is picked afresh, by itself where its sign-in acts in
         * one team and by `chooseTeam` where it acts in several. Nothing of the Reply CLI changes. Absent from a desktop of
         * an earlier version.
         */
        keepChange(account: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Change team, for an account `DesktopSetup.accounts` offers it on (`changesTeam`). With no `teamId`, the login's
         * teams as Reply lists them now, each with its organization, the current one marked, read with nothing pinned. With
         * one, that team pinned on the profile in the Reply CLI (`reply --profile <name> team use <id>`), with no question,
         * and noted as the account's, so no change is said: refused, in the desktop's own sentence, for a team that is not
         * one of the login's, the current one, a key's account, whose team is the key's own, an account not bound or whose
         * change is not answered, and a profile whose pin moved since the last read. Absent from a desktop of an earlier
         * version.
         */
        changeTeam(
            account: DesktopAccountRef,
            teamId?: string,
        ): Promise<DesktopLoginTeams | DesktopReplyDone | DesktopReplyRefusal>;
        /**
         * Cancel, while a browser's sign-in (`connectReply`) runs on the account: the Reply CLI's `auth login` waiting on the
         * browser is stopped, and that sign-in ends with no refusal and nothing signed in, but where the browser finished it
         * as the cancel came, which is then a sign-in as any. Refused where no browser's sign-in runs on that account.
         * Absent from a desktop of an earlier version.
         */
        cancelSignIn(account: DesktopAccountRef): Promise<DesktopReplyDone | DesktopReplyRefusal>;
        /** Calls `handler` whenever what `status()` answers may have changed; the function it returns stops that. */
        onChanged(handler: () => void): () => void;
    };
}

declare global {
    interface Window {
        /** Present only inside the desktop application. */
        jasonDesktop?: JasonDesktop;
    }
}
