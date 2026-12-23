// The conversations' records on disk: written beside their names and renamed over them, never followed through a link,
// bounded by dropping the oldest entries, and a file that is not a record left as it was.

import assert from 'node:assert/strict';
import { lstatSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import {
    bounded,
    conversationIdShape,
    ConversationUnwritten,
    cutMark,
    keptTextLimit,
    memoryGivenTo,
    newConversationId,
    noteMemoryGiven,
    parseConversation,
    readConversations,
    recordShape,
    recordLimit,
    removeConversation,
    serialize,
    writeConversation,
    type Conversation,
} from '../src/chat-conversations.ts';

function folderOf(t: { after(fn: () => void): void }): { root: string; folder: string } {
    const root = mkdtempSync(join(tmpdir(), 'jason-conversations-'));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    return { root, folder: join(root, 'conversations') };
}

const record = (fields: Partial<Conversation> = {}): Conversation => ({
    id: newConversationId(),
    campaign_id: null,
    title: 'New chat',
    created_at: '2026-11-11T10:00:00.000Z',
    updated_at: '2026-11-11T10:00:00.000Z',
    sessions: {},
    entries: [],
    dropped: 0,
    ...fields,
});

test('a conversation id is conv_ and 26 Crockford characters, the moment first, so ids sort as they were made', () => {
    const early = newConversationId(1_700_000_000_000, Buffer.alloc(10, 0xff));
    const late = newConversationId(1_700_000_000_001, Buffer.alloc(10, 0));
    assert.match(early, conversationIdShape);
    assert.match(late, conversationIdShape);
    assert.ok(early < late);
    assert.notEqual(newConversationId(), newConversationId());
});

test('a record is written and read back field for field, and nothing is left beside it', (t) => {
    const { folder } = folderOf(t);
    const kept = record({
        campaign_id: 'cmp_01ABC',
        title: 'Spring',
        sessions: { claude: 'stub-session-1', codex: '0199a213-81c0-7800-8aa1-bbab2a035a53' },
        entries: [
            { kind: 'user', text: 'Which campaigns wait on me?' },
            { kind: 'step', text: 'Ran a jason command', detail: 'jason campaign list' },
            { kind: 'step', text: 'Read its task list' },
            { kind: 'permission', title: 'Run a command', detail: 'git status', answer: 'deny' },
            { kind: 'permission', title: 'Read a file', detail: '/x', answer: null },
            { kind: 'text', text: '<b>not markup</b>' },
            { kind: 'error', text: 'Claude Code stopped.' },
        ],
    });
    writeConversation(folder, kept);
    assert.deepEqual(readdirSync(folder), [`${kept.id}.json`]);
    assert.deepEqual(readConversations(folder), { kept: [kept], unreadable: 0, listed: true, unstamped: [] });
    if (process.platform !== 'win32') assert.equal(statSync(join(folder, `${kept.id}.json`)).mode & 0o777, 0o600, 'readable by this account alone');
});

test('a second write is a new file renamed over the name, never a write into the old one', (t) => {
    const { folder } = folderOf(t);
    const kept = record();
    writeConversation(folder, kept);
    const before = statSync(join(folder, `${kept.id}.json`), { bigint: true });
    writeConversation(folder, { ...kept, title: 'Renamed' });
    assert.notEqual(statSync(join(folder, `${kept.id}.json`), { bigint: true }).ino, before.ino);
    assert.equal(readConversations(folder).kept[0]?.title, 'Renamed');
    assert.deepEqual(readdirSync(folder), [`${kept.id}.json`]);
});

test('a link at a record\'s name is replaced by a regular file, and what it named is left as it was', (t) => {
    const { root, folder } = folderOf(t);
    mkdirSync(folder);
    const kept = record();
    const elsewhere = join(root, 'someone-else.json');
    writeFileSync(elsewhere, 'not the desktop\'s\n');
    try {
        symlinkSync(elsewhere, join(folder, `${kept.id}.json`), 'file');
    } catch (error) {
        t.skip(`this platform made no link here (${(error as NodeJS.ErrnoException).code})`);
        return;
    }
    assert.deepEqual(readConversations(folder), { kept: [], unreadable: 1, listed: true, unstamped: [] }, 'a link is never read as a record');
    writeConversation(folder, kept);
    assert.ok(lstatSync(join(folder, `${kept.id}.json`)).isFile());
    assert.equal(readFileSync(elsewhere, 'utf8'), 'not the desktop\'s\n');
    removeConversation(folder, kept.id);
    assert.deepEqual(readdirSync(folder), []);
    assert.equal(readFileSync(elsewhere, 'utf8'), 'not the desktop\'s\n');
});

test('a conversations folder that is a link to another folder is refused, and nothing is written there', (t) => {
    const { root, folder } = folderOf(t);
    const elsewhere = join(root, 'harness');
    mkdirSync(elsewhere);
    symlinkSync(elsewhere, folder, 'junction');
    assert.throws(() => writeConversation(folder, record()), (error) => error instanceof ConversationUnwritten && error.code === 'ENOTDIR');
    assert.deepEqual(readdirSync(elsewhere), []);
    assert.deepEqual(readConversations(folder), { kept: [], unreadable: 0, listed: false, unstamped: [] }, 'nor is it read, nor listed');
});

test('a conversations folder that is not there, or is no folder, is not listed: nothing in it is known, so no folder is said to be no record\'s', (t) => {
    const { folder } = folderOf(t);
    assert.deepEqual(readConversations(folder), { kept: [], unreadable: 0, listed: false, unstamped: [] }, 'not there');
    writeFileSync(folder, 'not a folder');
    assert.deepEqual(readConversations(folder), { kept: [], unreadable: 0, listed: false, unstamped: [] }, 'a file');
    rmSync(folder);
    mkdirSync(folder);
    assert.deepEqual(readConversations(folder), { kept: [], unreadable: 0, listed: true, unstamped: [] }, 'an empty folder is listed, with nothing in it');
});

test('a file that is not a record is counted, never read as one, and left byte for byte as it was', (t) => {
    const { folder } = folderOf(t);
    mkdirSync(folder);
    const good = record();
    writeConversation(folder, good);
    const other = newConversationId();
    const planted: Record<string, string> = {
        [`${newConversationId()}.json`]: '{ not json',
        [`${other}.json`]: serialize({ ...record(), id: newConversationId() }),
        [`${newConversationId()}.json`]: serialize({ ...record(), entries: [{ kind: 'user' } as never] }),
        [`${newConversationId()}.json`]: JSON.stringify({ ...record(), campaign_id: '../cmp_1' }),
        [`${newConversationId()}.json`]: JSON.stringify({ ...record(), sessions: { '../claude': 'ses-1' } }),
        'notes.txt': 'not a record, and not counted',
    };
    for (const [name, text] of Object.entries(planted)) writeFileSync(join(folder, name), text);
    assert.deepEqual(readConversations(folder), { kept: [good], unreadable: 5, listed: true, unstamped: [] });
    for (const [name, text] of Object.entries(planted)) assert.equal(readFileSync(join(folder, name), 'utf8'), text, name);
});

test('a record within the bound is kept whole, and one over it drops its oldest entries and counts them', () => {
    const small = record({ entries: [{ kind: 'user', text: 'hello' }] });
    assert.equal(bounded(small), small);
    const big = 'x'.repeat(100_000);
    const entries = Array.from({ length: 30 }, (_, i) => ({ kind: 'text' as const, text: `${i} ${big}` }));
    const kept = bounded(record({ entries, dropped: 3 }));
    assert.ok(Buffer.byteLength(serialize(kept), 'utf8') <= recordLimit);
    assert.ok(kept.entries.length < 30 && kept.entries.length >= 19, String(kept.entries.length));
    assert.equal(kept.dropped, 3 + 30 - kept.entries.length);
    const newest = kept.entries.at(-1);
    assert.ok(newest?.kind === 'text' && newest.text.startsWith('29 '), 'the newest stays');
});

test('an entry too large is cut to fit, keeping its end after the desktop\'s mark, and the newest entries always stay', () => {
    const bytes = (value: string) => Buffer.byteLength(value, 'utf8');
    const cut = (text: string, end: string) => text.startsWith(cutMark) && text.endsWith(end) && bytes(JSON.stringify(text)) <= keptTextLimit;
    const older = [{ kind: 'user' as const, text: 'First' }, { kind: 'text' as const, text: 'An answer' }];
    // Over the bound by itself: as one character a byte, as three bytes a character, and as characters JSON writes twice.
    for (const text of ['y'.repeat(recordLimit) + 'END', '字'.repeat(700_000) + 'END', '"\\'.repeat(500_000) + 'END']) {
        const kept = bounded(record({ entries: [...older, { kind: 'user', text }] }));
        assert.ok(bytes(serialize(kept)) <= recordLimit);
        assert.equal(kept.dropped, 0, 'nothing older goes for one large entry');
        assert.deepEqual(kept.entries.slice(0, 2), older);
        const last = kept.entries.at(-1);
        assert.ok(last?.kind === 'user' && cut(last.text, 'END'), 'cut to fit, its end kept after the mark');
    }
    const step = bounded(record({ entries: [{ kind: 'step', text: 'Ran a command', detail: 'z'.repeat(recordLimit) + 'END' }] })).entries[0];
    assert.ok(step?.kind === 'step' && step.text === 'Ran a command' && cut(step.detail ?? '', 'END'), 'a step\'s detail too');
    const card = bounded(record({ entries: [{ kind: 'permission', title: 'Run a command', detail: 'c'.repeat(recordLimit) + 'END', answer: 'deny' }] })).entries[0];
    assert.ok(card?.kind === 'permission' && card.answer === 'deny' && cut(card.detail, 'END'), 'and a card\'s');
    // Many large entries: each is cut, the oldest go to keep the whole within the bound, and the newest stay.
    const many = bounded(record({ entries: Array.from({ length: 40 }, (_, i) => ({ kind: 'text' as const, text: `${'w'.repeat(recordLimit / 4)} ${i}` })) }));
    assert.ok(bytes(serialize(many)) <= recordLimit);
    assert.ok(many.entries.length >= 8, String(many.entries.length));
    assert.equal(many.dropped, 40 - many.entries.length);
    const newest = many.entries.at(-1);
    assert.ok(newest?.kind === 'text' && cut(newest.text, ' 39'));
    assert.equal(bounded(record({ entries: [{ kind: 'user', text: 'small' }] })).entries[0]?.kind, 'user');
});

test('an entry of a kind this desktop does not know is skipped and counted as dropped, and the rest of the record is kept', () => {
    const kept = record({ dropped: 2, entries: [{ kind: 'user', text: 'Hello' }, { kind: 'chart', series: [1, 2] } as never, { kind: 'text', text: 'Hi' }, { kind: 'later' } as never] });
    const read = parseConversation(serialize(kept), kept.id);
    assert.deepEqual(read?.entries, [{ kind: 'user', text: 'Hello' }, { kind: 'text', text: 'Hi' }]);
    assert.equal(read?.dropped, 4);
    // A known kind that is malformed is no record of this desktop's, nor is an entry with no kind or one that is no object.
    for (const bad of [{ kind: 'user' }, { kind: 'user', text: 3 }, { text: 'no kind' }, { kind: 7 }, 'text', null]) {
        const planted = record({ entries: [bad as never] });
        assert.equal(parseConversation(serialize(planted), planted.id), null, JSON.stringify(bad));
    }
});

test('a session that does not begin with a letter or a digit is read as no session for that host, and the record is kept', () => {
    const kept = record({ sessions: { claude: '--dangerously-skip-permissions', codex: '0199a213-81c0-7800-8aa1-bbab2a035a53', other: '-x', more: 'a b', dot: '.x' } });
    const read = parseConversation(serialize(kept), kept.id);
    assert.deepEqual(read, { ...kept, sessions: { codex: '0199a213-81c0-7800-8aa1-bbab2a035a53' } });
});

test('the host, model and effort chosen last are kept with the record and read back; one out of shape is read as none, and the record kept', () => {
    const kept = record({ chosen: { host: 'codex', model: 'gpt-6.1-sol', effort: 'high' } });
    assert.deepEqual(parseConversation(serialize(kept), kept.id), kept);
    const plain = record({ chosen: { host: 'claude', model: null, effort: null } });
    assert.deepEqual(parseConversation(serialize(plain), plain.id), plain);
    // A name DeepSeek retired is read as the one its page gives now.
    const retired = record({ chosen: { host: 'deepseek', model: 'deepseek-v4-flash', effort: 'max' } });
    assert.deepEqual(parseConversation(serialize(retired), retired.id)?.chosen, { host: 'deepseek', model: 'deepseek-flash', effort: 'max' });
    for (const chosen of [
        { host: 'claude', model: '--yolo', effort: null },
        { host: 'claude', model: 'opus', effort: 'ultracode' },
        { host: '../x', model: null, effort: null },
        { host: 'claude', model: 7, effort: null },
        'opus',
        null,
    ]) {
        const text = JSON.stringify({ ...JSON.parse(serialize(record())), chosen });
        const id = (JSON.parse(text) as { id: string }).id;
        const read = parseConversation(text, id);
        assert.ok(read !== null, JSON.stringify(chosen));
        assert.equal(read?.chosen, undefined, JSON.stringify(chosen));
    }
});

test('a record whose id is not its file\'s name, or not a conversation id, is not read', () => {
    const kept = record();
    assert.deepEqual(parseConversation(serialize(kept), kept.id), kept);
    assert.equal(parseConversation(serialize(kept), newConversationId()), null);
    assert.equal(parseConversation(serialize({ ...kept, id: 'conv_../../x' }), 'conv_../../x'), null);
    assert.throws(() => writeConversation(tmpdir(), { ...kept, id: '../escape' }), ConversationUnwritten);
});

test('every record this desktop writes carries its shape last; one read with no shape, as an earlier desktop writes it, is read all the same and named among those with none', (t) => {
    const { folder } = folderOf(t);
    const kept = record();
    writeConversation(folder, kept);
    const written = JSON.parse(readFileSync(join(folder, `${kept.id}.json`), 'utf8')) as Record<string, unknown>;
    assert.equal(written.shape, recordShape);
    assert.equal(Object.keys(written).at(-1), 'shape');
    assert.deepEqual(parseConversation(serialize(kept), kept.id), kept, 'the shape is the file\'s, never a field of the conversation');
    const earlier = record();
    const without = JSON.parse(serialize(earlier)) as Record<string, unknown>;
    delete without.shape;
    writeFileSync(join(folder, `${earlier.id}.json`), JSON.stringify(without));
    // A later desktop's shape is a shape all the same; anything but a whole number is none.
    const later = record();
    writeFileSync(join(folder, `${later.id}.json`), JSON.stringify({ ...JSON.parse(serialize(later)), shape: recordShape + 1 }));
    const odd = record();
    writeFileSync(join(folder, `${odd.id}.json`), JSON.stringify({ ...JSON.parse(serialize(odd)), shape: '1' }));
    const read = readConversations(folder);
    assert.deepEqual(read.unstamped.sort(), [earlier.id, odd.id].sort());
    assert.equal(read.kept.length, 4);
    assert.equal(read.unreadable, 0);
});

test('a name a person gave is kept with its mark, and a record without the mark is one the desktop named', () => {
    const named = record({ title: 'Spring plan', named_by_person: true });
    const text = serialize(named);
    assert.deepEqual(Object.keys(JSON.parse(text) as object), ['id', 'campaign_id', 'title', 'named_by_person', 'created_at', 'updated_at', 'sessions', 'entries', 'dropped', 'shape']);
    assert.deepEqual(parseConversation(text, named.id), named);
    // A record an earlier desktop wrote carries no mark, and is written again without one.
    const plain = record({ title: 'Help me start' });
    assert.equal('named_by_person' in (JSON.parse(serialize(plain)) as object), false);
    assert.equal(parseConversation(serialize(plain), plain.id)?.named_by_person, undefined);
    // Anything but true is no mark.
    for (const value of [false, 'yes', 1, null]) {
        const planted = JSON.stringify({ ...JSON.parse(serialize(plain)), named_by_person: value });
        assert.equal(parseConversation(planted, plain.id)?.named_by_person, undefined, JSON.stringify(value));
    }
});

test('a chat begun from Start keeps its mark, and a record without it, one a desktop before the mark wrote among them, is the plain chat', () => {
    const begun = record({ from_start: true });
    const text = serialize(begun);
    assert.deepEqual(Object.keys(JSON.parse(text) as object), ['id', 'campaign_id', 'title', 'from_start', 'created_at', 'updated_at', 'sessions', 'entries', 'dropped', 'shape']);
    assert.deepEqual(parseConversation(text, begun.id), begun);
    // A record with no mark, as every record written before it was: the plain chat the Chats plus makes.
    const plain = record();
    assert.equal('from_start' in (JSON.parse(serialize(plain)) as object), false);
    assert.equal(parseConversation(serialize(plain), plain.id)?.from_start, undefined);
    // Anything but true is no mark; and a campaign's record, or the Feed's, takes none.
    for (const value of [false, 'yes', 1, null]) {
        const planted = JSON.stringify({ ...JSON.parse(serialize(plain)), from_start: value });
        assert.equal(parseConversation(planted, plain.id)?.from_start, undefined, JSON.stringify(value));
    }
    const handed = record({ campaign_id: 'cmp_01ABC' });
    assert.equal(parseConversation(JSON.stringify({ ...JSON.parse(serialize(handed)), from_start: true }), handed.id)?.from_start, undefined);
    const feed = record({ main: true });
    assert.equal(parseConversation(JSON.stringify({ ...JSON.parse(serialize(feed)), from_start: true }), feed.id)?.from_start, undefined);
});

test('a chat begun to find a plugin keeps its mark, and a record without it, or with Start\'s beside it, is no such chat', () => {
    const begun = record({ for_plugin: true });
    const text = serialize(begun);
    assert.deepEqual(Object.keys(JSON.parse(text) as object), ['id', 'campaign_id', 'title', 'for_plugin', 'created_at', 'updated_at', 'sessions', 'entries', 'dropped', 'shape']);
    assert.deepEqual(parseConversation(text, begun.id), begun);
    // A record with no mark, as every record written before it was, is the plain chat; anything but true is no mark.
    const plain = record();
    assert.equal('for_plugin' in (JSON.parse(serialize(plain)) as object), false);
    for (const value of [false, 'yes', 1, null]) {
        const planted = JSON.stringify({ ...JSON.parse(serialize(plain)), for_plugin: value });
        assert.equal(parseConversation(planted, plain.id)?.for_plugin, undefined, JSON.stringify(value));
    }
    // A campaign's record, or the Feed's, takes none.
    const handed = record({ campaign_id: 'cmp_01ABC' });
    assert.equal(parseConversation(JSON.stringify({ ...JSON.parse(serialize(handed)), for_plugin: true }), handed.id)?.for_plugin, undefined);
    assert.equal(serialize({ ...handed, for_plugin: true }), serialize(handed));
    const feed = record({ main: true });
    assert.equal(parseConversation(JSON.stringify({ ...JSON.parse(serialize(feed)), for_plugin: true }), feed.id)?.for_plugin, undefined);
    // A chat is begun in one place: a record written by hand with both marks keeps Start's, as it was read before this one.
    const both = parseConversation(JSON.stringify({ ...JSON.parse(serialize(plain)), from_start: true, for_plugin: true }), plain.id);
    assert.deepEqual([both?.from_start, both?.for_plugin], [true, undefined]);
});

test('a plan\'s mark on the agent\'s words is kept, read back only as true, and dropped when the words are cut to fit', () => {
    const kept = record({ entries: [{ kind: 'user', text: 'Plan the follow-ups' }, { kind: 'text', text: 'First, read the replies.', plan: true }] });
    assert.deepEqual(parseConversation(serialize(kept), kept.id), kept);
    // Any other value is no mark: the words stand as a plain answer, and the record is kept.
    for (const value of [false, 'true', 1, null, {}]) {
        const planted = record({ entries: [{ kind: 'text', text: 'Words', plan: value } as never] });
        assert.deepEqual(parseConversation(serialize(planted), planted.id)?.entries, [{ kind: 'text', text: 'Words' }], JSON.stringify(value));
    }
    // A plan cut to fit is no plan: the person would approve words they cannot read whole.
    const long = bounded(record({ entries: [{ kind: 'text', text: 'p'.repeat(recordLimit) + 'END', plan: true }] })).entries[0];
    assert.ok(long?.kind === 'text' && long.text.endsWith('END'));
    assert.equal(long.plan, undefined);
    const within = bounded(record({ entries: [{ kind: 'text', text: 'p'.repeat(keptTextLimit / 2), plan: true }] })).entries[0];
    assert.ok(within?.kind === 'text' && within.plan === true, 'a plan kept whole keeps its mark');
    // A desktop that knows no mark reads the words alone: the field is an extra one on a kind it takes.
    assert.equal(JSON.parse(serialize(kept)).entries[1].plan, true);
});

test('the moment the agent\'s words were kept is kept with them, read back only in the desktop\'s own shape, and kept when the words are cut to fit', () => {
    const at = '2026-10-16T09:05:00.000Z';
    const kept = record({ entries: [{ kind: 'user', text: 'Who sends?' }, { kind: 'text', text: 'From whom?', at }, { kind: 'text', text: 'A plan.', plan: true, at }] });
    assert.deepEqual(parseConversation(serialize(kept), kept.id), kept);
    // A record an earlier desktop wrote has none, and any other value is none: the words stand.
    for (const value of [undefined, '2026-10-16', '2026-10-16T09:05:00Z', '2026-13-45T99:99:99.000Z', 1, null, {}]) {
        const planted = record({ entries: [{ kind: 'text', text: 'Words', at: value } as never] });
        assert.deepEqual(parseConversation(serialize(planted), planted.id)?.entries, [{ kind: 'text', text: 'Words' }], JSON.stringify(value));
    }
    // A card at the end of words cut to fit survives the cut, and was asked at the moment it was.
    const long = bounded(record({ entries: [{ kind: 'text', text: 'p'.repeat(recordLimit) + 'END', at }] })).entries[0];
    assert.ok(long?.kind === 'text' && long.text.endsWith('END'));
    assert.equal(long.at, at);
});

test('a record keeps the digest of each memory file a host session was given, under that very session, and nothing out of shape', () => {
    const a = `sha256:${'a'.repeat(64)}`;
    const b = `sha256:${'b'.repeat(64)}`;
    const conversation = record({ sessions: { claude: 'stub-session-1', codex: 'thread-2' } });
    assert.equal(noteMemoryGiven(conversation, 'claude', 'stub-session-1', { client: a, campaign: b }), true);
    assert.equal(noteMemoryGiven(conversation, 'claude', 'stub-session-1', { client: a, campaign: b }), false, 'the same again changes nothing');
    const read = parseConversation(serialize(conversation), conversation.id);
    assert.deepEqual(read?.memory_given, { claude: { session: 'stub-session-1', files: { client: a, campaign: b } } });
    assert.deepEqual(memoryGivenTo(read!, 'claude', 'stub-session-1'), { client: a, campaign: b });
    assert.equal(memoryGivenTo(read!, 'claude', 'another-session'), null, 'another session was given nothing');
    assert.equal(memoryGivenTo(read!, 'claude', undefined), null, 'a new session was given nothing');
    assert.equal(memoryGivenTo(read!, 'codex', 'thread-2'), null);

    // A session the record no longer keeps, a host out of shape and a digest out of shape are nothing given.
    const raw = JSON.parse(serialize(conversation)) as Record<string, unknown>;
    raw.memory_given = {
        claude: { session: 'old-session', files: { client: a } },
        codex: { session: 'thread-2', files: { client: 'planted words', project: b, other: a } },
        'Bad Host': { session: 'thread-2', files: { client: a } },
    };
    assert.deepEqual(parseConversation(JSON.stringify(raw), conversation.id)?.memory_given, { codex: { session: 'thread-2', files: { project: b } } });
    raw.memory_given = 'planted';
    const plain = parseConversation(JSON.stringify(raw), conversation.id);
    assert.ok(plain !== null, 'a value out of shape is no reason to refuse the record');
    assert.equal(plain?.memory_given, undefined);
    assert.equal('memory_given' in JSON.parse(serialize(plain!)), false);
});
