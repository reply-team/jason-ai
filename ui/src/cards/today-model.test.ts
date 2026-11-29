import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { feedKinds } from '../console/feed';
import { readAnswer, type TodayFacts, type WaitingRow } from './answer';
import { headline, moreSentence, openSentence, recentRows, sparkline, todayTiles, waitingRows } from './today-model';

const days = (values: number[]) =>
    values.map((value, at) => ({ start: new Date(Date.UTC(2026, 10, 16 + at)).toISOString(), value }));

const facts = (over: Partial<TodayFacts> = {}): TodayFacts => ({
    needs: { approvals: 2, questions: 1, approvalsMore: false, questionsMore: false },
    contacted: {
        total: 25,
        series: days([0, 1, 2, 0, 3, 1, 2, 4, 2, 1, 3, 2, 1, 3]),
        trend: { last24h: 4, prior24h: 1 },
    },
    replied: { total: 3, series: days([0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0]), trend: { last24h: 0, prior24h: 2 } },
    interested: { total: 2, trend: { last24h: 1, prior24h: 0 } },
    meetingsBooked: { total: 1, trend: null },
    bounced: 1,
    waiting: [],
    waitingMore: 0,
    recent: null,
    ...over,
});

const row = (over: Partial<WaitingRow>): WaitingRow => ({
    kind: 'approval',
    id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
    title: null,
    operation: null,
    to: null,
    campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Fintech CFOs' },
    since: '2026-11-29T09:00:00Z',
    ...over,
});

const now = Date.parse('2026-11-29T09:40:00Z');

describe('the tiles of Today', () => {
    it('inline: Needs you, Contacted and Replied with their trends and lines, then Meetings booked', () => {
        const tiles = todayTiles(facts(), false);
        expect(tiles.map((tile) => [tile.label, tile.value, tile.sub, tile.trend?.text ?? null])).toEqual([
            ['Needs you', 3, '2 approvals · 1 question', null],
            ['Contacted', 25, null, '+3'],
            ['Replied', 3, '12% reply rate', '−2'],
            ['Meetings booked', 1, null, null],
        ]);
        expect(tiles[1]!.series).toHaveLength(14);
        expect(tiles[2]!.series).toHaveLength(14);
        expect(tiles[0]!.series).toBeNull();
    });

    it('in the pane: the six tiles of the Dashboard', () => {
        const tiles = todayTiles(facts(), true);
        expect(tiles.map((tile) => [tile.label, tile.value, tile.sub])).toEqual([
            ['Needs you', 3, '2 approvals · 1 question'],
            ['Contacted', 25, null],
            ['Replied', 3, '12% reply rate'],
            ['Interested', 2, null],
            ['Meetings booked', 1, null],
            ['Bounce rate', '4%', '1 bounced'],
        ]);
    });

    it('says ±0 where nothing changed, and no trend where the server gave none', () => {
        const tiles = todayTiles(
            facts({
                contacted: { total: 4, series: [], trend: { last24h: 2, prior24h: 2 } },
                replied: { total: 0, series: [], trend: null },
            }),
            false,
        );
        expect(tiles[1]!.trend?.text).toBe('±0');
        expect(tiles[2]!.trend).toBeNull();
    });

    it('computes the reply rate with Desktop rateOf, so it rounds as the Dashboard does', () => {
        const rated = facts({
            contacted: { total: 400, series: [], trend: null },
            replied: { total: 201, series: [], trend: null },
        });
        expect(todayTiles(rated, false)[2]!.sub).toBe('50.2% reply rate');
    });

    it('keeps the trend of a count the server sends as null, as the Dashboard tile carries it', () => {
        const answer = readAnswer({
            card: 'today',
            meetings_booked: { total: null, trend: { last_24h: 1, prior_24h: 0 } },
        });
        if (answer?.card !== 'today') throw new Error('not today');
        expect(answer.today.meetingsBooked).toEqual({ total: null, trend: { last24h: 1, prior24h: 0 } });
        const tile = todayTiles(answer.today, true).find((each) => each.label === 'Meetings booked');
        expect(tile).toMatchObject({ value: null, trend: { text: '+1', tone: 'up' } });
    });

    it('draws a dash for Interested and Meetings booked where the server sends no count', () => {
        const tiles = todayTiles(facts({ interested: null, meetingsBooked: null }), true);
        expect(tiles.map((tile) => [tile.label, tile.value, tile.trend ?? null])).toContainEqual([
            'Interested',
            null,
            null,
        ]);
        expect(tiles.map((tile) => [tile.label, tile.value, tile.trend ?? null])).toContainEqual([
            'Meetings booked',
            null,
            null,
        ]);
    });

    it('draws a dash where a fact is missing, never a zero', () => {
        const tiles = todayTiles(
            facts({
                needs: null,
                contacted: null,
                replied: null,
                interested: null,
                meetingsBooked: null,
                bounced: null,
            }),
            true,
        );
        expect(tiles.map((tile) => tile.value)).toEqual([null, null, null, null, null, null]);
        expect(tiles.every((tile) => tile.series === null)).toBe(true);
    });

    it('keeps the bounce rate out where the bounces were not read', () => {
        expect(todayTiles(facts({ bounced: null }), true)[5]).toMatchObject({ label: 'Bounce rate', value: null });
    });
});

describe('a count with a further page', () => {
    it('is a floor, as the Dashboard writes one', () => {
        const more = facts({ needs: { approvals: 1000, questions: 2, approvalsMore: true, questionsMore: false } });
        expect(todayTiles(more, false)[0]).toMatchObject({ value: '1002+', sub: '1000+ approvals · 2 questions' });
        expect(headline(more)).toBe('1000 or more approvals and 2 questions waiting for your decision.');
        const none = facts({ needs: { approvals: 1000, questions: 0, approvalsMore: true, questionsMore: false } });
        expect(todayTiles(none, false)[0]).toMatchObject({ value: '1000+', sub: '1000+ approvals' });
        expect(headline(none)).toBe('1000 or more approvals and 0 questions waiting for your decision.');
    });
});

describe('the trends of the counts with no series', () => {
    it('are drawn in the pane', () => {
        const tiles = todayTiles(facts(), true);
        expect(tiles[3]!.trend?.text).toBe('+1');
        expect(tiles[4]!.trend).toBeNull();
    });
});

describe('the sparkline', () => {
    it('spans the box from the first day to the last, the highest day at the top', () => {
        expect(sparkline([0, 2, 4], 64, 24)).toBe('1.5,22.5 32,12 62.5,1.5');
    });

    it('lies flat on the floor when every day is zero, and is nothing with fewer than two days', () => {
        expect(sparkline([0, 0, 0], 64, 24)).toBe('1.5,22.5 32,22.5 62.5,22.5');
        expect(sparkline([5], 64, 24)).toBeNull();
        expect(sparkline([], 64, 24)).toBeNull();
    });
});

describe('the headline', () => {
    it('counts what waits in the words of the needs card', () => {
        expect(headline(facts())).toBe('2 approvals and 1 question waiting for your decision.');
    });

    it('says nothing waits when nothing does, and nothing at all where the count was not read', () => {
        expect(
            headline(facts({ needs: { approvals: 0, questions: 0, approvalsMore: false, questionsMore: false } })),
        ).toBe('Nothing waits for you.');
        expect(headline(facts({ needs: null }))).toBeNull();
    });
});

describe('the rows waiting for a decision', () => {
    it('lists questions first, then approvals, each in the order given', () => {
        const rows = waitingRows(
            [
                row({ id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01', operation: 'message.send', to: 'Dana Ruiz' }),
                row({ kind: 'question', id: 'q_1', title: 'Which offer goes to fintech accounts?', to: 'Kai Lee' }),
                row({ id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F02', operation: 'conversation.reply', to: 'Omar Haddad' }),
                row({ kind: 'question', id: 'q_2', title: 'Pause the agent?', campaign: null, since: null }),
            ],
            0,
            now,
        );
        expect(rows.shown.map((each) => [each.id, each.name, each.question, each.meta])).toEqual([
            ['q_1', 'Question', 'Which offer goes to fintech accounts?', ['Kai Lee', 'Fintech CFOs', '40 min']],
            ['q_2', 'Question', 'Pause the agent?', []],
            ['apr_01ARZ3NDEKTSV4RRFFQ69G5F01', 'Message', null, ['Dana Ruiz', 'Fintech CFOs', '40 min']],
            ['apr_01ARZ3NDEKTSV4RRFFQ69G5F02', 'Reply', null, ['Omar Haddad', 'Fintech CFOs', '40 min']],
        ]);
        expect(rows.rest).toBe(0);
    });

    it('shows ten at most and counts the rest with those the answer did not list', () => {
        const many = Array.from({ length: 12 }, (_, at) => row({ id: `apr_${at}`, operation: 'message.send' }));
        const rows = waitingRows(many, 5, now);
        expect(rows.shown).toHaveLength(10);
        expect(rows.rest).toBe(7);
    });

    it('names an operation Desktop has no words for as given, and an approval with none by its kind', () => {
        expect(waitingRows([row({ operation: 'crm.note' })], 0, now).shown[0]!.name).toBe('crm.note');
        expect(waitingRows([row({})], 0, now).shown[0]!.name).toBe('Approval');
    });
});

describe('the sentences the page puts into the composer', () => {
    it('asks the agent to open one item in the Needs you card', () => {
        expect(openSentence({ kind: 'question', id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01' })).toBe(
            'Show the question dec_01ARZ3NDEKTSV4RRFFQ69G5F01 in the Needs you card.',
        );
        expect(openSentence({ kind: 'approval', id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01' })).toBe(
            'Show the approval apr_01ARZ3NDEKTSV4RRFFQ69G5F01 in the Needs you card.',
        );
    });

    it('asks for the Needs you card whole', () => {
        expect(moreSentence()).toBe('Show the Needs you card.');
        // On a card of one agent, the agent by its id alone: its name never reaches the composer.
        expect(moreSentence('cmp_01ARZ3NDEKTSV4RRFFQ69G5F01')).toBe(
            'Show the Needs you card for the agent cmp_01ARZ3NDEKTSV4RRFFQ69G5F01.',
        );
    });
});

describe('the answer', () => {
    it('reads the server shape', () => {
        const answer = readAnswer({
            card: 'today',
            summary: 'Two letters and a question wait.',
            as_of: '2026-11-29T09:41:00Z',
            needs: { approvals: 2, questions: 1, approvals_more: true, questions_more: false },
            contacted: {
                total: 25,
                series: [{ start: '2026-11-16T00:00:00Z', value: 1 }],
                trend: { last_24h: 4, prior_24h: 1 },
            },
            replied: { total: 3, series: [], trend: { last_24h: 0, prior_24h: 2 }, reply_rate: 27.3 },
            interested: { total: 1, trend: { last_24h: 0, prior_24h: 0 } },
            meetings_booked: { total: 0, trend: { last_24h: 0, prior_24h: 0 } },
            bounced: { total: 2 },
            waiting: {
                rows: [
                    {
                        kind: 'question',
                        id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        title: 'Which offer?',
                        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Q1' },
                        since: '2026-11-29T09:00:00Z',
                    },
                    {
                        kind: 'approval',
                        id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
                        operation: 'message.send',
                        to: 'Ines Duarte',
                    },
                    { kind: 'nonsense', id: 'x' },
                ],
                not_shown: 3,
            },
        });
        expect(answer).toMatchObject({
            card: 'today',
            summary: 'Two letters and a question wait.',
            asOf: '2026-11-29T09:41:00Z',
            error: null,
            today: {
                needs: { approvals: 2, questions: 1, approvalsMore: true, questionsMore: false },
                contacted: {
                    total: 25,
                    series: [{ start: '2026-11-16T00:00:00Z', value: 1 }],
                    trend: { last24h: 4, prior24h: 1 },
                },
                interested: { total: 1, trend: { last24h: 0, prior24h: 0 } },
                meetingsBooked: { total: 0, trend: { last24h: 0, prior24h: 0 } },
                bounced: 2,
                waitingMore: 3,
            },
        });
        expect(answer?.card === 'today' ? answer.today.waiting.map((each) => each.id) : null).toEqual([
            'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
            'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
        ]);
        expect(answer?.card === 'today' ? answer.today.waiting[1] : null).toMatchObject({
            operation: 'message.send',
            title: null,
            to: 'Ines Duarte',
        });
    });

    it('reads a refusal as its code and words, and nothing that names no card', () => {
        expect(
            readAnswer({
                card: 'needs',
                summary: 'The runtime is not running.',
                error: { code: 'runtime_unreachable', message: 'Start it.' },
            }),
        ).toMatchObject({ card: 'needs', error: { code: 'runtime_unreachable', message: 'Start it.' } });
        expect(readAnswer({ card: 'dashboard' })).toBeNull();
        expect(readAnswer('today')).toBeNull();
    });
});

describe('the recent activity of the pane', () => {
    const line = (over: Record<string, unknown>) => ({
        id: 'jrn_1',
        ts: '2026-11-29T09:00:00Z',
        kind: 'approval_requested',
        campaign_id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01',
        campaign_name: 'Autumn',
        work_item_id: 'wi_1',
        work_item_operation: null,
        work_item_role: null,
        actor: { type: 'runtime', id: null },
        ...over,
    });

    it('words the lines the feed knows in Desktop words, six at most, newest first as given', () => {
        const answer = readAnswer({
            card: 'today',
            recent: [
                line({
                    id: 'jrn_9',
                    kind: 'workitem_succeeded',
                    work_item_operation: 'message.send',
                    actor: { type: 'role', id: 'writer' },
                }),
                line({ id: 'jrn_8', kind: 'some_kind_the_feed_does_not_know' }),
                ...Array.from({ length: 8 }, (_, at) => line({ id: `jrn_${at}` })),
            ],
        });
        if (answer?.card !== 'today') throw new Error('not today');
        const rows = recentRows(answer.today, Date.parse('2026-11-29T10:00:00Z'));
        expect(rows).toHaveLength(6);
        expect(rows[0]).toEqual({
            id: 'jrn_9',
            words: 'A message was sent or scheduled',
            campaign: 'Autumn',
            age: '1 h',
        });
        expect(rows.map((row) => row.id)).not.toContain('jrn_8');
        expect(rows[1]!.words).not.toBe('');
    });

    it('says no actor, as the Feed says none: a role shows only in the words of its own finished work', () => {
        const answer = readAnswer({
            card: 'today',
            recent: [
                line({ id: 'jrn_1', actor: { type: 'attempt', id: 'att_01ABC' }, actor_role: 'writer' }),
                line({ id: 'jrn_2', actor: { type: 'human', id: null } }),
                line({ id: 'jrn_3', actor: { type: 'system', id: null } }),
                line({
                    id: 'jrn_4',
                    kind: 'workitem_succeeded',
                    work_item_role: 'researcher',
                    actor: { type: 'role', id: 'researcher' },
                }),
            ],
        });
        if (answer?.card !== 'today') throw new Error('not today');
        const rows = recentRows(answer.today, Date.parse('2026-11-29T10:00:00Z'));
        expect(rows.map((row) => Object.keys(row))).toEqual(Array(4).fill(['id', 'words', 'campaign', 'age']));
        expect(rows[3]!.words).toBe('Research finished');
    });

    it('is none where the read failed', () => {
        const answer = readAnswer({ card: 'today' });
        if (answer?.card !== 'today') throw new Error('not today');
        expect(answer.today.recent).toBeNull();
        expect(recentRows(answer.today, 0)).toEqual([]);
    });
});

describe('the kinds the server asks the journal for', () => {
    it('are exactly the kinds the Desktop feed has words for, from the one shared file', () => {
        const listed = readFileSync(
            join(import.meta.dirname, '..', '..', '..', 'dotnet', 'src', 'Jason.Cli', 'Cards', 'recent-kinds.txt'),
            'utf8',
        )
            .split('\n')
            .map((line) => line.trim())
            .filter((line) => line !== '' && !line.startsWith('#'));
        expect([...listed].sort()).toEqual([...feedKinds, 'workitem_succeeded'].sort());
    });
});
