// What the release's notes, the desktop's page, its README and the chat's instructions promise a card for, held to what
// the chat does, mode by mode. A sentence that says a jason verb is a card, keeps or gets one, is shown or asked about
// first, asked about before or each time, needs your yes or runs with no card but it (`promising`, each phrasing red
// in a sentence of its own below), names the modes it holds in: in its own clause, or, for the few listed below, in the
// words before it in its section; a clause that names no mode, or says always or every mode, promises the card in every
// mode. In each mode it names, on both sides of Claude Code's floor of Full access unless it names one, and on every
// system, the desktop's broker must show a card for each verb it names in code; Plan only refuses a card and Full access
// asks nothing of its own, so a promise that reaches either is red. A page test, so a change to the pages alone runs it.
//
// And the rule each text now states: `jason plugin remove`, in every form, and a jason that names no verb of the CLI are
// refused in Plan only, a card in Ask first and Auto-edit on either side of the floor, never one "Allow for this chat"
// covers, and run with no card in Full access, as it runs any command that names none of Jason's own settings, data or
// variables. Every path here is made up, every command a neutral one.

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, posix, win32 } from 'node:path';
import { test } from 'node:test';
import { askingCardedForms, cliCommandTree, helpNouns, modeFence, readFence } from '../src/chat-deny.ts';
import type { ChatMode } from '../src/chat-modes.ts';
import { PermissionBroker, type BrokerEvent } from '../src/chat-permission-broker.ts';
import type { ChatScope, Platform } from '../src/chat-permission-model.ts';

const desktop = join(import.meta.dirname, '..');
const fence = readFence(desktop);

/** A turn of a Claude Code chat: its mode, and whether the hook rides it (Full access, and the two asking modes from 2.1.322 on). */
interface Turn {
    mode: ChatMode;
    hooked: boolean;
    name: string;
}

const turns: readonly Turn[] = [
    { mode: 'plan_only', hooked: false, name: 'Plan only' },
    { mode: 'ask_first', hooked: false, name: 'Ask first on a Claude Code older than 2.1.322' },
    { mode: 'ask_first', hooked: true, name: 'Ask first from Claude Code 2.1.322 on' },
    { mode: 'auto_edit', hooked: false, name: 'Auto-edit on a Claude Code older than 2.1.322' },
    { mode: 'auto_edit', hooked: true, name: 'Auto-edit from Claude Code 2.1.322 on' },
    { mode: 'full_access', hooked: true, name: 'Full access' },
];
const platforms: readonly Platform[] = ['linux', 'darwin', 'win32'];

/** The scope a turn of that mode has, as the chat builds it, its data directory the default one under a made-up home. */
function scopeOf(turn: Turn, platform: Platform): ChatScope {
    const fenced = modeFence(fence, turn.mode);
    const paths = platform === 'win32' ? win32 : posix;
    const home = platform === 'win32' ? 'C:\\Users\\someone' : platform === 'darwin' ? '/Users/someone' : '/home/someone';
    const data = paths.join(home, '.jason');
    const chat = paths.join(data, 'desktop', 'chats', 'c1');
    return {
        platform,
        cwd: chat,
        chat,
        added: [],
        data,
        home,
        protectedFiles: [paths.join(data, 'config', 'settings.json'), paths.join(data, 'run', 'runtime.json')],
        denied: fenced.commands,
        deniedOperations: fenced.operations,
        help: helpNouns(fenced.allowed, fenced.reads),
        ...(turn.mode === 'ask_first' || turn.mode === 'auto_edit' ? { allowed: fenced.allowed } : {}),
        hooked: turn.hooked,
        real: () => null,
        entry: () => null,
    };
}

type Outcome = { said: 'runs' } | { said: 'refused'; message: string } | { said: 'card'; title: string; remember: string | null };

/**
 * What the desktop makes of one tool use the host asks about in such a turn: the hook first where it rides, a refusal
 * ending it there; in Full access, Claude Code's bypass then runs it and asks the prompt tool nothing; in every other mode
 * the prompt tool's broker allows, refuses or shows a card, which Plan only refuses for a command.
 */
async function outcomeOf(turn: Turn, platform: Platform, tool: string, command: string): Promise<Outcome> {
    const shown: Extract<BrokerEvent, { kind: 'permission' }>[] = [];
    const broker = new PermissionBroker({ emit: (_chat, event) => void (event.kind === 'permission' && shown.push(event)) });
    broker.openTurn('chat', 'turn', scopeOf(turn, platform), turn.mode);
    try {
        if (turn.hooked) {
            const hooked = broker.hook('turn', tool, { command }, 'toolu_1');
            if (hooked.decision === 'deny') return { said: 'refused', message: hooked.reason };
        }
        if (turn.mode === 'full_access') return { said: 'runs' };
        const answer = broker.ask('turn', tool, { command });
        // A card is shown as the broker is asked; what waits on it is refused when the turn ends below.
        const card = shown[0];
        if (card !== undefined) return { said: 'card', title: card.title, remember: card.remember };
        const settled = await answer;
        return settled.behavior === 'allow' ? { said: 'runs' } : { said: 'refused', message: settled.message };
    } finally {
        broker.endAll();
    }
}

const said = (outcome: Outcome) => (outcome.said === 'card' ? `a card "${outcome.title}"` : outcome.said === 'refused' ? 'refused' : 'runs with no card');

// The promises.

/** The texts that tell a person, or the chat's agent, what the chat shows first. */
const texts: readonly { file: string; text: string }[] = [
    { file: 'RELEASE-NOTES.md', text: readFileSync(join(desktop, '..', 'RELEASE-NOTES.md'), 'utf8') },
    { file: 'docs/desktop.md', text: readFileSync(join(desktop, '..', 'docs', 'desktop.md'), 'utf8') },
    { file: 'desktop/README.md', text: readFileSync(join(desktop, 'README.md'), 'utf8') },
    { file: 'desktop/chat-instructions.md', text: readFileSync(join(desktop, 'chat-instructions.md'), 'utf8') },
];

/** A break between sections, where a heading stood. */
const section = '\u0000';

/** The text as one line, each heading a section break, every run of white space one space. */
const flat = (text: string) =>
    text
        .split(/\r?\n/)
        .map((line) => (/^#{1,6} /.test(line) ? section : line))
        .join(' ')
        .replace(/\s+/g, ' ');

/** The clauses of a flattened text: its sentences, split again at each semicolon. */
function clauses(text: string): { clause: string; at: number; joined: boolean }[] {
    const found: { clause: string; at: number; joined: boolean }[] = [];
    const ends = /(?<=[.!?])(?:\*\*)? (?=- |\*\*|[A-Z`[(])|; |\u0000/g;
    let start = 0;
    let joined = false;
    for (const end of [...text.matchAll(ends), { index: text.length, 0: '' }]) {
        const clause = text.slice(start, end.index).trim();
        if (clause !== '') found.push({ clause, at: start, joined });
        joined = end[0] === '; ';
        start = (end.index ?? text.length) + end[0].length;
    }
    return found;
}

/**
 * The words it reads as saying a card is shown for what the clause names: it is, stays, remains or keeps a card, keeps
 * one, is shown as a card, gets a card, all but it run with no card, a clause shows a card or shows you something
 * first, a card comes or asks, a thing is shown first, the person is asked first, before or each time, or it asks each
 * time or needs your yes.
 */
const promising = new RegExp(
    [
        /\b(?:is|are|stays?|remains?)\s+(?:always\s+)?(?:a|one)\s+card\b/,
        /\bkeeps?\s+(?:a|its|their)\s+card\b/,
        /\bkeeps one\b/,
        /\bas a card\b/,
        /\bgets?\s+(?:a|the|its|one)\s+card\b/,
        /\bno card but\b/,
        /\bshows?\s+(?:you\s+|the person\s+|them\s+)?a\s+card\b/,
        /\ba card (?:comes|asks)\b/,
        /\bshows?\s+(?:you|the person|them)\s+(?:\S+\s+){0,4}?first\b/,
        /\bshown\s+(?:to\s+(?:you|the person|them)\s+)?(?:once\s+)?first\b/,
        /\bask(?:s|ing)?\s+(?:you|the person|them)\s+(?:first|before|each time|every time)\b/,
        /\basks?\s+(?:each|every)\s+time\b/,
        /\bneeds? your yes\b/,
    ]
        .map((each) => each.source)
        .join('|'),
    'i',
);

/** The verbs of the CLI a clause names in code, with or without `jason ` before them; the longest verb a span begins with. */
function verbsIn(clause: string): string[] {
    const tree = [...cliCommandTree].sort((a, b) => b.length - a.length);
    const found = new Set<string>();
    for (const span of clause.matchAll(/`([^`]+)`/g)) {
        const words = (span[1] ?? '').trim().replace(/^jason /, '');
        const verb = tree.find((each) => words === each || words.startsWith(`${each} `));
        if (verb !== undefined) found.add(verb);
    }
    return [...found];
}

const everyMode: readonly ChatMode[] = ['plan_only', 'ask_first', 'auto_edit', 'full_access'];

/**
 * The modes words name. A mode the words say runs or refuses (`Full access runs them`, `runs in Full access`) is not one
 * a card is promised in, nor is Full access named only as the floor of Claude Code's version; always and every mode
 * name them all, every mode but one all but that one. Null when no mode is named.
 */
function modesIn(words: string): ChatMode[] | null {
    const universal = /\b(?:always|every mode|in all modes)\b(?: but (Plan only|Ask first|Auto-edit|Full access))?/.exec(words);
    if (universal !== null) return everyMode.filter((mode) => mode !== modeNamed(universal[1]));
    const named = new Set<ChatMode>();
    const plain = words.replace(/floor of Full access/g, '');
    for (const match of plain.matchAll(/\b(Plan(?: only)?|Ask first|Auto-edit|Full access|asks first)\b/g)) {
        const before = plain.slice(0, match.index);
        const after = plain.slice((match.index ?? 0) + match[0].length);
        if (/^\s+(?:runs|run|refuses|refuse)\b/.test(after) || /\b(?:runs?|refused|refuses)\s+(?:(?:it|them|both)\s+)?in\s+$/.test(before)) continue;
        for (const mode of match[1] === 'asks first' ? (['ask_first', 'auto_edit'] as const) : [modeNamed(match[1])]) if (mode !== null) named.add(mode);
    }
    return named.size === 0 ? null : everyMode.filter((mode) => named.has(mode));
}

function modeNamed(words: string | undefined): ChatMode | null {
    if (words === undefined) return null;
    if (words.startsWith('Plan')) return 'plan_only';
    return words === 'Ask first' ? 'ask_first' : words === 'Auto-edit' ? 'auto_edit' : words === 'Full access' ? 'full_access' : null;
}

/** The side of the floor words name: from 2.1.322 on, older than it, or both where they name neither. */
function floorsIn(words: string): readonly boolean[] {
    if (/\bolder\b/.test(words)) return [false];
    if (/2\.1\.322 on|floor of Full access on/.test(words)) return [true];
    return [false, true];
}

/**
 * The promises whose modes are named before them, in the lead of their list or earlier in their rule, rather than in
 * their own clause: the clause's words, and the words before it in the same section that name its modes. And the clauses
 * that name a verb they promise no card for, beside the card they promise for something else (`besides`).
 */
const scopedBefore: readonly { file: string; says: string; modes?: string; besides?: readonly string[] }[] = [
    { file: 'docs/desktop.md', says: '**Every `jason` command runs with no card but these,**', modes: 'From Claude Code 2.1.322 on, a turn in Ask first or Auto-edit' },
    { file: 'docs/desktop.md', says: '`jason profile create` and `jason profile update` keep a card', modes: 'From Claude Code 2.1.322 on, a turn in Ask first or Auto-edit' },
    { file: 'docs/desktop.md', says: 'Every other command, `jason doctor`', modes: "The list is Ask first's and Auto-edit's on a Claude Code older than 2.1.322" },
    { file: 'docs/desktop.md', says: 'which writes its bundle to any path and so asks every time', modes: "The list is Ask first's and Auto-edit's on a Claude Code older than 2.1.322" },
    { file: 'desktop/README.md', says: 'every `jason` verb runs with no card but the forms of `askingCardedForms`', modes: '**Ask first** is chosen from the menu' },
    { file: 'desktop/README.md', says: '`profile create` and `profile update` keep a card', modes: '**Ask first** is chosen from the menu' },
    // The acts of the person's word run with no card, and `reply record` is the mode's; the card is the carded forms'.
    { file: 'desktop/README.md', says: '`reply record` (`cardedVerbs`) leaves the allow list', besides: ['preference set', 'reply record'] },
    { file: 'desktop/chat-instructions.md', says: 'Any other verb that changes the installation runs with no card in its plain form', modes: 'Where this mode asks first' },
    { file: 'desktop/chat-instructions.md', says: '`jason profile create` and `jason profile update` keep a card', modes: 'Where this mode asks first' },
];

/**
 * The commands that name the verb in the forms the clause promises a card for: one with each option that cards the verb
 * (`askingCardedForms`) the clause names in code, in a span of its own or inside the one that names the verb, and the plain form where it names none, which from Claude Code 2.1.322
 * on runs with no card for a verb that keeps one only with such an option.
 */
function formsOf(verb: string, clause: string): string[] {
    const options = askingCardedForms.find((form) => form.verb === verb)?.options ?? [];
    // An option is named in a code span of its own or among the words of the span that names the verb.
    const written = new Set([...clause.matchAll(/`([^`]+)`/g)].flatMap((span) => [(span[1] ?? '').trim(), ...(span[1] ?? '').trim().split(/\s+/)]));
    const named = options.filter((option) => written.has(option));
    return named.length === 0 ? [`jason ${verb} reply`] : named.map((option) => `jason ${verb} reply ${option} x`);
}

/**
 * Each promise of a card for a jason verb in the pages that the chat does not keep, one line each, in every mode the
 * promise names, on both sides of the floor unless it names one, and on every system. The promises of `scopedBefore`
 * the pages hold are added to `used`.
 */
async function unkept(pages: readonly { file: string; text: string }[], used: Set<string>): Promise<string[]> {
    const wrong: string[] = [];
    for (const { file, text } of pages) {
        const whole = flat(text);
        let carry: { modes: readonly ChatMode[]; floors: readonly boolean[] } | null = null;
        for (const { clause, at, joined } of clauses(whole)) {
            if (!promising.test(clause)) {
                if (!(joined && carry !== null)) {
                    carry = null;
                    continue;
                }
                const held = carry;
                for (const command of verbsIn(clause).flatMap((verb) => formsOf(verb, clause))) {
                    for (const turn of turns.filter((each) => held.modes.includes(each.mode) && (each.mode === 'plan_only' || each.mode === 'full_access' || held.floors.includes(each.hooked)))) {
                        for (const platform of platforms) {
                            const outcome = await outcomeOf(turn, platform, 'Bash', command);
                            if (outcome.said !== 'card') {
                                wrong.push(`${file} promises a card for \`${command}\` in ${turn.name}, where the chat ${said(outcome)} (${platform}): "${clause}"`);
                                break;
                            }
                        }
                    }
                }
                continue;
            }
            carry = null;
            const scoped = scopedBefore.find((each) => each.file === file && clause.includes(each.says));
            if (scoped !== undefined) used.add(`${file}: ${scoped.says}`);
            const verbs = verbsIn(clause).filter((verb) => !(scoped?.besides ?? []).includes(verb));
            if (verbs.length === 0) continue;
            let words = clause;
            if (scoped?.modes !== undefined) {
                const lead = whole.lastIndexOf(scoped.modes, at);
                if (lead === -1 || whole.slice(lead, at).includes(section)) {
                    wrong.push(`${file}: the words "${scoped.modes}" that name the modes of "${scoped.says}" are not before it in its section`);
                    continue;
                }
                words = scoped.modes;
            }
            // A clause that says always or every mode promises it there, whatever the words before it say.
            const modes = modesIn(/\b(?:always|every mode|in all modes)\b/.test(clause) ? clause : words) ?? everyMode;
            const floors = floorsIn(words);
            if (clause.includes(': ')) carry = { modes, floors };
            for (const command of verbs.flatMap((verb) => formsOf(verb, clause))) {
                for (const turn of turns.filter((each) => modes.includes(each.mode) && (each.mode === 'plan_only' || each.mode === 'full_access' || floors.includes(each.hooked)))) {
                    for (const platform of platforms) {
                        const outcome = await outcomeOf(turn, platform, 'Bash', command);
                        if (outcome.said !== 'card') {
                            wrong.push(`${file} promises a card for \`${command}\` in ${turn.name}, where the chat ${said(outcome)} (${platform}): "${clause}"`);
                            break;
                        }
                    }
                }
            }
        }
    }
    return wrong;
}

test('every card the release\'s notes, the desktop\'s page, its README and the chat\'s instructions promise for a jason verb is one the chat shows, in every mode the promise names: none in Plan only or Full access, where the chat shows none of its own', async () => {
    const used = new Set<string>();
    const wrong = await unkept(texts, used);
    for (const scoped of scopedBefore) {
        if (!used.has(`${scoped.file}: ${scoped.says}`)) wrong.push(`${scoped.file} no longer holds a promise that says "${scoped.says}": take it out of scopedBefore`);
    }
    assert.deepEqual(wrong, []);
});

/** What a sentence alone, as a page would say it, promises that the chat does not keep. */
const unkeptIn = (sentence: string) => unkept([{ file: 'a page', text: sentence }], new Set());

test('the guard reads a card promised in each of its phrasings: each sentence promising one where the chat shows none is red', async () => {
    // Full access shows no card of its own and Plan only refuses one, so each of these says what the chat does not do.
    const promises = [
        'In Full access `jason plugin remove` is a card.',
        'In Full access `jason plugin remove` stays a card.',
        'In Full access `jason plugin remove` keeps a card.',
        'In Full access `jason plugin remove` keeps one.',
        'In Full access `jason plugin remove` waits as a card.',
        'In Full access every command runs with no card but `jason plugin remove`.',
        'In Full access `jason plugin remove` gets a card.',
        'In Full access, Jason shows a card before `jason plugin remove` runs.',
        'In Full access Jason shows the person each of these first: `jason plugin remove`.',
        'In Full access Jason shows you `jason plugin remove` first.',
        'In Full access `jason plugin remove` is shown to you first.',
        'In Full access too Jason asks the person before `jason plugin remove` runs.',
        'In Full access `jason plugin remove` asks every time.',
        'In Full access a card asks you about `jason plugin remove`.',
        'A card comes for `plugin remove` in every mode.',
        'Plan only refuses both, and in Full access `plugin remove` still needs your yes on a card.',
    ];
    const missed: string[] = [];
    for (const sentence of promises) if ((await unkeptIn(sentence)).length === 0) missed.push(sentence);
    assert.deepEqual(missed, []);
});

test('a verb that keeps a card only in a form naming another source is held to the form its clause names: its plain form where the clause names no such option, each named option where it does', async () => {
    // From Claude Code 2.1.322 on the plain form, which takes the release's own, runs with no card in Ask first and
    // Auto-edit, so a card promised for it there is red; one promised for a form with its option is kept.
    const unkeptPromises = [
        'On Claude Code, Ask first and Auto-edit show `plugin install` as a card.',
        'From Claude Code 2.1.322 on, in Ask first, `jason skills update` is a card.',
        // `--retire` is the option of `install` alone: `ui install` is named in its plain form.
        'From Claude Code 2.1.322 on, in Ask first, `jason ui install` and `jason install` with `--retire` are a card.',
    ];
    const missed: string[] = [];
    for (const sentence of unkeptPromises) if ((await unkeptIn(sentence)).length === 0) missed.push(sentence);
    assert.deepEqual(missed, []);
    const kept = [
        'On Claude Code, Ask first and Auto-edit show `plugin install` with `--feed` or `--replace` as a card.',
        'From Claude Code 2.1.322 on, in Ask first, `jason skills update` with `--source`, `--feed`, `--root` or `--ref` is a card.',
        'Ask first keeps a card for `jason profile create` with `--program`, `--cli-command` or `--file`.',
        // An option written inside the span that names the verb is the form the clause promises.
        'From Claude Code 2.1.322 on, in Ask first, `jason profile create --program x` keeps a card.',
    ];
    for (const sentence of kept) assert.deepEqual(await unkeptIn(sentence), [], sentence);
});

test('the items of a list that follow a semicolon are held to the card the clause that opens the list promises', async () => {
    // The first clause of each says a card is kept and ends in a colon; its items follow, split at semicolons, and carry
    // that promise. From Claude Code 2.1.322 on, in Ask first, the plain form of `ui install` and of `update apply` runs
    // with no card, and `plugin search` keeps none in any form.
    const unkeptLists = [
        'From Claude Code 2.1.322 on, in Ask first, these keep a card: `jason plugin remove`; `jason ui install`.',
        'From Claude Code 2.1.322 on, in Ask first, these keep a card: `jason plugin remove`; `jason update apply`; `jason ui install` with `--feed`.',
        'From Claude Code 2.1.322 on, in Ask first, these keep a card: `jason plugin remove`; `jason ui install` with `--human`.',
        'From Claude Code 2.1.322 on, in Ask first, these keep a card: `jason plugin remove`; `jason plugin search` with `--feed`.',
        'In Full access, these keep a card: `jason plugin remove`; `jason plugin grant`.',
    ];
    const missed: string[] = [];
    for (const sentence of unkeptLists) if ((await unkeptIn(sentence)).length === 0) missed.push(sentence);
    assert.deepEqual(missed, []);
    const keptList = 'From Claude Code 2.1.322 on, in Ask first, these keep a card: `jason plugin remove`; `jason ui install` with `--feed`; `jason update apply` with `--version` or `--feed`; and `jason install` with `--retire`.';
    assert.deepEqual(await unkeptIn(keptList), [], keptList);
    // The list ends with its sentence: a clause after it promises nothing of its own.
    const later = 'From Claude Code 2.1.322 on, in Ask first, these keep a card: `jason plugin remove`; `jason plugin grant`. Then `jason ui install` runs with no card.';
    assert.deepEqual(await unkeptIn(later), [], later);
});

test('a card promised for a list item the pages hold in its plain form, or in an option no card is for, is red in the pages themselves', async () => {
    // Each edit makes one list item of the real pages promise what the chat does not keep; it is found where it stands.
    const edits: { file: string; from: string; to: string }[] = [
        { file: 'desktop/chat-instructions.md', from: '`jason ui install` with `--feed`;', to: '`jason ui install` with `--human`;' },
        { file: 'desktop/chat-instructions.md', from: '`jason ui install` with `--feed`;', to: '`jason ui install` with `--feed`; `jason plugin search` with `--feed`;' },
        { file: 'docs/desktop.md', from: '`jason ui install` with `--feed`;', to: '`jason ui install`;' },
        { file: 'docs/desktop.md', from: '`jason update apply` with `--version` or `--feed`;', to: '`jason update apply`;' },
    ];
    for (const edit of edits) {
        const page = texts.find((each) => each.file === edit.file);
        assert.ok(page !== undefined && page.text.includes(edit.from), `${edit.file} no longer holds "${edit.from}": change this test with it`);
        const mutated = texts.map((each) => (each === page ? { file: each.file, text: each.text.replace(edit.from, edit.to) } : each));
        const wrong = await unkept(mutated, new Set());
        assert.notDeepEqual(wrong, [], `${edit.file}: "${edit.from}" as "${edit.to}" is not red`);
    }
});

// The rule the texts state for `jason plugin remove` and for a jason that names no verb of the CLI.

/** `jason plugin remove` in every form an agent may write it: its options anywhere, its words spelled otherwise, wrapped, in a compound, by a path, after an assignment. */
const removals = [
    'jason plugin remove telegram',
    'jason plugin remove telegram --human',
    'jason plugin remove --human telegram',
    "jason plugin remove telegram --actor human:someone --reason 'asked'",
    'jason plugin --human remove telegram',
    'jason PLUGIN Remove telegram',
    'jason plugin   remove telegram',
    'jason plugin rem\\ove telegram',
    "jason plugin 'remove' telegram",
    'jason plugin remove -- telegram',
    "bash -c 'jason plugin remove telegram'",
    'sh -c "jason plugin remove telegram"',
    "pwsh -Command 'jason plugin remove telegram'",
    'cmd /c jason plugin remove telegram',
    'jason status && jason plugin remove telegram',
    'jason plugin list; jason plugin remove telegram',
    'echo y | jason plugin remove telegram',
    'jason plugin remove telegram | head -n 5',
    'jason plugin list --human && jason plugin remove telegram --human',
    '( jason plugin remove telegram )',
    '{ jason plugin remove telegram; }',
    'for p in telegram; do jason plugin remove $p; done',
    'timeout 60 jason plugin remove telegram',
    'command jason plugin remove telegram',
    'exec jason plugin remove telegram',
    'echo telegram | xargs jason plugin remove',
    "bash <<'X'\njason plugin remove telegram\nX",
    'jason plugin remove `echo telegram`',
    '/usr/local/bin/jason plugin remove telegram',
    "'C:/Program Files/Jason/jason.exe' plugin remove telegram",
    'jason.exe plugin remove telegram',
    'FOO=1 jason plugin remove telegram',
    'env FOO=1 jason plugin remove telegram',
    'NO_COLOR=1 jason plugin remove telegram --human',
];

/** A jason whose words name no verb of the CLI's tree, as a newer CLI's verb would be to this desktop, plain and in the forms above. */
const unknown = [
    'jason frobnicate',
    'jason plugin frobnicate telegram',
    'jason campaign frobnicate cmp_1',
    'jason frobnicate --human',
    'jason status && jason frobnicate',
    "bash -c 'jason frobnicate'",
    'FOO=1 jason frobnicate',
];

/** The PowerShell tool, which only Full access keeps. */
const powerShell = ['jason plugin remove telegram', "& 'C:\\Program Files\\Jason\\jason.exe' plugin remove telegram", '$env:FOO=1; jason plugin remove telegram', 'jason frobnicate'];

test('jason plugin remove, in every form, and a jason that names no verb of the CLI are refused in Plan only, a card in Ask first and Auto-edit on either side of the floor that "Allow for this chat" never covers, and run with no card in Full access', async () => {
    // No allow rule of the host's lets either run before the desktop is asked: neither is on a list Claude Code is given.
    for (const mode of everyMode) {
        const fenced = modeFence(fence, mode);
        for (const verb of [...fenced.allowed, ...fenced.reads]) assert.ok(!['plugin remove', 'frobnicate', 'plugin frobnicate', 'campaign frobnicate'].includes(verb), `${mode}: ${verb}`);
    }
    assert.ok(fence.commands.includes('plugin remove'), 'Plan only refuses plugin remove at the host too');
    const wrong: string[] = [];
    for (const platform of platforms) {
        for (const turn of turns) {
            for (const command of [...removals, ...unknown]) {
                const outcome = await outcomeOf(turn, platform, 'Bash', command);
                const right = turn.mode === 'plan_only' ? outcome.said === 'refused' : turn.mode === 'full_access' ? outcome.said === 'runs' : outcome.said === 'card' && outcome.remember === null;
                if (!right) wrong.push(`${turn.name} (${platform}): ${command}: ${said(outcome)}${outcome.said === 'card' && outcome.remember !== null ? `, "Allow for this chat" offered for ${outcome.remember}` : ''}`);
            }
        }
        for (const command of powerShell) {
            const outcome = await outcomeOf(turns.at(-1) as Turn, platform, 'PowerShell', command);
            if (outcome.said !== 'runs') wrong.push(`Full access (${platform}), PowerShell: ${command}: ${said(outcome)}`);
        }
    }
    assert.deepEqual(wrong, []);
});
