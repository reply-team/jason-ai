/**
 * The desktop's log: JSON Lines under `<data>/logs/`, in the form and the file shape the runtime's log sink writes
 * (`desktop-YYYYMMDD.jsonl`, rolled to `_001`, `_002` at the size limit, the same number of files kept), so `jason logs
 * --source desktop` and `jason doctor` read it as they read the runtime's.
 *
 * Under the logs rule no text a person gave reaches it: no key, no token, no prompt, no message, no error text a program
 * printed. Every line is one of the templates below, and every field is a hole of its template holding a number, a
 * boolean or a short single-line value the desktop itself produced: an id from one of its closed tables, a version, an
 * exit code, the loopback origin, a path the installation runs from. A field that is not a hole of its template is
 * dropped.
 */

import { appendFileSync, mkdirSync, readdirSync, statSync, unlinkSync } from 'node:fs';
import { join } from 'node:path';

export const templates = {
    desktop_started: 'Desktop {Version} started on {Platform} with the data directory {DataDirectory}',
    runtime_found: 'A runtime was already up at {Origin}; it is used as it is',
    runtime_starting: 'No runtime was up; starting one with jason runtime start',
    runtime_start_failed: 'jason runtime start exited {Exit}',
    layout_refused: 'jason runtime start refused the data directory’s layout with {Code}; no runtime was started',
    data_newer_refused: 'jason runtime start refused a database a newer Jason migrated with {Code}; no runtime was started',
    versions_differ: 'The runtime is {RuntimeVersion} and this desktop carries {BundleVersion}; the UI the runtime serves is loaded',
    ui_installed: 'jason ui install exited {Exit}',
    skills_deployed: 'jason skills install for {Target} exited {Exit}',
    window_loaded: 'The window loaded the UI at {Origin}',
    window_load_failed: 'The window could not load the UI: step {Step} exited {Exit}',
    navigation_refused: 'A navigation off {Origin} was refused',
    link_opened: 'An https link was handed to the system browser',
    link_refused: 'A link that is not https was refused',
    link_open_failed: 'The system browser was asked to open a link and did not',
    ipc_refused: 'A call on {Channel} from outside {Origin} was refused',
    cli_exited: 'jason {Verb} exited {Exit} after {ElapsedMs} ms',
    program_exited: '{Program} {Verb} exited {Exit} after {ElapsedMs} ms',
    settings_refused: 'The settings file at {Path} could not be read as JSON; nothing was written to it',
    settings_layout_refused: 'A Connect card wrote nothing: the data directory’s layout was refused with {Code}',
    provider_key_stored: 'The key of provider {ProviderId} was stored',
    provider_key_removed: 'The key of provider {ProviderId} was removed',
    reply_connected: 'Reply sign-in by {Method} exited {Exit}; the Reply CLI cleared a team pin the sign-in cannot use: {ClearedPin}',
    reply_sign_in_cancelled: 'A browser’s Reply sign-in was cancelled; the Reply CLI holds a sign-in once it ended: {SignedIn}',
    reply_placed_after_sign_in: 'After a sign-in, Jason’s Reply plugin: {Placed}; the global default: {Default}',
    reply_default_set: 'jason route set --global for a Reply account exited {Exit}',
    reply_default_made: 'Make default on a Reply account ended; done {Done}',
    reply_team_chosen: 'reply team use for a Reply account’s profile exited {Exit}',
    reply_team_changed: 'reply team use for Change team on a Reply account’s profile exited {Exit}',
    reply_team_bound: 'reply team use binding a Reply account’s profile with no question, to its sign-in’s one team or back to its noted team, exited {Exit}',
    reply_account_added: 'reply profile add for Add Reply account exited {Exit}',
    reply_signed_out: 'reply auth logout for a Reply account exited {Exit}; its revocation at Reply: {Revocation}',
    reply_account_removed: 'reply profile delete for a Reply account exited {Exit}',
    reply_account_noted: 'The desktop’s note of a Reply account’s last sign-in, at {Moment}: written {Written}',
    program_installed: 'npm install of {Program} exited {Exit}',
    own_servers_unread: 'The MCP servers of {Program} were not listed: its file is {Kind}',
    roles_profile: 'The agents’ roles were looked at for a profile of their own: {Outcome}',
    program_used: 'The agents’ roles were asked to run on {Program} by default: {Outcome}',
    roles_profile_unmarked: 'The mark of a profile for the agents’ roles could not be written to the desktop’s settings, so none was made',
    reply_start_update: 'The Reply CLI was looked at for an update at the start: {Outcome}',
    reply_start_update_unmarked: 'The mark of an update of the Reply CLI at the start could not be written to the desktop’s settings; npm is not started without it',
    reply_start_update_mark_left: 'The mark of an update of the Reply CLI at the start could not be taken away from the desktop’s settings after the update succeeded',
    reply_account_act: 'reply account {Act} on {Channel} exited {Exit} with code {Code}; a usage error {Usage}',
    // The desk: the tray, its notifications.
    tray_state: 'The tray shows the state {State}',
    attention_notified: 'A notification said that {Approvals} approvals and {Questions} questions wait on the person',
    // The restart re-pair.
    runtime_gone: 'The run file names no runtime; the window waits for one',
    window_repaired: 'The runtime moved from {From} to {Origin}; the window was paired again and reloaded',
    repair_failed: 'Pairing the window again at {Origin} failed: jason ui pair exited {Exit}',
    // The login items.
    login_item_set: 'Open Jason at login was set to {On} on {Platform}',
    login_item_moved: 'Open Jason at login was moved to the file an update installed on {Platform}',
    autostart_disabled: 'The runtime’s start at logon was taken off: jason runtime autostart disable exited {Exit}',
    // The PATH command.
    path_command_set: 'The {Name} command on the PATH was set to {On} on {Platform}',
    path_lines_set: 'The PATH lines were set to {On} on {Platform}: {Files} profiles written, {Refused} refused',
    // The machine set-up, macOS and Windows: jason install at a start of a new version, or put back from the menu.
    machine_setup_ran: 'jason install ran at {Why} and exited {Exit}; completed {Completed}',
    machine_setup_finished: 'The finishing step after jason install ran at {Why}; completed {Completed}, later {Later}',
    runtime_start_update_busy: 'jason runtime start was refused with {Code}: an update holds it, and the start waits for it',
    start_left_to_update: 'The first start waited {Seconds} seconds for an update that still holds the runtime start; it is left unsettled',
    machine_setup_later: 'jason install ran at {Why} and found the update lock held; it is run again at the next start',
    machine_setup_unrecorded: 'The record that jason install ran for {Version} could not be written',
    machine_setup_runtime: 'A runtime answered before jason install ran at {Why}, or a start was owed, and none after it; one was started again {Started}',
    // The earlier version's runtime a start on macOS finds running under a new application (update-earlier-runtime.ts).
    earlier_runtime_asked: 'The runtime is still {RuntimeVersion} under the application {BundleVersion}; the person was asked to restart it: {Answer}',
    earlier_runtime_silent: 'The run file names a runtime {RuntimeVersion} of this application, {BundleVersion}, that did not answer; nobody was asked, and the set-up is held',
    earlier_runtime_kept: 'The earlier runtime was to be restarted and did not stop: {Outcome}; the set-up is held',
    // The note that a start is owed (docs/release-and-update.md §9), paid at a start where the set-up did not run.
    start_owed_paid: 'A start was owed and no runtime answered; one was started from the carried jason {Started}',
    // The carried jason.exe put back from the updater's store at a start (docs/release-and-update.md §7).
    carried_restored: 'The carried jason.exe was missing and was put back from the updater store {Restored}',
    // Taking off what the desktop placed: the menu's Remove What Jason Placed on Linux, and Uninstall Jason on macOS.
    removal_asked: 'Remove What Jason Placed was answered with {Answer}',
    uninstall_asked: 'Uninstall Jason was answered with {Answer}',
    uninstall_busy: 'The uninstaller started Jason Desktop while another start held its lock; nothing was taken off',
    removal_step: 'Taking off what Jason placed: the step {Step} ended {Outcome}',
    // The updater.
    update_checked: 'The releases were read; a newer one to offer: {Available}',
    update_offered: 'Jason {Version} is offered',
    update_downloaded: 'Jason {Version} was downloaded',
    update_go_missed: 'Jason {Version} was downloaded and no go came for it, so nothing was installed',
    update_installing: 'The application {From} was kept aside; Jason {To} is being installed',
    update_failed: 'The updater step {Step} failed, {Failures} times running',
    update_window_opened: 'Jason Desktop was opened while a request held its lock; it is opened as the request ends with exit {Exit}',
    update_keep_failed: 'The application could not be kept aside for an update ({Code}); the update was not installed',
    update_settled: 'The first start of Jason {Version} after its update loaded the window: {Started}',
    // A terminal's update request (`update-request.ts`): its version, where it was taken and how it ended, never its id or feed.
    update_request_taken: 'A terminal asked for Jason {To}; the request is taken {Where}',
    update_request_handed: 'A terminal asked for Jason {To}; the request was handed to the Jason Desktop already running',
    update_request_ended: 'The request for Jason {To} ended {State} with the code {Code}',
    update_request_unwritten: 'The request’s file could not be written at the step {State}',
    update_request_runtime_started: 'The request’s file could not be told the runtime was stopped for the update, so the desktop started it again itself: {Outcome}',
    update_request_file_there: 'A terminal asked for Jason {To} under a request whose file was already there; nothing was taken or written',
    update_settled_by_request: 'Jason {Version}’s update was recorded as kept from the terminal, its runtime having answered',
    update_settle_left: 'Another Jason Desktop holds this data directory, so the update is left for it to settle',
    update_request_shell: 'The update start runs the system’s command interpreter and folders first on {Platform}',
    bundle_copy_failed: 'The jason an AppImage carries was not copied out of it; the copy there differs: {Differs}',
    autostart_repointed: 'Start the runtime at logon named another version’s copy and was registered again from this one: jason runtime autostart exited {Exit}',
    path_command_repointed: 'The {Name} command on the PATH ran another version’s copy and was placed again over this one on {Platform}',
    repoint_failed: 'What named another version’s copy could not be re-pointed: {What}, exit {Exit}',
    bundle_copies_removed: 'The copies of other versions an AppImage carried were removed: {Count}',
    bundle_copies_kept: 'The copies of other versions an AppImage carried were kept at this start: {Why}',
    bundle_copy_removal_failed: 'A copy of another version an AppImage carried could not be removed',
    // The links: the page a link opened, or why it opened nothing, never the address.
    deep_link_opened: 'A link opened the page {Page}',
    deep_link_refused: 'A link opened nothing: {Code}',
    deep_link_registration_failed: 'The jason link scheme could not be registered for this application',
    // The sandbox.
    sandbox_refused: 'The start carried --no-sandbox and was refused, running as {Form}; the desktop does not run without its sandbox',
    // The chat.
    chat_turn_started: 'A chat turn started on {Host}; resumed {Resumed}; mode {Mode}',
    chat_turn_ended: 'A chat turn on {Host} ended with exit {Exit} after {DurationMs} ms: {Steps} steps, {Requests} permission requests',
    chat_request_decided: 'A permission request of the chat was {Outcome} by the {By}; mode {Mode}',
    chat_instructions_missing: 'The chat instruction text {File} is not in the application; turns run without it',
    chat_instructions_unwritten: 'The chat instruction file {File} could not be written ({Code}); turns are refused until it is',
    chat_memory_given: 'A chat host session was handed the person’s memory file of the level {Level}: {How}',
    chat_conversations_read: 'The chat read {Conversations} conversations; {Unreadable} files of its folder were not records and were left as they were',
    chat_conversation_unwritten: 'A chat conversation could not be written or removed ({Code})',
    chat_setup_ended: 'A set-up chat turn ended: the campaign list read {ListRead}, {Found} new campaigns, handed over {HandedOver}',
    chat_turn_fresh: 'A chat turn started a fresh session of its host ({Cause})',
    chat_key_source: 'A chat turn on a provider key started, and its host named the key source by a value read as {Source}; the turn went on',
    chat_models_listed: 'The models {Host} offers were asked for: {Models} kept',
    chat_models_unlisted: 'The models {Host} offers were asked for and the last list was kept ({Kind})',
    chat_named: 'A set-up chat was asked a name by its host; the run ended {Outcome}',
    chat_mode_changed: 'A chat went from mode {From} to mode {To}',
    chat_turn_stopped: 'A chat turn was stopped by the desktop: {Cause}',
    chat_bypass_unavailable: 'Claude Code’s bypass was found not available, and Full access turns run in Ask first while that holds: cause {Cause}, mode named {Named}',
    chat_hook_filtered: 'A chat turn of mode {Mode} ran a tool ({Tool}) its hook never saw, and went on under its cards and the rules of its host',
    chat_removed_tool_refused: 'A chat turn of mode {Mode} had a tool ({Tool}) refused by its host, one this mode takes out of the turn',
    agent_folder_unowned: 'The chat folder\'s agent settings could not be put right at the start ({Code})',
    chat_full_folder_failed: 'A Full access folder failed at {Step} ({Code})',
    chat_card_refused: 'A card the chat AI asked for was not drawn: kind {Kind}, failure {Failure}',
    chat_sandbox_checked: 'Codex\'s sandbox on Windows was checked: {Answer}; the desktop\'s settings file inside it: {Settings}',
    page_storage_cleared: 'What an earlier version\'s page kept on disk was cleared, after {Revoked} UI tokens were revoked',
    page_storage_clear_failed: 'What an earlier version\'s page kept on disk was not cleared, at {Step} ({Code})',
    window_token_revoke_failed: 'The window\'s previous UI token was not revoked (exit {Exit})',
    // The mode: Live or Demo.
    mode_set: 'The mode was set to {Mode}; the desktop starts again on that installation',
    mode_write_failed: 'The mode {Mode} could not be written; the desktop was not started again',
    // The Demo: the page the application carries, in its sealed view (`demo-page.ts`). A refusal is said once per kind.
    demo_shown: 'The demo page was shown in its sealed view, with the switch over it',
    demo_unshown: 'The demo page could not be shown; the window says so',
    demo_refused: 'The demo {View} was refused a {Kind}; each kind is said once a run',
    demo_link_opened: 'The repository\'s address in the demo\'s note was handed to the system browser',
    demo_link_open_failed: 'The system browser was asked to open the repository\'s address and did not',
    open_in: 'The folder was opened in {Place}',
    open_in_refused: 'The folder could not be opened in {Place}',
    open_in_remember_failed: 'The place Open in used last could not be kept',
    open_in_continued: 'A chat was continued in a terminal in {Host}',
    open_in_continue_refused: 'A chat could not be continued in a terminal in {Host}',
    open_in_change_jason: 'Change Jason itself was opened, its host from {Host}; jason session open exited {Exit}',
    open_in_change_jason_refused: 'Change Jason itself could not be opened, its host from {Host}; jason session open exited {Exit} with the code {Code}',
    // Never said by the desktop: jason uninstall's waiter writes it into the desktop's file of the day, which the desktop's
    // writer opens and closes per line, so another writer's line lands beside its own. The waiter's copy of this template
    // (dotnet/src/Jason.Cli/Uninstall/IInstallationRemover.cs, UninstallerHandOff.LogTemplate) is held to this one.
    uninstaller_exited: 'The uninstaller of Jason Desktop, run once jason uninstall had ended, exited {Exit}: the application may still be installed, and uninstalling Jason in Installed apps in Settings removes it',
} as const;

export type TemplateName = keyof typeof templates;

type Holes<Text extends string> = Text extends `${string}{${infer Hole}}${infer Rest}` ? Hole | Holes<Rest> : never;

export type Value = string | number | boolean;
export type FieldsOf<Name extends TemplateName> = { [Hole in Holes<(typeof templates)[Name]>]: Value };

export type Level = 'Information' | 'Warning' | 'Error';

export interface Logger {
    info<Name extends TemplateName>(name: Name, fields: FieldsOf<Name>): void;
    warn<Name extends TemplateName>(name: Name, fields: FieldsOf<Name>): void;
    error<Name extends TemplateName>(name: Name, fields: FieldsOf<Name>): void;
}

export interface LogLimits {
    /** How many of the desktop's log files are kept; the runtime's `Logging:RetainedFileCountLimit`. */
    retainedFileCountLimit: number;
    /** The size a file is rolled at; the runtime's `Logging:FileSizeLimitBytes`. */
    fileSizeLimitBytes: number;
}

/** The runtime's own defaults (`LoggingOptions`). */
export const defaultLimits: LogLimits = { retainedFileCountLimit: 14, fileSizeLimitBytes: 200 * 1024 * 1024 };

/** The holes of a template, in order. */
export function holesOf(template: string): string[] {
    return [...template.matchAll(/\{([A-Za-z][A-Za-z0-9]*)\}/g)].map((match) => match[1] ?? '');
}

const longest = 400;

/** A value as it may stand in a line, or undefined when it may not: a string must be one short line. */
export function admitted(value: unknown): Value | undefined {
    if (typeof value === 'number') return Number.isFinite(value) ? value : undefined;
    if (typeof value === 'boolean') return value;
    if (typeof value !== 'string' || value.length > longest || /[\u0000-\u001f\u007f]/.test(value)) return undefined;
    return value;
}

/** One line as the runtime's compact JSON formatter writes it: `@t`, `@mt`, `@l` unless Information, then the fields. */
export function lineOf(level: Level, name: TemplateName, fields: Readonly<Record<string, unknown>>, at: Date): string {
    const template = templates[name];
    const event: Record<string, Value> = { '@t': at.toISOString(), '@mt': template };
    if (level !== 'Information') event['@l'] = level;
    for (const hole of holesOf(template)) {
        const value = admitted(fields[hole]);
        if (value !== undefined) event[hole] = value;
    }
    event.SourceContext = 'Jason.Desktop';
    event.EventName = name;
    return JSON.stringify(event);
}

const filePattern = /^desktop-(\d{8})(?:_(\d{3,9}))?\.jsonl$/;

/** Whether a file of the logs folder is one of the desktop's own, by its name. */
export function isDesktopLog(name: string): boolean {
    return filePattern.test(name);
}

/** The day in a file name, as the runtime's sink writes it: the machine's local date. */
export function dayOf(at: Date): string {
    const pad = (value: number) => String(value).padStart(2, '0');
    return `${at.getFullYear()}${pad(at.getMonth() + 1)}${pad(at.getDate())}`;
}

/** The name of a day's file at a roll sequence; 0 is the first file of the day. */
export function fileName(day: string, sequence: number): string {
    return sequence === 0 ? `desktop-${day}.jsonl` : `desktop-${day}_${String(sequence).padStart(3, '0')}.jsonl`;
}

interface Listed {
    name: string;
    day: string;
    sequence: number;
}

function listed(directory: string): Listed[] {
    let names: string[];
    try {
        names = readdirSync(directory);
    } catch {
        return [];
    }
    const files: Listed[] = [];
    for (const name of names) {
        const match = filePattern.exec(name);
        if (match) files.push({ name, day: match[1] ?? '', sequence: match[2] ? Number(match[2]) : 0 });
    }
    return files.sort((a, b) => (a.day === b.day ? a.sequence - b.sequence : a.day < b.day ? -1 : 1));
}

function sizeOf(file: string): number {
    try {
        return statSync(file).size;
    } catch {
        return 0;
    }
}

/** Where a logger's lines go: one line, at the moment it was said. */
export type LineSink = (level: Level, name: TemplateName, fields: Readonly<Record<string, unknown>>, at: Date) => void;

/**
 * A logger writing into `directory`. A line that cannot be written is lost rather than stopping the application, as a
 * log must never be the reason the desktop does not work.
 */
export function fileLogger(directory: string, limits: LogLimits = defaultLimits, clock: () => Date = () => new Date()): Logger {
    const sink = fileLines(directory, limits);
    return {
        info: (name, fields) => sink('Information', name, fields, clock()),
        warn: (name, fields) => sink('Warning', name, fields, clock()),
        error: (name, fields) => sink('Error', name, fields, clock()),
    };
}

/** The lines of `fileLogger`, each written at the moment it is given. */
export function fileLines(directory: string, limits: LogLimits = defaultLimits): LineSink {
    let current: { day: string; sequence: number; size: number } | null = null;

    const place = (at: Date, length: number): string => {
        const day = dayOf(at);
        if (current === null || current.day !== day) {
            const today = listed(directory).filter((file) => file.day === day);
            const last = today[today.length - 1];
            current = { day, sequence: last?.sequence ?? 0, size: last ? sizeOf(join(directory, last.name)) : 0 };
            // A new day's first file is a new file too, and older ones beyond the count go as they do at a roll.
            if (last === undefined) prune();
        }
        if (current.size > 0 && current.size + length > limits.fileSizeLimitBytes) {
            current = { day, sequence: current.sequence + 1, size: 0 };
            prune();
        }
        return join(directory, fileName(current.day, current.sequence));
    };

    const prune = () => {
        const files = listed(directory);
        // The file about to be started counts as one of those kept.
        for (const file of files.slice(0, Math.max(0, files.length - (limits.retainedFileCountLimit - 1)))) {
            try {
                unlinkSync(join(directory, file.name));
            } catch {
                // Kept for the next roll.
            }
        }
    };

    return (level, name, fields, at) => {
        try {
            const line = `${lineOf(level, name, fields, at)}\n`;
            const length = Buffer.byteLength(line);
            mkdirSync(directory, { recursive: true });
            const file = place(at, length);
            appendFileSync(file, line, { encoding: 'utf8', mode: 0o600 });
            if (current) current.size += length;
        } catch {
            // Lost; see above.
        }
    };
}

/** The limits the installation's settings name under `Logging`, where they are valid; the runtime's defaults otherwise. */
export function limitsFrom(settingsText: string | null): LogLimits {
    if (settingsText === null) return defaultLimits;
    let raw: unknown;
    try {
        raw = JSON.parse(settingsText);
    } catch {
        return defaultLimits;
    }
    const section = Object.entries((raw ?? {}) as Record<string, unknown>).find(([key]) => key.toLowerCase() === 'logging')?.[1];
    const value = (name: string): unknown =>
        section && typeof section === 'object' ? Object.entries(section as Record<string, unknown>).find(([key]) => key.toLowerCase() === name.toLowerCase())?.[1] : undefined;
    const count = value('RetainedFileCountLimit');
    const size = value('FileSizeLimitBytes');
    return {
        retainedFileCountLimit: Number.isInteger(count) && (count as number) >= 1 ? (count as number) : defaultLimits.retainedFileCountLimit,
        fileSizeLimitBytes: Number.isInteger(size) && (size as number) >= 1024 * 1024 ? (size as number) : defaultLimits.fileSizeLimitBytes,
    };
}
