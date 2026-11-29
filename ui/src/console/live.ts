// Pure: the runtime's answers and the desktop's, in the shape the console's panels draw. Nothing here is a view the
// runtime knows of, and nothing here is markup: the panels escape what they draw.
import type { ApprovalSummary, CampaignSummary, CampaignSummaryRow, DecisionSummary, JournalEntry } from '../api/types';
import type { DesktopHost } from '../platform/desktop';
import { en, type MessageKey } from '../locale/en';
import { t } from '../platform/i18n';
import { followsOf, type FollowsWords } from './follows';

export type Tone = 'green' | 'amber' | 'gray' | 'blue' | 'red' | 'violet' | 'teal';

export function ageOf(moment: string | null | undefined, now: number): string {
    if (!moment) return '';
    const minutes = Math.floor((now - Date.parse(moment)) / 60_000);
    if (!Number.isFinite(minutes) || minutes < 1) return t('age.now');
    if (minutes < 60) return t('age.min', { count: String(minutes) });
    if (minutes < 60 * 24) return t('age.hour', { count: String(Math.floor(minutes / 60)) });
    return t('age.day', { count: String(Math.floor(minutes / (60 * 24))) });
}

const states: Readonly<Record<string, [string, Tone]>> = {
    active: ['Active', 'green'],
    paused: ['Paused', 'amber'],
    archived: ['Archived', 'gray'],
    draft: ['Draft', 'blue'],
};

/**
 * The state as the agent list says it, the status card's pill: the runtime's own status in the list's word and tone; a
 * status this page has no word for is shown as the runtime gave it, gray, never as another state.
 */
export function statusPill(status: string): { state: string; tone: Tone } {
    if (!Object.hasOwn(states, status)) return { state: status, tone: 'gray' };
    const [state, tone] = states[status]!;
    return { state, tone };
}

export interface CampaignRow {
    id: string;
    name: string;
    state: string;
    tone: Tone;
    people: number;
    waiting: number;
    failed: number;
}

export function toCampaignRow(campaign: CampaignSummary, counts: CampaignSummaryRow | undefined): CampaignRow {
    const [state, tone] = states[campaign.status] ?? states['draft']!;
    return {
        id: campaign.id,
        name: campaign.name,
        state,
        tone,
        people: counts?.people ?? 0,
        waiting: counts?.waiting ?? 0,
        failed: counts?.failed ?? 0,
    };
}

const operations: Readonly<Record<string, string>> = {
    'message.send': 'Message',
    'conversation.reply': 'Reply',
    'social_invitation.send': 'LinkedIn invite',
    'campaign.activate': 'Start sequence',
    'campaign.enroll': 'Add to sequence',
    'enrollment.stop': 'Stop sequence',
    'audience.search': 'Find people',
};

/** The operations that reach their person by a message; a row of any other names its person with no word before. */
const byMessage: ReadonlySet<string> = new Set(['message.send', 'conversation.reply', 'social_invitation.send']);

/** An operation's code in words; a code with no words here, the names every object has included, is shown as given. */
export const operationWords = (operation: string): string =>
    Object.hasOwn(operations, operation) ? operations[operation]! : operation;

const channels: Readonly<Record<string, string>> = {
    email: 'Email',
    linkedin: 'LinkedIn',
};

/** A channel's code in words; a code with no words here, the names every object has included, is shown as given. */
export const channelWords = (code: string): string => (Object.hasOwn(channels, code) ? channels[code]! : code);

export interface ApprovalRow {
    id: string;
    what: string;
    who: string | null;
    /** Whether the operation reaches that person by a message, so the row says the message goes to them. */
    byMessage: boolean;
    campaign: string;
    via: string;
    age: string;
}

/**
 * One row of what waits: who it reaches is the contact the row carries, else the address the preview highlights when
 * that approval is already open; a row is never read again for it.
 */
export function toApprovalRow(row: ApprovalSummary, now: number, preview?: Record<string, unknown>): ApprovalRow {
    const highlighted = preview ? text(record(preview['highlights'])?.['/contacts/0/channels/0/value']) : null;
    return {
        id: row.id,
        what: operationWords(row.operation),
        who: row.contact_name ?? highlighted,
        byMessage: byMessage.has(row.operation),
        campaign: row.campaign_name,
        via: row.plugin_id,
        age: ageOf(row.requested_at, now),
    };
}

/** What a search is for, as its preview highlights it: its definition in its own words, its arguments in plain ones. */
export interface SearchWords {
    /** Each filter of the definition and the values it takes, `name: values` as written, in the definition's order. */
    filters: string[];
    /** Each filter that leaves values out, `name: values`, in the same order. */
    leftOut: string[];
    /**
     * The search's other highlighted arguments, each that carries a value, in the locale table's plain words; one the
     * table has no line for is `name: value` as written.
     */
    arguments: string[];
}

export interface ApprovalDetail {
    intent: string | null;
    to: string | null;
    /**
     * The account the message goes from, as the preview highlights it: its address, else its identifier. A reply in a
     * thread names none, because the provider answers from the account the conversation is in, so it is those words.
     */
    from: string | null;
    /** The channel it goes on, in words. */
    channel: string | null;
    subject: string | null;
    body: string | null;
    /** `text` or `template` as the message names it; null where it names none (the text is final). */
    compose: string | null;
    /** The runtime's rendering of a template over this person, which the provider may render otherwise. */
    example: { subject: string | null; body: string | null; unfilled: string[] } | null;
    /** What a search is for, where the preview highlights a definition; null for any other approval. */
    search: SearchWords | null;
    /** Where an email send goes: under an earlier letter or as one of its own; null for any other send. */
    follows: FollowsWords | null;
    facts: string[];
}

const record = (value: unknown): Record<string, unknown> | null =>
    value !== null && typeof value === 'object' && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
const text = (value: unknown): string | null => (typeof value === 'string' && value ? value : null);

const factKeys = ['reach', 'reversibility', 'cost'] as const;

/** A locale line by a key made from the runtime's words, or null where the table has none. */
const line = (key: string, parameters: Readonly<Record<string, string>> = {}): string | null =>
    Object.hasOwn(en, key) ? t(key as MessageKey, parameters) : null;

/**
 * One property of what an approval would do, in plain words: a property its operation's contract makes depend on the
 * moment is one sentence keyed by operation and property; any other is the value's line. A value with no line, or a
 * condition with no sentence, is said as the runtime gives it, its detail in parentheses, never guessed.
 */
function factWords(
    key: (typeof factKeys)[number],
    fact: Record<string, unknown>,
    operation: string | null,
): string | null {
    const shown = text(fact['value']);
    if (!shown) return null;
    const detail = text(fact['detail']);
    const conditional =
        fact['conditional'] === true ? (operation ? line(`approval.fact.${operation}.${key}`) : null) : null;
    if (conditional !== null) return conditional;
    const plain = line(`approval.fact.${key}.${shown}`) ?? `${t(`approval.fact.${key}`)}: ${shown}`;
    return detail ? `${plain} (${detail})` : plain;
}

// A list item `{ value, type: 'include' | 'exclude' }` is one provider's convention, not a contract: read where present,
// never required. An item of any other shape is written as it is, with no "Leaving out" line.
const isTerm = (value: unknown): value is { value: unknown; type: 'include' | 'exclude' } => {
    const term = record(value);
    return term !== null && 'value' in term && (term['type'] === 'include' || term['type'] === 'exclude');
};

/**
 * A value as written: a text as it stands, a list's items joined, an object's members named, anything else as JSON.
 * An item a list marks `exclude` is not written here but handed to `terms.excluded`, one it marks `include` is counted
 * in `terms.included`, and a member left with nothing to say is not named.
 */
function written(value: unknown, terms: { included: number; excluded: string[] }): string {
    if (Array.isArray(value))
        return value
            .flatMap((each) => {
                if (!isTerm(each)) return [written(each, terms)];
                if (each.type === 'include') {
                    terms.included += 1;
                    return [written(each.value, terms)];
                }
                terms.excluded.push(written(each.value, terms));
                return [];
            })
            .join(', ');
    const object = record(value);
    if (object !== null)
        return Object.entries(object)
            .flatMap(([name, member]) => {
                const taken = written(member, terms);
                return taken === '' ? [] : [`${name}: ${taken}`];
            })
            .join('; ');
    return typeof value === 'string' ? value : JSON.stringify(value);
}

/**
 * What a search is for, where the preview highlights a definition: each filter by its own name, what it leaves out
 * apart, and the search's other arguments in plain words. Nothing of the definition is renamed or put into other words.
 */
function searchOf(highlights: Record<string, unknown> | null): SearchWords | null {
    if (highlights === null || !Object.hasOwn(highlights, '/definition')) return null;
    const filters: string[] = [];
    const leftOut: string[] = [];
    for (const [name, value] of Object.entries(record(highlights['/definition']) ?? {})) {
        const terms = { included: 0, excluded: [] as string[] };
        const taken = written(value, terms);
        if (taken !== '' && (terms.included > 0 || terms.excluded.length === 0)) filters.push(`${name}: ${taken}`);
        if (terms.excluded.length > 0) leftOut.push(`${name}: ${terms.excluded.join(', ')}`);
    }
    const searchArguments = Object.entries(highlights)
        .filter(([pointer, value]) => pointer !== '/definition' && value !== null && value !== undefined)
        .map(([pointer, value]) => {
            const name = pointer.slice(pointer.lastIndexOf('/') + 1);
            const shown = written(value, { included: 0, excluded: [] });
            return (
                line(`approval.arg.${name}.${shown}`) ??
                line(`approval.arg.${name}`, { value: shown }) ??
                `${name}: ${shown}`
            );
        });
    return filters.length + leftOut.length + searchArguments.length === 0
        ? null
        : { filters, leftOut, arguments: searchArguments };
}

/** A search's lines as every place draws them: each filter, then what it leaves out, then its arguments. */
export function searchLines(search: SearchWords): string[] {
    return [
        ...search.filters,
        ...(search.leftOut.length > 0 ? [`Leaving out: ${search.leftOut.join(' · ')}`] : []),
        ...(search.arguments.length > 0 ? [search.arguments.join(' · ')] : []),
    ];
}

function exampleOf(example: Record<string, unknown> | null): ApprovalDetail['example'] {
    if (!example) return null;
    const unfilled = Array.isArray(example['unfilled']) ? example['unfilled'].filter((n) => typeof n === 'string') : [];
    return { subject: text(example['subject']), body: text(example['body']), unfilled };
}

/**
 * What an approval's preview says the act would do: its intent, its recipient, the account and the channel it goes
 * by, its message and its properties, in plain words for the operation named. A value the preview does not carry is
 * null, never a word in its place.
 */
export function toApprovalDetail(preview: Record<string, unknown>, operation: string | null = null): ApprovalDetail {
    const highlights = record(preview['highlights']);
    const message = record(highlights?.['/args/message']);
    const sender = record(highlights?.['/args/sender']);
    // A reply names the thread it answers and no account: it goes from the one the conversation is in.
    const inThread = record(highlights?.['/args/thread']) !== null && highlights?.['/args/sender'] === undefined;
    const channel = text(highlights?.['/args/channel']);
    const contact = record(preview['contact']);
    const value = text(contact?.['value']) ?? text(highlights?.['/contacts/0/channels/0/value']);
    const name = text(contact?.['name']);
    const facts: string[] = [];
    for (const key of factKeys) {
        const said = factWords(key, record(preview[key]) ?? {}, operation);
        if (said !== null) facts.push(said);
    }
    return {
        intent: text(preview['intent']),
        to: value ? (name ? `${name}, ${value}` : value) : null,
        from:
            text(sender?.['address']) ??
            text(sender?.['external_id']) ??
            (inThread ? t('approval.from.conversation') : null),
        channel: channel ? channelWords(channel) : null,
        subject: text(message?.['subject']),
        body: text(message?.['body']) ?? text(highlights?.['/args/body']),
        compose: text(message?.['compose']) ?? text(highlights?.['/args/message/compose']),
        example: exampleOf(record(preview['example'])),
        search: searchOf(highlights),
        follows: channel === 'email' ? followsOf(highlights?.['/follows']) : null,
        facts,
    };
}

export interface QuestionRow {
    id: string;
    question: string;
    campaign: string;
    age: string;
}

export function toQuestionRow(row: DecisionSummary, now: number): QuestionRow {
    return { id: row.id, question: row.question, campaign: row.campaign_name, age: ageOf(row.raised_at, now) };
}

export interface ActivityLine {
    id: string;
    age: string;
    what: string;
    campaign: string | null;
    contact: string | null;
    who: string;
}

const sentence = (kind: string): string => {
    const words = kind.replace(/_/g, ' ');
    return words.charAt(0).toUpperCase() + words.slice(1);
};

/** One line of the activity list: when, what, the campaign, the person and who wrote it. */
export function toActivity(line: JournalEntry, now: number): ActivityLine {
    return {
        id: line.id,
        age: ageOf(line.ts, now),
        what: sentence(line.kind),
        campaign: line.campaign_name,
        contact: line.contact_name,
        who: line.actor.id ?? line.actor.type,
    };
}

/**
 * The hosts the chat can run on; the ones that would drive it but run on a Claude Code the desktop marks below the
 * floor, held aside with its sentence; and the ones found that run campaign work but not the chat yet.
 */
export function chatHosts(hosts: readonly DesktopHost[]): {
    drive: DesktopHost[];
    held: DesktopHost[];
    other: DesktopHost[];
} {
    const found = hosts.filter((each) => each.found);
    const driving = found.filter((each) => each.drivesChat);
    return {
        drive: driving.filter((each) => each.belowFloor === null),
        held: driving.filter((each) => each.belowFloor !== null),
        other: found.filter((each) => !each.drivesChat),
    };
}

/**
 * How a program found on this machine is signed in to: once, in a terminal, by its own command. The chat runs on that
 * sign-in where the program drives it; a program that does not runs campaign work alone, an execution profile's child
 * started on this machine under the person's own sign-in.
 */
export function signInSentence(host: DesktopHost): string | null {
    if (host.kind !== 'program' || !host.found) return null;
    const uses = host.drivesChat ? 'the chat uses that sign-in' : 'the campaign work it runs uses that sign-in';
    return `Sign in once by running \`${host.id}\` in a terminal; ${uses}.`;
}

/** Whether a turn's error, in the host's own words, says the host is not signed in. */
export const isSignInFailure = (error: string): boolean =>
    /\b(not logged in|log ?in|sign(ed)? ?in|unauthori[sz]ed|authenticat\w*|api key|credentials?|401)\b|\/login/i.test(
        error,
    );
