// The acts on a Reply account's senders: each one verb of the Reply CLI, run by the main process on the person's click, behind
// the main process's own box where it changes something; a link the CLI makes goes to the system opener and nowhere else.

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { EventEmitter } from 'node:events';
import { test } from 'node:test';
import { loggedCli } from '../src/installation.ts';
import { fileLogger, type Logger } from '../src/log.ts';
import type { Programs } from '../src/programs.ts';
import { ProviderKeys } from '../src/providers.ts';
import {
    senderWords,
    actBox,
    askBox,
    boxEnds,
    belowMinimumSentence,
    isOpenableLink,
    isReplyId,
    linkedInNameProblem,
    otherRefusal,
    refusalOf,
    senderSentences as said,
    replyActLimitMs,
    type ReplyBox,
} from '../src/reply-senders.ts';
import {
    connectArguments,
    deleteArguments,
    limitsArguments,
    pendingArguments,
    readDailyLimit,
    readDone,
    readLink,
    readPending,
    readRevocation,
    readState,
    reconnectArguments,
    replyCliCodes,
    replyCliEnding,
    stateArguments,
    unblockArguments,
} from '../src/reply-cli-account.ts';
import { replyMinimumVersion } from '../src/setup-model.ts';
import { accountArguments } from '../src/accounts.ts';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { Setup } from '../src/setup.ts';
import { bench, fakeBox, memoryLog, snapshot, type Bench } from './harness.ts';
import { cliCodes, fixtureLinks, printed } from './reply-cli-account-fixture.ts';

// ---- The bench ------------------------------------------------------------------------------------------------------

/** The two accounts the stand-in lists: a mailbox and a LinkedIn account, made up. */
const listed = {
    STUB_REPLY_SIGNED_IN: 'yes',
    STUB_REPLY_ACCOUNTS_EMAIL: JSON.stringify([{ id: 12, channel: 'email', name: 'Made-up Sales', address: 'sales@example.test', reply_status: 'connected' }]),
    STUB_REPLY_ACCOUNTS_LINKEDIN: JSON.stringify([{ id: 34, channel: 'linkedin', name: 'Made-up Ada', address: '', reply_status: 'enabled' }]),
};
const print = (value: unknown) => JSON.stringify({ print: value });
const refused = (code: string, extra: Record<string, unknown> = {}) => JSON.stringify({ code, ...extra });
/** A run's own command, after the argument that names the account it acts as (`--profile <name>`). */
const bare = (args: readonly string[]): readonly string[] => {
    let rest = args;
    while (rest[0] === '--profile' && rest.length > 1) rest = rest.slice(2);
    return rest;
};
/** What a refusal said, read off an answer of either kind. */
const why = (answer: unknown) => answer as { refused?: string; offer?: string | null };

interface Harness {
    setup: Setup;
    boxes: ReplyBox[];
    opened: string[];
    /** The links written to the clipboard. */
    copied: string[];
    log: Logger & { lines: { level: string; name: string; fields: Record<string, unknown> }[] };
    /** The account verbs `reply` was started with, each its arguments. */
    verbs(): string[][];
}

function harness(
    b: Bench,
    options: {
        yes?: boolean | (() => boolean);
        open?: ((link: string) => Promise<void>) | null;
        copy?: null;
        confirm?: null;
        programs?: Programs;
        log?: Logger;
    } = {},
): Harness {
    const boxes: ReplyBox[] = [];
    const opened: string[] = [];
    const copied: string[] = [];
    const log = memoryLog();
    const yes = options.yes ?? true;
    const setup = new Setup({
        paths: b.paths,
        cli: loggedCli(b.cli, log),
        programs: options.programs ?? b.programs,
        ...(options.confirm === null
            ? {}
            : {
                  confirm: (box: ReplyBox) => {
                      boxes.push(box);
                      return Promise.resolve(typeof yes === 'function' ? yes() : yes);
                  },
              }),
        ...(options.open === null ? {} : { openLink: options.open ?? ((link: string) => (opened.push(link), Promise.resolve())) }),
        ...(options.copy === null ? {} : { copyLink: (link: string) => void copied.push(link) }),
        keys: new ProviderKeys(b.paths.providerKeys, fakeBox),
        environment: {},
        log: options.log ?? log,
        bundleVersion: '0.37.0',
        runtimeVersion: () => '0.37.0',
        settings: () => ({ feed: null, skillsDeployedFor: null, theme: null }),
    });
    const verbs = () =>
        b
            .record()
            .filter((entry) => entry.name === 'reply' && bare(entry.args)[0] === 'account' && bare(entry.args)[1] !== 'list' && bare(entry.args)[1] !== 'pending')
            .map((entry) => [...bare(entry.args)]);
    return { setup, boxes, opened, copied, log, verbs };
}

/** A harness whose card has read the list, as a person's click always follows one. */
async function listedHarness(t: Parameters<typeof bench>[0], env: Record<string, string>, options: Parameters<typeof harness>[1] = {}): Promise<Harness & { b: Bench }> {
    const b = bench(t, { programs: ['reply'], env: { ...listed, ...env } });
    const h = harness(b, options);
    await h.setup.status();
    return { ...h, b };
}

// ---- The CLI's contract, held to what the CLI's own tests print -----------------------------------------------------

test('each verb is started with its own arguments: a name as one argument, the force only when asked', () => {
    assert.deepEqual(connectArguments({ channel: 'linkedin', name: 'Made-up Ada' }), ['account', 'connect', '--channel', 'linkedin', '--name=Made-up Ada', '--json']);
    assert.deepEqual(connectArguments({ channel: 'linkedin', name: '--yes' }), ['account', 'connect', '--channel', 'linkedin', '--name=--yes', '--json'], 'a name is never read as an option');
    assert.deepEqual(connectArguments({ channel: 'email', provider: 'gmail' }), ['account', 'connect', '--channel', 'email', '--provider', 'gmail', '--json']);
    assert.deepEqual(connectArguments({ channel: 'email', provider: 'office365' }), ['account', 'connect', '--channel', 'email', '--provider', 'office365', '--json']);
    assert.deepEqual(reconnectArguments('email', '12'), ['account', 'reconnect', '12', '--channel', 'email', '--json']);
    assert.deepEqual(reconnectArguments('linkedin', '34'), ['account', 'reconnect', '34', '--channel', 'linkedin', '--json']);
    assert.deepEqual(pendingArguments('linkedin'), ['account', 'pending', '--channel', 'linkedin', '--json']);
    assert.deepEqual(limitsArguments('12'), ['account', 'limits', '12', '--channel', 'email', '--json']);
    assert.deepEqual(limitsArguments('12', 0), ['account', 'limits', '12', '--channel', 'email', '--daily', '0', '--json']);
    assert.deepEqual(stateArguments('pause', '34'), ['account', 'pause', '34', '--channel', 'linkedin', '--json']);
    assert.deepEqual(stateArguments('resume', '34'), ['account', 'resume', '34', '--channel', 'linkedin', '--json']);
    assert.deepEqual(unblockArguments('12'), ['account', 'unblock', '12', '--json']);
    assert.deepEqual(deleteArguments('email', '12', true), ['account', 'delete', '12', '--channel', 'email', '--yes', '--json'], 'never forced for email');
    assert.deepEqual(deleteArguments('linkedin', '34', false), ['account', 'delete', '34', '--channel', 'linkedin', '--yes', '--json']);
    assert.deepEqual(deleteArguments('linkedin', '34', true), ['account', 'delete', '34', '--channel', 'linkedin', '--yes', '--force', '--json']);
    // Each run names the account it acts as before the command: its profile, as one argument, and nothing else of the
    // account.
    assert.deepEqual(accountArguments({ type: 'reply', name: 'default' }), ['--profile', 'default']);
    assert.deepEqual(accountArguments({ type: 'reply', name: 'Made-up Ops' }), ['--profile', 'Made-up Ops']);
});

test('every act runs as the account it names, its profile before the verb and no team, a route’s among them; one that names none acts as the default account; a row of another account, or an account the read did not list, runs nothing', async (t) => {
    const folder = mkdtempSync(join(tmpdir(), 'jason-reply-world-'));
    t.after(() => rmSync(folder, { recursive: true, force: true }));
    const world = join(folder, 'world.json');
    const row = (id: number, channel: string, status: string) => ({ id, channel, name: `Made-up ${id}`, address: channel === 'email' ? `m${id}@example.test` : '', reply_status: status });
    writeFileSync(
        world,
        JSON.stringify({
            profiles: { outbound: { team_id: 9 } },
            credentials: { default: 'ada@example.test', outbound: 'bea@example.test' },
            seats: { 'ada@example.test': [3], 'bea@example.test': [5, 9] },
            lists: { 'ada@example.test#3': { email: [row(12, 'email', 'connected')] }, 'bea@example.test#9': { email: [row(56, 'email', 'disconnected')], linkedin: [row(78, 'linkedin', 'disabled'), row(79, 'linkedin', 'enabled')] } },
        }),
    );
    const env = {
        STUB_REPLY_WORLD: world,
        STUB_CAMPAIGN_ROUTES: JSON.stringify([{ campaign_id: 'cmp_1', default: { plugin_id: 'reply', binding: { profile: 'outbound', team_id: '9' }, binding_identity: null }, operations: {}, channels: {} }]),
        STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn),
        STUB_REPLY_ACCOUNT_RECONNECT: print(printed.reconnectEmail),
        STUB_REPLY_ACCOUNT_LIMITS: print(printed.limitsEmail),
        STUB_REPLY_ACCOUNT_PAUSE: print(printed.pause),
        STUB_REPLY_ACCOUNT_RESUME: print(printed.resume),
        STUB_REPLY_ACCOUNT_UNBLOCK: print(printed.unblock),
        STUB_REPLY_ACCOUNT_DELETE: print(printed.deleteLinkedIn),
    };
    const b = bench(t, { programs: ['reply'], env });
    const h = harness(b);
    await h.setup.status();
    const outbound = { type: 'reply', name: 'outbound' } as const;
    const from = b.record().length;
    await h.setup.replyConnect('linkedin', { name: 'Made-up Bea' }, outbound);
    await h.setup.replyConnect('email', { provider: 'gmail' }, outbound);
    await h.setup.replyReconnect('email', '56', {}, outbound);
    await h.setup.replyLimits('56', undefined, outbound);
    await h.setup.replyLimits('56', 40, outbound);
    await h.setup.replyResume('78', outbound);
    await h.setup.replyPause('79', outbound);
    await h.setup.replyUnblock('56', outbound);
    await h.setup.replyDelete('linkedin', '79', {}, outbound);
    const acts = b.record().slice(from).filter((entry) => entry.name === 'reply' && entry.args.includes('account'));
    assert.equal(acts.length, 9);
    for (const entry of acts) assert.deepEqual(entry.args.slice(0, 3), ['--profile', 'outbound', 'account'], entry.args.join(' '));
    // No account named, as a page of an earlier version asks: the default, here the profile default, by its rows alone.
    const unnamed = b.record().length;
    assert.deepEqual(await h.setup.replyUnblock('12'), { done: true });
    assert.deepEqual(b.record().slice(unnamed).filter((entry) => entry.name === 'reply').map((entry) => entry.args.slice(0, 3)), [['--profile', 'default', 'account']]);
    // A row is its own account's: ada's mailbox is no row of bea's, nor bea's of ada's; and an account the read did not
    // list, or a value of another shape, is refused before reply starts.
    const none = b.record().length;
    const no = (sentence: string) => ({ refused: sentence, code: null, offer: null, reread: false });
    assert.deepEqual(await h.setup.replyUnblock('12', outbound), no(said.badId));
    assert.deepEqual(await h.setup.replyUnblock('56'), no(said.badId));
    for (const named of [{ type: 'reply', name: 'outbound', team: '9' }, { type: 'reply', name: 'nobody' }, { type: 'reply', name: 'outbound', team: null }, { type: 'reply', name: 'outbound', extra: 1 }, 'outbound', null]) {
        assert.deepEqual(await h.setup.replyPause('79', named), no('That is not a Reply account the desktop listed.'), JSON.stringify(named));
        assert.deepEqual(await h.setup.replyConnect('email', { provider: 'gmail' }, named), no('That is not a Reply account the desktop listed.'), JSON.stringify(named));
    }
    assert.deepEqual(b.record().slice(none).filter((entry) => entry.name === 'reply'), []);
});

test('the prints the CLI’s own tests pin are read, and a print of any other shape is not', () => {
    const json = (value: unknown) => JSON.stringify(value);
    assert.deepEqual(readLink(json(printed.connectEmail)), { channel: 'email', link: fixtureLinks.emailConnect, expiresAt: '2026-11-18T12:00:00Z', pendingId: 50, kind: 'connect', linkKind: 'connection_link' });
    assert.deepEqual(readLink(json(printed.connectLinkedIn))?.pendingId, 51);
    assert.deepEqual(readLink(json(printed.reconnectEmail))?.kind, 'reconnect');
    assert.deepEqual(readLink(json(printed.reconnectLinkedIn))?.channel, 'linkedin');
    for (const bad of ['', 'not json', '[1]', json({ ...printed.connectLinkedIn, link: '' }), json({ ...printed.connectLinkedIn, kind: 'other' }), json({ ...printed.connectLinkedIn, link_kind: 'x' }), json({ ...printed.connectLinkedIn, link_kind: 'shared_page' }), json({ ...printed.connectLinkedIn, channel: 'sms' })]) {
        assert.equal(readLink(bad), null, bad);
    }
    assert.deepEqual(readPending(json(printed.pending)), [
        { channel: 'email', id: '50', name: 'Made-up mailbox', kind: 'connect', expiresAt: '2026-11-18T12:00:00Z', expired: false },
        { channel: 'email', id: '52', name: '', kind: 'reconnect', expiresAt: '2026-11-01T12:00:00Z', expired: true },
        { channel: 'linkedin', id: '7', name: 'Made-up LinkedIn', kind: 'connect', expiresAt: '2026-11-19T00:00:00Z', expired: false },
    ]);
    assert.deepEqual(readPending(json(printed.pendingUnsupported)), []);
    assert.equal(readPending(json({ items: 'no' })), null);
    assert.deepEqual(readDailyLimit(json(printed.limitsEmail)), { daily: 500 });
    assert.deepEqual(readDailyLimit(json({ ...printed.limitsEmail, limits: null })), { daily: null });
    assert.equal(readDailyLimit(json({ channel: 'email' })), null);
    assert.deepEqual(readState(json(printed.pause)), { status: 'inactive', changed: true });
    assert.deepEqual(readState(json(printed.pauseUnchanged)), { status: 'inactive', changed: false });
    assert.deepEqual(readState(json(printed.resume)), { status: 'active', changed: true });
    assert.equal(readState(json({ status: 'other' })), null);
    assert.equal(readDone(json(printed.unblock), 'unblocked'), true);
    assert.equal(readDone(json(printed.deleteEmail), 'deleted'), true);
    assert.equal(readDone(json(printed.deleteLinkedIn), 'deleted'), true);
    assert.equal(readDone(json({ deleted: 'yes' }), 'deleted'), false);
    // A sign-out the sign-in server did not confirm is read only from `"revoked": false` beside `logged_out`: an answer
    // of any other shape is never taken for one, so the card never says a sign-in may live on when the CLI did not say so.
    assert.equal(readRevocation(json(printed.logoutConfirmed)), 'confirmed');
    assert.equal(readRevocation(`${json(printed.logoutUnconfirmed)}\n`), 'unconfirmed');
    assert.equal(readRevocation(json(printed.logoutKey)), 'none');
    assert.equal(readRevocation(json(printed.logoutNothing)), 'none');
    for (const bad of ['', 'Logged out.', '[false]', json({ revoked: false }), json({ ...printed.logoutUnconfirmed, logged_out: 'yes' }), json({ ...printed.logoutUnconfirmed, revoked: 'false' }), json({ ...printed.logoutUnconfirmed, revoked: null })]) {
        assert.equal(readRevocation(bad), 'unread', bad);
    }
});

test('an ending is read from the exit and the code of the last JSON line on stderr, never from the CLI’s words', () => {
    const line = (code: unknown) => JSON.stringify({ error: { code, title: 'never read' } });
    assert.deepEqual(replyCliEnding({ exit: 0, stdout: '{}', stderr: '' }), { kind: 'done', stdout: '{}' });
    assert.deepEqual(replyCliEnding({ exit: 1, stdout: '', stderr: line('linkedin.account_in_use') }), { kind: 'refused', code: 'linkedin.account_in_use' });
    assert.deepEqual(replyCliEnding({ exit: 1, stdout: '', stderr: `a progress line\n${line('rate_limited')}\n` }), { kind: 'refused', code: 'rate_limited' });
    assert.deepEqual(replyCliEnding({ exit: 2, stdout: '', stderr: line('usage.confirm') }), { kind: 'refused', code: 'usage.confirm' });
    assert.deepEqual(replyCliEnding({ exit: 3, stdout: '', stderr: line('outcome.unknown') }), { kind: 'unknown' });
    for (const stderr of ['', 'error: unknown option', line(7), line('Not A Code'), line('x'.repeat(65)), line('a..b')]) {
        assert.deepEqual(replyCliEnding({ exit: 1, stdout: '', stderr }), { kind: 'refused', code: null }, stderr);
    }
    for (const exit of [-1, 4, 7]) assert.deepEqual(replyCliEnding({ exit, stdout: '', stderr: line('reply.refused') }), { kind: 'unreached' });
});

test('the codes the desktop acts on are the CLI’s', () => {
    const known = new Set<string>([...cliCodes.account, ...cliCodes.common]);
    for (const code of Object.values(replyCliCodes)) assert.ok(known.has(code), code);
});

// ---- What each code does ---------------------------------------------------------------------------------------------

test('each code the card acts on is handled as ruled, and every other code, known or not, is one sentence carrying it', () => {
    const connect = { verb: 'connect' as const, channel: 'email' as const, write: true };
    const remove = { verb: 'delete' as const, channel: 'linkedin' as const, write: true };
    const pause = { verb: 'pause' as const, channel: 'linkedin' as const, write: true };
    const code = (value: string) => ({ kind: 'refused' as const, code: value });
    // A Reply that makes no one-mailbox link: the plain refusal, which carries the code and offers nothing.
    for (const act of [connect, { ...connect, verb: 'reconnect' as const }, { ...connect, channel: 'linkedin' as const }]) {
        assert.deepEqual(refusalOf(code('email_link.not_available'), act), { refused: otherRefusal('email_link.not_available'), code: 'email_link.not_available', offer: null, reread: false });
    }
    assert.equal(otherRefusal('email_link.not_available'), 'Reply did not do it: the Reply CLI answered email_link.not_available.');
    // A signed-out LinkedIn account offers Reconnect.
    assert.deepEqual(refusalOf(code('linkedin.invalid_cookie'), pause), { refused: said.signedOut, code: 'linkedin.invalid_cookie', offer: 'reconnect', reread: false });
    assert.equal(refusalOf(code('linkedin.invalid_cookie'), remove).offer, 'reconnect');
    assert.equal(refusalOf(code('linkedin.invalid_cookie'), { ...pause, verb: 'reconnect' }).offer, null, 'a reconnect’s own refusal offers no second one');
    assert.equal(said.signedOut.includes('paused'), false, 'the sentence names no act');
    // A LinkedIn account in use offers the force, never on a forced delete.
    assert.deepEqual(refusalOf(code('linkedin.account_in_use'), remove), { refused: said.inUse, code: 'linkedin.account_in_use', offer: 'force', reread: false });
    assert.equal(refusalOf(code('linkedin.account_in_use'), { ...remove, force: true }).offer, null);
    // The list is read again, and nothing is repeated.
    for (const [value, sentence] of [
        ['outcome.unknown', said.outcomeUnknown],
        ['account.status_changed', said.stateChanged],
        ['account.status_unknown', said.stateUnknown],
        ['account.pause_unavailable', said.pauseUnavailable],
        ['email_account.not_found', said.accountGone],
        ['linkedin.account_not_found', said.accountGone],
    ] as const) {
        assert.deepEqual(refusalOf(code(value), pause), { refused: sentence, code: value, offer: null, reread: true }, value);
    }
    assert.deepEqual(refusalOf({ kind: 'unknown' }, remove), { refused: said.outcomeUnknown, code: 'outcome.unknown', offer: null, reread: true });
    // The plan's limits: a sentence, nothing offered.
    for (const [value, sentence] of [
        ['email_account.limit_reached', said.mailboxLimit],
        ['email_account.no_free_mailbox_slots', said.mailboxSeat],
        ['linkedin.account_limit_reached', said.linkedInLimit],
        ['access.feature_unavailable', said.notInPlan],
    ] as const) {
        assert.deepEqual(refusalOf(code(value), connect), { refused: sentence, code: value, offer: null, reread: false }, value);
    }
    // Every other code, the CLI's own, a usage error and one nobody has seen yet, by the one sentence.
    for (const value of ['email_account.reconnect_not_supported', 'email_link.provider_required', 'access.denied', 'rate_limited', 'reply.unavailable', 'reply.refused', 'usage.confirm', 'usage.name', 'linkedin.something_new']) {
        assert.deepEqual(refusalOf(code(value), connect), { refused: otherRefusal(value), code: value, offer: null, reread: false }, value);
        assert.ok(otherRefusal(value).includes(value));
    }
    assert.deepEqual(refusalOf({ kind: 'refused', code: null }, connect), { refused: otherRefusal(null), code: null, offer: null, reread: false });
    // No answer at all: a write may have been done, so the list is read again; a read is only tried again.
    assert.deepEqual(refusalOf({ kind: 'unreached' }, remove), { refused: said.unreachedWrite, code: null, offer: null, reread: true });
    assert.deepEqual(refusalOf({ kind: 'unreached' }, { verb: 'limits', channel: 'email', write: false }), { refused: said.unreached, code: null, offer: null, reread: false });
});

test('a link is handed to the opener only as https on a host name, with no user, port or anything but printable ASCII', () => {
    for (const good of [fixtureLinks.emailConnect, fixtureLinks.linkedinConnect, 'https://auth.linkedin.reply.io/hosted/x?state=y']) {
        assert.equal(isOpenableLink(good), true, good);
    }
    for (const bad of [
        'http://app.example.test/x',
        'file:///etc/hosts',
        'javascript:alert(1)',
        'reply://open',
        'https://user@app.example.test/x',
        'https://app.example.test:8443/x',
        'https://127.0.0.1/x',
        'https://0x7f.1/x',
        'https://[::1]/x',
        'https://localhost/x',
        'https://app.example.test/x y',
        'https://app.example.test/é',
        '',
        7,
        null,
    ]) {
        assert.equal(isOpenableLink(bad), false, JSON.stringify(bad));
    }
});

test('the boxes are the main process’s own: they name the sender as the list does and the act, Cancel focused', async () => {
    const mailbox = { channel: 'email', name: 'Made-up Sales', address: 'sales@example.test' };
    const linkedin = { channel: 'linkedin', name: 'Made-up Ada', address: '' };
    assert.equal(senderWords(mailbox), 'the mailbox Made-up Sales (sales@example.test)');
    assert.equal(senderWords(linkedin), 'the LinkedIn account Made-up Ada');
    assert.equal(senderWords({ channel: 'email', name: '', address: '' }), 'the mailbox with no name');
    assert.equal(senderWords({ channel: 'email', name: `two\nlines${'x'.repeat(100)}`, address: '' }).includes('\n'), false);
    assert.deepEqual(actBox('delete', mailbox), {
        type: 'warning',
        title: 'Delete the mailbox Made-up Sales (sales@example.test) from Reply?',
        message: 'Delete the mailbox Made-up Sales (sales@example.test) from Reply?',
        detail: 'Reply removes it, and this cannot be undone.',
        buttons: ['Delete', 'Cancel'],
        defaultId: 1,
        cancelId: 1,
        noLink: true,
    });
    assert.equal(actBox('pause', linkedin).message, 'Pause the LinkedIn account Made-up Ada?');
    assert.equal(actBox('resume', linkedin).message, 'Resume the LinkedIn account Made-up Ada?');
    assert.equal(actBox('unblock', mailbox).message, 'Unblock the mailbox Made-up Sales (sales@example.test)?');
    assert.equal(actBox('limits', mailbox, 200).message, 'Set the daily limit of the mailbox Made-up Sales (sales@example.test) to 200?');
    assert.match(actBox('force', linkedin).detail, /Sequences use this LinkedIn account/);
    assert.deepEqual(actBox('force', linkedin).buttons, ['Delete anyway', 'Cancel']);
    for (const each of [actBox('delete', mailbox), actBox('force', linkedin)]) {
        assert.equal(each.defaultId, 1);
        assert.equal(each.cancelId, 1);
        assert.equal(each.buttons[1], 'Cancel');
    }
    const shown: unknown[] = [];
    const answering = (response: number) => (window: string, options: ReplyBox) => (shown.push([window, options]), Promise.resolve({ response }));
    assert.equal(await askBox('window', answering(0), actBox('delete', mailbox)), true);
    for (const response of [1, 2, -1]) assert.equal(await askBox('window', answering(response), actBox('delete', mailbox)), false);
    const before = shown.length;
    assert.equal(await askBox(null, answering(0), actBox('delete', mailbox)), false);
    assert.equal(shown.length, before, 'no window: nothing is shown, and the answer is no');

    // A window hidden or closed closes its box, and that is a no whatever the box answered; the listeners go with it.
    const listening = new Set<() => void>();
    const gone = (_window: string, abort: () => void) => (listening.add(abort), () => listening.delete(abort));
    const waiting = askBox(
        'window',
        (_window, _options, signal) => new Promise<{ response: number }>((resolve) => signal.addEventListener('abort', () => resolve({ response: 0 }))),
        actBox('delete', mailbox),
        gone,
    );
    assert.equal(listening.size, 1);
    for (const abort of listening) abort();
    assert.equal(await waiting, false);
    assert.equal(listening.size, 0);
    assert.equal(await askBox('window', answering(0), actBox('delete', mailbox), gone), true, 'a box answered while its window stays is the answer');
    assert.equal(listening.size, 0);
});

test('on macOS a box outlives a window that is only covered: Electron says hide for one another window covers, so there close alone ends it; elsewhere hide does too', async () => {
    const mailbox = { channel: 'email', name: 'Made-up Sales', address: 'sales@example.test' };
    for (const [platform, ends] of [['darwin', ['close']], ['win32', ['close', 'hide']], ['linux', ['close', 'hide']]] as const) {
        for (const said of ['hide', 'close'] as const) {
            const window = new EventEmitter();
            let answer: (button: number) => void = () => undefined;
            const asked = askBox(
                window,
                (_window, _options, signal) =>
                    new Promise<{ response: number }>((resolve) => {
                        answer = (response) => resolve({ response });
                        signal.addEventListener('abort', () => resolve({ response: 0 }));
                    }),
                actBox('delete', mailbox),
                boxEnds(platform),
            );
            assert.deepEqual(window.eventNames().sort(), ends, platform);
            window.emit(said);
            answer(0);
            assert.equal(await asked, !(ends as readonly string[]).includes(said), `${said} on ${platform}`);
            assert.deepEqual(window.eventNames(), [], 'the listeners go with the box');
        }
    }
});

test('an id is held to Reply’s shape and a LinkedIn account’s name to one plain line of up to a hundred characters', () => {
    for (const good of ['1', '77', '9007199254740991']) assert.equal(isReplyId(good), true, good);
    for (const bad of ['0', '-1', '1e3', '12/../x', '01', '12345678901234567', '9007199254740993', ' 7', '', 7, null]) assert.equal(isReplyId(bad), false, String(bad));
    assert.equal(linkedInNameProblem('Made-up Sales'), null);
    assert.equal(linkedInNameProblem('😀'.repeat(100)), null);
    for (const bad of ['', '   ', 'x'.repeat(101), 'two\nlines', 'two\u2028lines', 'two\u2029paragraphs', `bidi${String.fromCodePoint(0x202e)}`, 7, null]) assert.equal(linkedInNameProblem(bad), said.badName, JSON.stringify(bad));
});

// ---- The acts, against the reply stand-in ----------------------------------------------------------------------------

test('a LinkedIn account is connected by its verb, and the link goes to the opener while the page learns only that it opened', async (t) => {
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn) });
    const answer = await h.setup.replyConnect('linkedin', { name: '  Made-up Ada  ' });
    assert.deepEqual(answer, { opened: true, channel: 'linkedin', kind: 'connect', linkKind: 'connection_link', expiresAt: null, pendingId: 51 });
    assert.deepEqual(h.opened, [fixtureLinks.linkedinConnect]);
    assert.deepEqual(h.verbs(), [['account', 'connect', '--channel', 'linkedin', '--name=Made-up Ada', '--json']]);
    assert.deepEqual(h.boxes, [], 'a link that expires and connects one account needs no box');
});

test('a mailbox is connected for its provider, and reconnected by the id the list gave', async (t) => {
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectEmail), STUB_REPLY_ACCOUNT_RECONNECT: print(printed.reconnectLinkedIn) });
    assert.deepEqual(await h.setup.replyConnect('email', { provider: 'office365' }), { opened: true, channel: 'email', kind: 'connect', linkKind: 'connection_link', expiresAt: '2026-11-18T12:00:00Z', pendingId: 50 });
    assert.equal(((await h.setup.replyReconnect('linkedin', '34')) as { kind: string }).kind, 'reconnect');
    assert.deepEqual(h.verbs(), [
        ['account', 'connect', '--channel', 'email', '--provider', 'office365', '--json'],
        ['account', 'reconnect', '34', '--channel', 'linkedin', '--json'],
    ]);
    assert.deepEqual(h.opened, [fixtureLinks.emailConnect, fixtureLinks.linkedinConnect]);
});

test('an act names only a sender the list gave, by channel and id, and anything out of shape is refused before reply starts', async (t) => {
    const h = await listedHarness(t, {});
    const no = (refusedWith: string) => ({ refused: refusedWith, code: null, offer: null, reread: false });
    assert.deepEqual(await h.setup.replyReconnect('email', '34'), no(said.badId), 'a LinkedIn id named as a mailbox');
    assert.deepEqual(await h.setup.replyReconnect('linkedin', '99'), no(said.badId));
    assert.deepEqual(await h.setup.replyReconnect('sms', '12'), no(said.badRequest));
    for (const sharedPage of [true, false]) {
        assert.deepEqual(await h.setup.replyReconnect('linkedin', '34', { sharedPage }), no(said.badRequest), 'the shared page is no option any more');
        assert.deepEqual(await h.setup.replyReconnect('email', '12', { sharedPage }), no(said.badRequest));
        assert.deepEqual(await h.setup.replyConnect('email', { provider: 'gmail', sharedPage }), no(said.badRequest));
    }
    assert.deepEqual(await h.setup.replyPause('12'), no(said.badId), 'a mailbox has no pause');
    assert.deepEqual(await h.setup.replyResume('12/../x'), no(said.badId));
    assert.deepEqual(await h.setup.replyUnblock('34'), no(said.badId), 'a LinkedIn account has no unblock');
    assert.deepEqual(await h.setup.replyLimits('34', 10), no(said.badId));
    for (const daily of [-1, 1.5, '10', 2_147_483_648, Number.NaN]) assert.deepEqual(await h.setup.replyLimits('12', daily), no(said.badLimit), String(daily));
    assert.deepEqual(await h.setup.replyDelete('email', '12', { force: true }), no(said.badRequest), 'never forced for a mailbox');
    for (const name of ['', 'x'.repeat(101), 'two\nlines', 7, null]) assert.deepEqual(await h.setup.replyConnect('linkedin', { name }), no(said.badName));
    assert.deepEqual(await h.setup.replyConnect('linkedin', { name: 'x', sharedPage: true }), no(said.badRequest));
    for (const options of [{}, { provider: 'yahoo' }, { provider: 'outlook' }, null]) assert.deepEqual(await h.setup.replyConnect('email', options), no(said.badRequest));
    assert.deepEqual(await h.setup.replyConnect('sms', { provider: 'gmail' }), no(said.badRequest));
    assert.deepEqual(h.verbs(), []);
    assert.equal(h.boxes.length, 0);
});

test('pause, resume, unblock, limits and delete each ask the person first: no yes, no call', async (t) => {
    const env = {
        STUB_REPLY_ACCOUNT_PAUSE: print(printed.pause),
        STUB_REPLY_ACCOUNT_RESUME: print(printed.resume),
        STUB_REPLY_ACCOUNT_UNBLOCK: print({ ...printed.unblock, id: 12 }),
        STUB_REPLY_ACCOUNT_LIMITS: print(printed.limitsEmail),
        STUB_REPLY_ACCOUNT_DELETE: print(printed.deleteEmail),
    };
    const no = await listedHarness(t, env, { yes: false });
    const nothing = { refused: said.notConfirmed, code: null, offer: null, reread: false };
    assert.deepEqual(await no.setup.replyPause('34'), nothing);
    assert.deepEqual(await no.setup.replyResume('34'), nothing);
    assert.deepEqual(await no.setup.replyUnblock('12'), nothing);
    assert.deepEqual(await no.setup.replyLimits('12', 200), nothing);
    assert.deepEqual(await no.setup.replyDelete('email', '12'), nothing);
    assert.deepEqual(await no.setup.replyDelete('linkedin', '34'), nothing);
    assert.deepEqual(no.verbs(), [], 'no yes, no call');
    assert.deepEqual(no.boxes.map((each) => each.message), [
        'Pause the LinkedIn account Made-up Ada?',
        'Resume the LinkedIn account Made-up Ada?',
        'Unblock the mailbox Made-up Sales (sales@example.test)?',
        'Set the daily limit of the mailbox Made-up Sales (sales@example.test) to 200?',
        'Delete the mailbox Made-up Sales (sales@example.test) from Reply?',
        'Delete the LinkedIn account Made-up Ada from Reply?',
    ]);
    // With no box to ask in, the answer is no.
    const none = await listedHarness(t, env, { confirm: null });
    assert.deepEqual(await none.setup.replyDelete('email', '12'), nothing);
    assert.deepEqual(none.verbs(), []);

    const yes = await listedHarness(t, env);
    assert.deepEqual(await yes.setup.replyPause('34'), { done: true });
    assert.deepEqual(await yes.setup.replyResume('34'), { done: true });
    assert.deepEqual(await yes.setup.replyUnblock('12'), { done: true });
    assert.deepEqual(await yes.setup.replyLimits('12', 200), { daily: 500 });
    assert.deepEqual(await yes.setup.replyDelete('email', '12'), { done: true });
    assert.deepEqual(yes.verbs(), [
        ['account', 'pause', '34', '--channel', 'linkedin', '--json'],
        ['account', 'resume', '34', '--channel', 'linkedin', '--json'],
        ['account', 'unblock', '12', '--json'],
        ['account', 'limits', '12', '--channel', 'email', '--daily', '200', '--json'],
        ['account', 'delete', '12', '--channel', 'email', '--yes', '--json'],
    ]);
    // Reading a limit changes nothing, so it asks nothing.
    const boxes = yes.boxes.length;
    assert.deepEqual(await yes.setup.replyLimits('12'), { daily: 500 });
    assert.equal(yes.boxes.length, boxes);
    assert.deepEqual(yes.verbs().at(-1), ['account', 'limits', '12', '--channel', 'email', '--json']);
});

test('a Reply that makes no one-mailbox link is the plain refusal: it carries the code, offers nothing and asks nothing more', async (t) => {
    const h = await listedHarness(t, {
        STUB_REPLY_ACCOUNT_CONNECT: refused('email_link.not_available'),
        STUB_REPLY_ACCOUNT_RECONNECT: refused('email_link.not_available'),
    });
    const plain = { refused: 'Reply did not do it: the Reply CLI answered email_link.not_available.', code: 'email_link.not_available', offer: null, reread: false };
    assert.deepEqual(await h.setup.replyConnect('email', { provider: 'gmail' }), plain);
    assert.deepEqual(await h.setup.replyReconnect('email', '12'), plain);
    assert.deepEqual(h.verbs(), [
        ['account', 'connect', '--channel', 'email', '--provider', 'gmail', '--json'],
        ['account', 'reconnect', '12', '--channel', 'email', '--json'],
    ]);
    assert.deepEqual([h.opened, h.copied, h.boxes], [[], [], []]);
});

test('a LinkedIn account in use is the one door to --force: a box of its own, and never forced on the first try', async (t) => {
    let yes = true;
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_DELETE: refused('linkedin.account_in_use'), STUB_REPLY_ACCOUNT_DELETE_FORCE: print(printed.deleteLinkedIn) }, { yes: () => yes });
    assert.deepEqual(await h.setup.replyDelete('linkedin', '34', { force: true }), { refused: said.notOffered, code: null, offer: null, reread: false });
    assert.deepEqual(h.verbs(), []);
    assert.deepEqual(await h.setup.replyDelete('linkedin', '34'), { refused: said.inUse, code: 'linkedin.account_in_use', offer: 'force', reread: false });
    yes = false;
    assert.deepEqual(why(await h.setup.replyDelete('linkedin', '34', { force: true })).refused, said.notConfirmed);
    assert.equal(h.verbs().length, 1, 'a no to the second box sends nothing');
    yes = true;
    assert.deepEqual(await h.setup.replyDelete('linkedin', '34', { force: true }), { done: true });
    assert.deepEqual(h.verbs(), [
        ['account', 'delete', '34', '--channel', 'linkedin', '--yes', '--json'],
        ['account', 'delete', '34', '--channel', 'linkedin', '--yes', '--force', '--json'],
    ]);
    assert.deepEqual(h.boxes.map((each) => each.buttons[0]), ['Delete', 'Delete anyway', 'Delete anyway']);
    assert.match(h.boxes[1]!.detail, /Sequences use this LinkedIn account/);
});

test('a signed-out LinkedIn account offers Reconnect; the codes that leave the state unknown read the list again', async (t) => {
    const h = await listedHarness(t, {
        STUB_REPLY_ACCOUNT_PAUSE: refused('linkedin.invalid_cookie'),
        STUB_REPLY_ACCOUNT_RESUME: refused('account.status_changed'),
        STUB_REPLY_ACCOUNT_UNBLOCK: refused('email_account.not_found'),
        STUB_REPLY_ACCOUNT_DELETE: JSON.stringify({ code: 'outcome.unknown', exit: 3 }),
        STUB_REPLY_ACCOUNT_LIMITS: refused('usage.range'),
        STUB_REPLY_ACCOUNT_RECONNECT: refused('linkedin.some_code_nobody_has_seen'),
        STUB_REPLY_ACCOUNT_CONNECT: refused('linkedin.account_limit_reached'),
    });
    assert.deepEqual(await h.setup.replyPause('34'), { refused: said.signedOut, code: 'linkedin.invalid_cookie', offer: 'reconnect', reread: false });
    assert.deepEqual(await h.setup.replyResume('34'), { refused: said.stateChanged, code: 'account.status_changed', offer: null, reread: true });
    assert.deepEqual(await h.setup.replyUnblock('12'), { refused: said.accountGone, code: 'email_account.not_found', offer: null, reread: true });
    assert.deepEqual(await h.setup.replyDelete('linkedin', '34'), { refused: said.outcomeUnknown, code: 'outcome.unknown', offer: null, reread: true });
    assert.deepEqual(await h.setup.replyLimits('12', 5), { refused: otherRefusal('usage.range'), code: 'usage.range', offer: null, reread: false });
    assert.deepEqual(await h.setup.replyReconnect('linkedin', '34'), { refused: otherRefusal('linkedin.some_code_nobody_has_seen'), code: 'linkedin.some_code_nobody_has_seen', offer: null, reread: false });
    assert.deepEqual(await h.setup.replyConnect('linkedin', { name: 'x' }), { refused: said.linkedInLimit, code: 'linkedin.account_limit_reached', offer: null, reread: false });
    // Each act is logged by its verb, channel, exit and code; a usage error says it is one, the desktop's own defect.
    const logged = h.log.lines.filter((line) => line.name === 'reply_account_act').map((line) => line.fields);
    assert.deepEqual(logged.map((fields) => [fields['Act'], fields['Code'], fields['Usage']]), [
        ['pause', 'linkedin.invalid_cookie', false],
        ['resume', 'account.status_changed', false],
        ['unblock', 'email_account.not_found', false],
        ['delete', 'outcome.unknown', false],
        ['limits', 'usage.range', true],
        ['reconnect', 'linkedin.some_code_nobody_has_seen', false],
        ['connect', 'linkedin.account_limit_reached', false],
    ]);
    assert.equal(JSON.stringify(h.log.lines).includes('never shows'), false, 'nothing of the CLI’s words is logged');
    assert.equal(h.verbs().length, 7, 'one start per act: nothing is repeated by itself');
});

test('the link is a secret: no log line, no file, no refusal and no answer to the page carries it', async (t) => {
    const secret = fixtureLinks.token;
    const b = bench(t, {
        programs: ['reply'],
        env: {
            ...listed,
            STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn),
            STUB_REPLY_ACCOUNT_RECONNECT: print(printed.reconnectLinkedIn),
        },
    });
    const log = fileLogger(b.paths.logs);
    const h = harness(b, { log });
    await h.setup.status();
    const answers: unknown[] = [
        await h.setup.replyConnect('linkedin', { name: 'Made-up Ada' }),
        await h.setup.replyReconnect('linkedin', '34'),
        await h.setup.status(),
    ];
    // An answer of a shape the desktop does not read, or a link it does not open, is said without the link.
    const odd = bench(t, { programs: ['reply'], env: { ...listed, STUB_REPLY_ACCOUNT_CONNECT: print({ ...printed.connectLinkedIn, link: `http://app.example.test/${secret}` }), STUB_REPLY_ACCOUNT_RECONNECT: JSON.stringify({ exit: 0, stdout: `{"link":"${fixtureLinks.linkedinConnect}"` }) } });
    const oddLog = fileLogger(odd.paths.logs);
    const o = harness(odd, { log: oddLog });
    await o.setup.status();
    answers.push(await o.setup.replyConnect('linkedin', { name: 'x' }), await o.setup.replyReconnect('linkedin', '34'));
    assert.deepEqual(answers.slice(3), [
        { refused: said.badLink, code: null, offer: null, reread: true },
        { refused: said.outcomeUnknown, code: null, offer: null, reread: true },
    ]);
    assert.deepEqual(o.opened, [], 'nothing of either is opened');
    assert.equal(JSON.stringify(answers).includes(secret), false, 'no answer to the page carries the link');
    for (const root of [b.root, odd.root]) {
        const files = snapshot(root);
        // The stand-in's own record of what it was started with holds its environment, which the test wrote.
        files.delete('record.jsonl');
        assert.ok([...files.keys()].some((path) => path.startsWith('data/logs/')), 'the log was written');
        for (const path of files.keys()) assert.equal(readFileSync(join(root, path), 'latin1').includes(secret), false, `${path} carries the link`);
    }
    assert.equal(h.opened.length, 2);
});

test('a link that expires is copied instead of opened where the page asks, and the page learns only that it was', async (t) => {
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn), STUB_REPLY_ACCOUNT_RECONNECT: print(printed.reconnectEmail) });
    const answers = [await h.setup.replyConnect('linkedin', { name: 'Made-up Ada', copy: true }), await h.setup.replyReconnect('email', '12', { copy: true })];
    assert.deepEqual(answers, [
        { copied: true, channel: 'linkedin', kind: 'connect', linkKind: 'connection_link', expiresAt: null, pendingId: 51 },
        { copied: true, channel: 'email', kind: 'reconnect', linkKind: 'connection_link', expiresAt: '2026-11-18T12:00:00Z', pendingId: 52 },
    ]);
    assert.deepEqual(h.copied, [fixtureLinks.linkedinConnect, fixtureLinks.emailConnect]);
    assert.deepEqual(h.opened, [], 'copied, not opened');
    assert.equal(JSON.stringify(answers).includes(fixtureLinks.token), false, 'no answer to the page carries the link');
    assert.equal(JSON.stringify(h.log.lines).includes(fixtureLinks.token), false, 'nothing logs it');
    assert.deepEqual(h.verbs(), [
        ['account', 'connect', '--channel', 'linkedin', '--name=Made-up Ada', '--json'],
        ['account', 'reconnect', '12', '--channel', 'email', '--json'],
    ], 'the copy is the desktop’s: the verb is the same');
    // With no clipboard to write to, nothing is copied and the page is told.
    const none = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn) }, { copy: null });
    assert.deepEqual(await none.setup.replyConnect('linkedin', { name: 'x', copy: true }), { refused: said.notCopied, code: null, offer: null, reread: true });
    assert.deepEqual([none.copied, none.opened], [[], []]);
});

test('a shared mailbox page an older Reply CLI prints is neither opened nor copied: the desktop reads it as no link', async (t) => {
    const shared = { ...printed.reconnectEmail, link_kind: 'shared_page', expires_at: null, pending_id: null };
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_RECONNECT: print(shared), STUB_REPLY_ACCOUNT_CONNECT: print({ ...shared, kind: 'connect' }) });
    const answers = [
        await h.setup.replyReconnect('email', '12'),
        await h.setup.replyReconnect('email', '12', { copy: true }),
        await h.setup.replyConnect('email', { provider: 'gmail' }),
    ];
    for (const answer of answers) assert.deepEqual(answer, { refused: said.outcomeUnknown, code: null, offer: null, reread: true });
    assert.deepEqual([h.copied, h.opened], [[], []]);
    assert.equal(JSON.stringify(answers).includes(fixtureLinks.token), false);
});

test('the opener is the only way out: with none, or one that fails, the page is told and nothing else holds the link', async (t) => {
    const none = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn) }, { open: null });
    assert.deepEqual(await none.setup.replyConnect('linkedin', { name: 'x' }), { refused: said.badLink, code: null, offer: null, reread: true });
    const failing = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn) }, { open: () => Promise.reject(new Error(`could not open ${fixtureLinks.linkedinConnect}`)) });
    const answer = await failing.setup.replyConnect('linkedin', { name: 'x' });
    assert.deepEqual(answer, { refused: said.notOpened, code: null, offer: null, reread: true });
    assert.equal(JSON.stringify(failing.log.lines).includes(fixtureLinks.token), false);
});

test('below the Reply CLI the acts need, the card says to update it and offers nothing: no list is read and no act runs', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { ...listed, STUB_REPLY_VERSION: '0.24.0', STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn) } });
    const h = harness(b);
    const { reply } = await h.setup.status();
    assert.equal(reply.belowMinimum, belowMinimumSentence(replyMinimumVersion));
    assert.equal(reply.belowMinimum, 'Managing Reply accounts here needs the Reply CLI 0.25.0 or later: update the Reply CLI.');
    assert.deepEqual([reply.accounts, reply.pending], [[], []]);
    assert.deepEqual(await h.setup.replyConnect('linkedin', { name: 'x' }), { refused: reply.belowMinimum, code: null, offer: null, reread: false });
    assert.deepEqual(await h.setup.replyDelete('email', '12'), { refused: said.badId, code: null, offer: null, reread: false }, 'nothing listed, so nothing to name');
    assert.equal(b.record().some((entry) => entry.name === 'reply' && bare(entry.args)[0] === 'account'), false);
    assert.equal(h.boxes.length, 0);
    // At the minimum there is nothing to say.
    const current = await listedHarness(t, {});
    assert.equal((await current.setup.status()).reply.belowMinimum, null);
});

test('an act clicked while the list is being read again names the accounts the last read listed', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { ...listed, STUB_REPLY_ACCOUNT_PAUSE: print(printed.pause) } });
    let hold: Promise<void> | null = null;
    let release: () => void = () => undefined;
    let arrived: () => void = () => undefined;
    const atList = new Promise<void>((resolve) => (arrived = resolve));
    const programs: Programs = {
        find: (name) => b.programs.find(name),
        run: async (name, args, options) => {
            if (bare(args)[0] === 'account' && bare(args)[1] === 'list' && hold !== null) {
                arrived();
                await hold;
            }
            return b.programs.run(name, args, options);
        },
    };
    const h = harness(b, { programs });
    await h.setup.status();
    hold = new Promise((resolve) => (release = resolve));
    const reading = h.setup.status();
    await atList;
    assert.deepEqual(await h.setup.replyPause('34'), { done: true });
    release();
    await reading;
});

test('below the minimum the Reply CLI’s version is read again at each read, so an update made elsewhere is seen', async (t) => {
    const b = bench(t, { programs: ['reply'], env: listed });
    let version = '0.24.0';
    let asked = 0;
    const programs: Programs = {
        find: (name) => b.programs.find(name),
        run: (name, args, options) => {
            if (args[0] === '--version') {
                asked += 1;
                return Promise.resolve({ exit: 0, stdout: `reply-cli ${version}`, stderr: '' });
            }
            return b.programs.run(name, args, options);
        },
    };
    const h = harness(b, { programs });
    assert.notEqual((await h.setup.status()).reply.belowMinimum, null);
    assert.notEqual((await h.setup.status()).reply.belowMinimum, null);
    assert.equal(asked, 2, 'read again while below');
    version = '0.25.0';
    const { reply } = await h.setup.status();
    assert.equal(reply.belowMinimum, null);
    assert.equal(reply.accounts.length, 2);
    await h.setup.status();
    assert.equal(asked, 3, 'kept once at or above the minimum');
});

test('the links made and not used yet are read for each channel that was listed, never with a link', async (t) => {
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_PENDING: print(printed.pending) });
    const { reply } = await h.setup.status();
    assert.deepEqual(reply.pending, [
        { channel: 'email', id: '50', name: 'Made-up mailbox', kind: 'connect', expiresAt: '2026-11-18T12:00:00Z', expired: false },
        { channel: 'email', id: '52', name: '', kind: 'reconnect', expiresAt: '2026-11-01T12:00:00Z', expired: true },
        { channel: 'linkedin', id: '7', name: 'Made-up LinkedIn', kind: 'connect', expiresAt: '2026-11-19T00:00:00Z', expired: false },
    ]);
    const asked = h.b.record().filter((entry) => bare(entry.args)[1] === 'pending').map((entry) => [...bare(entry.args)]);
    assert.deepEqual(asked.slice(0, 2), [pendingArguments('email'), pendingArguments('linkedin')]);
    // A channel the plan lacks is not read; a read that fails lists none.
    const absent = await listedHarness(t, { STUB_REPLY_ACCOUNTS_LINKEDIN: 'refused', STUB_REPLY_ACCOUNT_PENDING: refused('reply.unavailable') });
    assert.deepEqual((await absent.setup.status()).reply.pending, []);
    assert.deepEqual(absent.b.record().filter((entry) => bare(entry.args)[1] === 'pending').map((entry) => bare(entry.args)[3]), ['email', 'email']);
});

test('one act at a time: a second click while one runs is refused, and a verb is stopped at thirty seconds', async (t) => {
    const h = await listedHarness(t, { STUB_REPLY_ACCOUNT_CONNECT: print(printed.connectLinkedIn) });
    const [first, second] = await Promise.all([h.setup.replyConnect('linkedin', { name: 'x' }), h.setup.replyPause('34')]);
    assert.equal((first as { opened: boolean }).opened, true);
    assert.deepEqual(second, { refused: said.busy, code: null, offer: null, reread: false });

    const b = bench(t, { programs: ['reply'], env: listed });
    const limits: (number | undefined)[] = [];
    // The verb hangs where a test cannot wait thirty seconds: the limit asked for is kept, and the run ends as stopped.
    const programs: Programs = {
        find: (name) => b.programs.find(name),
        run: (name, args, options) => {
            if (bare(args)[0] === 'account' && bare(args)[1] === 'delete') {
                limits.push(options?.timeoutMs);
                return Promise.resolve({ exit: -1, stdout: '', stderr: '' });
            }
            return b.programs.run(name, args, options);
        },
    };
    const stopped = harness(b, { programs });
    await stopped.setup.status();
    assert.deepEqual(await stopped.setup.replyDelete('email', '12'), { refused: said.unreachedWrite, code: null, offer: null, reread: true });
    assert.equal(replyActLimitMs, 30_000);
    assert.deepEqual(limits, [30_000]);
});
