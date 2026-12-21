/** Pure: what the Connect cards know, and what writing a card into the installation's settings changes. */

import type { ProgramName } from './programs.ts';

// ---- The installation's settings -----------------------------------------------------------------------------------

export class Refused extends Error {}

/** A plugin's id as Jason takes one (`PluginIds` in the contracts): a lowercase letter, then 1 to 63 lowercase letters, digits or dashes. */
const pluginIdShape = /^[a-z][a-z0-9-]{1,63}$/;

/**
 * The id the page named, where it is a plain plugin id, else refused before anything runs. Being one is what keeps it a
 * single argument the CLI reads as an id: never an option, a response file, a path or a word a shell would read.
 */
export function pluginIdOf(value: unknown): string {
    if (typeof value !== 'string' || !pluginIdShape.test(value)) throw new Refused("That is not a plugin's id: a lowercase letter, then lowercase letters, digits or dashes.");
    return value;
}

type Json = Record<string, unknown>;

/** The key of an object that equals `name` ignoring case, as the runtime's configuration reads keys. */
function keyOf(object: Json, name: string): string {
    return Object.keys(object).find((key) => key.toLowerCase() === name.toLowerCase()) ?? name;
}

/** The object at a path, made where it is missing; refused when something there is not an object. */
function section(root: Json, path: readonly string[]): Json {
    let here = root;
    for (const name of path) {
        const key = keyOf(here, name);
        const next = here[key];
        if (next === undefined || next === null) {
            const made: Json = {};
            here[key] = made;
            here = made;
        } else if (typeof next === 'object' && !Array.isArray(next)) {
            here = next as Json;
        } else {
            throw new Refused(`The settings file has ${path.join(':')} as something other than an object, so it was left as it is.`);
        }
    }
    return here;
}

function at(root: unknown, path: readonly string[]): unknown {
    let here = root;
    for (const name of path) {
        if (typeof here !== 'object' || here === null || Array.isArray(here)) return undefined;
        here = (here as Json)[keyOf(here as Json, name)];
    }
    return here;
}

/**
 * The installation's settings with Jason's Reply plugin granted its one executable (`Plugins:Grants:reply:Exec`, written
 * as `["reply"]` only where the grant does not already hold `reply`, so one a person widened is kept), as the golden path
 * writes it by hand; every other key stays as it was, and the input is not changed.
 */
export function withReplyGranted(settings: Json): Json {
    const next = structuredClone(settings);
    const exec = at(next, ['Plugins', 'Grants', 'reply', 'Exec']);
    if (!(Array.isArray(exec) && exec.includes('reply'))) {
        const grant = section(next, ['Plugins', 'Grants', 'reply']);
        grant[keyOf(grant, 'Exec')] = ['reply'];
    }
    return next;
}

/** The settings file's text as an object, an absent file as an empty one; anything else is refused, never replaced. */
export function parseInstallationSettings(text: string | null): Json {
    if (text === null) return {};
    let raw: unknown;
    try {
        raw = JSON.parse(text);
    } catch {
        throw new Refused(
            'The settings file is not plain JSON, so the desktop left it as it is: comments and trailing commas, which the runtime reads, are among what the desktop cannot keep when it writes the file.',
        );
    }
    if (typeof raw !== 'object' || raw === null || Array.isArray(raw)) {
        throw new Refused('The settings file does not hold a JSON object, so it was left as it is.');
    }
    return raw as Json;
}

// ---- Programs ------------------------------------------------------------------------------------------------------

export interface ProgramInstall {
    /** What a person types to install it, shown on the card. */
    command: string;
    /** Where it is explained. */
    link: string;
    /**
     * The npm package the desktop installs on a click, or null for a program it never installs. The Reply CLI's is also
     * updated at a start, with no click, where the one installed is below the minimum (`Setup.updateReplyAtStart`).
     */
    npmPackage: string | null;
}

export const programInstalls: Readonly<Partial<Record<ProgramName, ProgramInstall>>> = {
    claude: { command: 'npm install -g @anthropic-ai/claude-code', link: 'https://docs.anthropic.com/en/docs/claude-code/setup', npmPackage: '@anthropic-ai/claude-code' },
    codex: { command: 'npm install -g @openai/codex', link: 'https://github.com/openai/codex', npmPackage: '@openai/codex' },
    reply: { command: 'npm install -g reply-cli', link: 'https://www.npmjs.com/package/reply-cli', npmPackage: 'reply-cli' },
    node: { command: 'Install Node.js from nodejs.org', link: 'https://nodejs.org/en/download', npmPackage: null },
};

/** The first version number in what a program printed about itself. */
export function versionIn(text: string): string | null {
    return /\d+\.\d+\.\d+/.exec(text)?.[0] ?? null;
}

export function versionAtLeast(found: string, wanted: string): boolean {
    const parts = (version: string) => version.split('.').map(Number);
    const [a, b] = [parts(found), parts(wanted)];
    for (let index = 0; index < 3; index++) {
        const difference = (a[index] ?? 0) - (b[index] ?? 0);
        if (difference !== 0) return difference > 0;
    }
    return true;
}

// ---- Reply ---------------------------------------------------------------------------------------------------------

/**
 * The oldest Reply CLI the Reply card's acts use: the one Jason's Reply plugin needs, so the card never calls Reply
 * ready while the plugin is unavailable. The account verbs the acts run are from 0.21.0. 0.23.1 keeps the sign-in when a
 * token refresh fails for a passing reason and lets one process at a time refresh it, and 0.23.2 on Windows waits a few
 * seconds for a credentials file another program holds: Jason runs several `reply` commands at once, most of all as it
 * starts, and a CLI before 0.23.1 signed the person out on any refresh that failed, two of them refreshing one expired
 * sign-in among them.
 * 0.24.0's `auth logout`, which Sign out runs, ends a browser's sign-in at Reply's sign-in server before it removes it
 * here, where an older one only removed it here; it ends 0 whether or not the server confirmed, and says one it did not
 * as `"revoked": false` and a warning on stderr.
 * 0.25.0's `auth login`, which a card's sign-in runs, asks Reply's sign-in server for its form every time, so a browser
 * already signed in to Reply signs in whoever the person names and not that session's login, and clears the profile's
 * team pin where the new sign-in cannot use that team, saying so as `"cleared_team_id"` under --json.
 */
export const replyMinimumVersion = '0.25.0';

/** The channels `reply account list --channel` takes, read one at a time, in the order the card shows them. */
export const replyChannels = ['email', 'linkedin'] as const;
export type ReplyChannel = (typeof replyChannels)[number];

/** A sender of a Reply account, a mailbox or a LinkedIn account, as `reply account list` gives it. */
export interface ReplySender {
    id: string;
    channel: string;
    name: string;
    address: string;
    /**
     * The state Reply reports for the sender, its `reply_status` as Reply wrote it (email: connected, disconnected,
     * unknown; LinkedIn: enabled, disabled, cookieInvalid, dailyLimitReached; or another word); empty when Reply reported
     * none. The CLI's own `status` summarises it into four words and is not read.
     */
    status: string;
}

// The two answers of the Reply CLI read here, in the shapes reply-cli 0.18.0 and 0.19.0 print (unchanged between them):
//
// `reply auth status --json` (src/commands/auth.ts, the object built in src/auth/status.ts) prints
//   {"authenticated": bool, "profile": string, "source"?, "method"?, "user"?: {"id"?, "username"?, "team_id"?},
//    "expires_at"?, "expired"?, "team_id"?, "acting_user_id"?, "acting_email"?}
// and exits 1 when the profile holds no credential.
//
// `reply account list --json` (src/operations/commands.ts, src/operations/accounts.ts) prints
//   {"items": [{"id", "channel", "name", "address", "owner_user_id", "status", "reply_status"}]}
//
// `--json` is the CLI's global flag for compact output (src/index.ts, src/utils/output.ts); without it the same object is
// printed indented, so it is passed to both.

/**
 * A sign-in as `reply auth status --json` prints it: whether there is one, as whom (the login reply-cli stored at the
 * sign-in, and Reply's id of that user, digits only), and the team its runs send, the top-level `team_id`, which is the profile's pin where the run names no team and the environment holds no
 * `REPLY_TEAM_ID`, as the desktop's runs never do: by its id, digits only, or null for none. For a key (`method`
 * `api_key`), `keyTeam` is the team it acts in, whatever team a run asks: the `team_id` of the user reply-cli stored from
 * Reply's whoami when the key signed in (src/commands/auth.ts `handle_login_token`); null for a browser's sign-in, or a key
 * stored with none.
 */
export interface ReplyAuth {
    signedIn: boolean;
    user: string | null;
    userId: string | null;
    team: string | null;
    keyTeam: string | null;
}

const replyIdOf = (value: unknown): string | null => (typeof value === 'number' && Number.isSafeInteger(value) && value > 0 ? String(value) : null);

export function parseReplyAuth(stdout: string): ReplyAuth {
    try {
        const raw = JSON.parse(stdout) as { authenticated?: unknown; method?: unknown; user?: { id?: unknown; username?: unknown; team_id?: unknown }; team_id?: unknown };
        const user = typeof raw.user?.username === 'string' ? raw.user.username : null;
        return {
            signedIn: raw.authenticated === true,
            user,
            userId: user === null ? null : replyIdOf(raw.user?.id),
            team: replyIdOf(raw.team_id),
            keyTeam: raw.method === 'api_key' ? replyIdOf(raw.user?.team_id) : null,
        };
    } catch {
        return { signedIn: false, user: null, userId: null, team: null, keyTeam: null };
    }
}

/**
 * The sign-in as `reply auth status --json` answered it, or null where it did not answer. reply-cli 0.23.2 prints its
 * object, with `authenticated`, and ends 0 for a credential and 1 for none (src/commands/auth.ts); every failure ends
 * before it prints, with its error line on stderr alone: a profile it does not know (`usage.profile`, exit 2), a
 * credential store it cannot read (`store.read`, `store.corrupt`, exit 1). A time limit is exit -1.
 */
export function readReplyAuth(result: { exit: number; stdout: string }): ReplyAuth | null {
    if (result.exit !== 0 && result.exit !== 1) return null;
    try {
        const raw: unknown = JSON.parse(result.stdout);
        if (typeof raw !== 'object' || raw === null || typeof (raw as { authenticated?: unknown }).authenticated !== 'boolean') return null;
    } catch {
        return null;
    }
    return parseReplyAuth(result.stdout);
}

export function parseReplySenders(stdout: string): ReplySender[] {
    try {
        const raw = JSON.parse(stdout) as { items?: Record<string, unknown>[] };
        return (raw.items ?? []).map((item) => ({
            id: String(item['id'] ?? ''),
            channel: String(item['channel'] ?? ''),
            name: String(item['name'] ?? ''),
            address: String(item['address'] ?? ''),
            status: typeof item['reply_status'] === 'string' ? item['reply_status'] : '',
        }));
    } catch {
        return [];
    }
}

/** What one channel's `reply account list --channel <channel> --json` came to. */
export type ReplyChannelRead = { kind: 'listed'; senders: ReplySender[] } | { kind: 'absent' } | { kind: 'outOfTeam' } | { kind: 'unread' };

/**
 * reply-cli 0.20.0 (src/operations/call.ts `refusal`, built to dist/operations/call.js:107-111) answers a 403 that has
 * no code, or a code ending `.forbidden`, as `Operation_error('access.feature_unavailable', 'The account's plan or
 * role does not include this.')`, exit code 1, printed under --json as one JSON line on stderr (src/index.ts,
 * dist/index.js:164-174). That code, with that exit, is the CLI saying the channel is not in this account's plan or role.
 */
const channelAbsentCode = 'access.feature_unavailable';

/**
 * Reply's own code, which reply-cli 0.23.2 carries as `reply_code` beside `access.denied` (src/operations/call.ts
 * `refusal`), for a sign-in that cannot act in the team the run asks in: its profile's pinned team.
 */
const outOfTeamCodes: ReadonlySet<unknown> = new Set(['TEAM_NOT_ACCESSIBLE']);

/**
 * One channel's read, in four outcomes: listed; absent (the CLI's own code above, read from the last line of stderr
 * and nothing else); out of its team, Reply refusing the sign-in in its pinned team (`access.denied` carrying one of the
 * codes above); and unread for every other ending, a network failure, an expired sign-in, Reply refusing a sign-in in
 * several teams that names none (`access.denied` carrying `TEAM_REQUIRED`), an exit nobody explained, a timeout (exit -1)
 * or an answer that is no list. The CLI's own words are read for the codes only, never kept.
 */
export function readReplyChannel(result: { exit: number; stdout: string; stderr: string }): ReplyChannelRead {
    if (result.exit === 0) {
        try {
            const raw = JSON.parse(result.stdout) as { items?: unknown };
            return Array.isArray(raw.items) ? { kind: 'listed', senders: parseReplySenders(result.stdout) } : { kind: 'unread' };
        } catch {
            return { kind: 'unread' };
        }
    }
    if (result.exit !== 1) return { kind: 'unread' };
    const last = result.stderr.split(/\r?\n/).map((line) => line.trim()).filter((line) => line !== '').pop();
    try {
        const error = (JSON.parse(last ?? '') as { error?: { code?: unknown; reply_code?: unknown } }).error;
        if (error?.code === channelAbsentCode) return { kind: 'absent' };
        return error?.code === 'access.denied' && outOfTeamCodes.has(error.reply_code) ? { kind: 'outOfTeam' } : { kind: 'unread' };
    } catch {
        return { kind: 'unread' };
    }
}

// ---- What the CLI said ---------------------------------------------------------------------------------------------

export interface StatusFacts {
    /** Whether `jason status` found a runtime answering. */
    runtimeUp: boolean;
    /** Whether the runtime answering is the build of the CLI that asked, which is the bundle's. */
    sameVersion: boolean;
    /** Whether `ui_module` is anything but ok: no UI, one with a problem, one for another API, or a stale default. */
    uiNeeded: boolean;
    /** Whether a UI is served all the same: `ui_module` is failed only while one is, and absent when none is. */
    uiServed: boolean;
    /**
     * Whether `role_skills` carries no details: its role root holds no record of a deployment, or one that cannot be read,
     * as after `jason uninstall` with the data kept. Read from the record on disk whatever the check's state.
     */
    roleSkillsUnrecorded: boolean;
}

/** What `jason status` printed, read by its checks' names and states; anything unreadable says no runtime. */
export function statusFacts(stdout: string): StatusFacts {
    try {
        const raw = JSON.parse(stdout) as { checks?: { name?: unknown; state?: unknown; details?: unknown }[] };
        const check = (name: string) => raw.checks?.find((each) => each.name === name);
        const state = (name: string) => check(name)?.state;
        const ui = state('ui_module');
        const roles = check('role_skills');
        return {
            runtimeUp: state('runtime') === 'ok',
            sameVersion: state('runtime_version') === 'ok',
            uiNeeded: ui !== 'ok',
            uiServed: ui === 'ok' || ui === 'failed',
            roleSkillsUnrecorded: roles !== undefined && (typeof roles.details !== 'object' || roles.details === null),
        };
    } catch {
        return { runtimeUp: false, sameVersion: false, uiNeeded: true, uiServed: false, roleSkillsUnrecorded: false };
    }
}

/** The runtime's version from what `jason runtime status` printed, or null. */
export function runtimeVersionIn(stdout: string): string | null {
    try {
        const raw = JSON.parse(stdout) as { runtime_version?: unknown };
        return typeof raw.runtime_version === 'string' ? raw.runtime_version : null;
    } catch {
        return null;
    }
}

/** Whether `jason plugin list` shows a plugin loaded and valid. */
export function pluginValid(stdout: string, id: string): boolean {
    try {
        const raw = JSON.parse(stdout) as { plugins?: { id?: unknown; status?: unknown }[] };
        return (raw.plugins ?? []).some((plugin) => plugin.id === id && plugin.status === 'valid');
    } catch {
        return false;
    }
}

/**
 * What of Jason's Reply plugin is in place, as `jason plugin list` answered: whether the runtime lists its package, in any
 * state, whether it holds it valid, and whether its Exec grant holds the Reply CLI (`capabilities.exec.granted`, as the load
 * resolved the grant). Null where the runtime gave no list.
 */
export function replyPlacement(result: { exit: number; stdout: string }): { placed: boolean; valid: boolean; granted: boolean } | null {
    if (result.exit !== 0) return null;
    let raw: { plugins?: unknown } | null;
    try {
        raw = JSON.parse(result.stdout) as { plugins?: unknown } | null;
    } catch {
        return null;
    }
    if (!Array.isArray(raw?.plugins)) return null;
    const reply = (raw.plugins as { id?: unknown; status?: unknown; capabilities?: { exec?: { granted?: unknown } | null } | null }[]).find((plugin) => plugin?.id === 'reply');
    const granted = reply?.capabilities?.exec?.granted;
    return { placed: reply !== undefined, valid: reply?.status === 'valid', granted: Array.isArray(granted) && granted.includes('reply') };
}

