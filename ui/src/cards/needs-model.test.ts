import { describe, expect, it } from 'vitest';
import { readAnswer, type NeedsFacts } from './answer';
import { countLine, needsHead, openedLetter, openedQuestion, settledLine } from './needs-model';

const now = Date.parse('2026-11-29T10:00:00Z');

/** The server's answer for one opened item, read as the page reads it. */
function needs(opened: Record<string, unknown> | null, over: Record<string, unknown> = {}): NeedsFacts {
    const answer = readAnswer({
        card: 'needs',
        summary: 'Two wait.',
        as_of: '2026-11-29T10:00:00Z',
        approvals: 1,
        questions: 1,
        approvals_more: false,
        questions_more: false,
        rows: [],
        not_shown: 0,
        opened,
        ...over,
    });
    if (answer?.card !== 'needs') throw new Error('not a needs card');
    return answer.needs;
}

const letter = (preview: Record<string, unknown>, over: Record<string, unknown> = {}) =>
    needs({
        kind: 'approval',
        id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
        operation: 'message.send',
        reason: 'approval_required',
        campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn outreach' },
        since: '2026-11-29T09:20:00Z',
        to: 'Ines Duarte',
        preview,
        followed: null,
        whole: true,
        mark: '73165c18fc829e9a',
        ...over,
    }).opened;

const emailPreview = {
    contact: { name: 'Ines Duarte', channel: 'email', value: 'ines@example.test' },
    highlights: {
        '/contacts/0/channels/0/value': 'ines@example.test',
        '/args/channel': 'email',
        '/args/sender': { external_id: 's_12', address: 'robin@example.test' },
        '/args/message': { format: 'email', subject: 'Month-end', body: 'Hi Ines,\n\nThursday?\n\nRobin' },
        '/args/message/compose': null,
        '/args/send_after': null,
        '/follows': null,
    },
    doubts: [
        {
            source: 'ask_person',
            by: { type: 'role', id: 'writer' },
            role: null,
            code: 'sensitive_topic',
            note: 'She asked about the price.',
            line: null,
        },
    ],
};

describe('the count line and the header', () => {
    it('counts what waits in the needs card words, each list its own floor', () => {
        expect(countLine(needs(null))).toBe('1 approval and 1 question waiting for your decision');
        expect(countLine(needs(null, { approvals: 1000, approvals_more: true, questions: 0 }))).toBe(
            '1000 or more approvals and 0 questions waiting for your decision',
        );
        expect(countLine(needs(null, { approvals: 0, questions: 0 }))).toBe('Nothing is waiting for your decision.');
        expect(countLine(needs(null, { approvals: null }))).toBeNull();
    });

    it('heads the card as Desktop does: Your decisions when nothing waits', () => {
        expect(needsHead(needs(null))).toBe('Waiting for your decision');
        expect(needsHead(needs(null, { approvals: 0, questions: 0 }))).toBe('Your decisions');
    });
});

describe('an opened letter', () => {
    it('says what it is, to whom, from where, its subject and its body whole, in Desktop words', () => {
        const opened = letter(emailPreview);
        if (opened?.kind !== 'approval') throw new Error('no letter');
        const words = openedLetter(opened, now, 'UTC');
        expect(words.title).toBe('Message');
        expect(words.who).toBe('Ines Duarte');
        expect(words.meta).toEqual(['Autumn outreach', '40 min']);
        expect(words.why).toBe('Approval is required for every operation of this kind for this agent.');
        expect(words.lines).toEqual([
            ['To', 'Ines Duarte, ines@example.test'],
            ['From', 'robin@example.test'],
            ['Channel', 'Email'],
        ]);
        expect(words.subject).toBe('Month-end');
        expect(words.body).toBe('Hi Ines,\n\nThursday?\n\nRobin');
        expect(words.doubts?.doubts).toHaveLength(1);
        expect(words.doubts?.doubts[0]?.note).toContain('She asked about the price.');
        expect(words.decide).toBe('Decide with the buttons right under this card.');
    });

    it('says where a follow-up goes, and that its own subject is not sent', () => {
        const opened = letter(
            {
                ...emailPreview,
                highlights: {
                    ...emailPreview.highlights,
                    '/follows': { work_item: 'wi_1', because: 'line_root' },
                },
            },
            { followed: { subject: 'Notes from the meetup', at: '2026-11-27T09:00:00Z' } },
        );
        if (opened?.kind !== 'approval') throw new Error('no letter');
        const words = openedLetter(opened, now, 'UTC');
        expect(words.lines.find(([label]) => label === 'Follows')?.[1]).toContain('Notes from the meetup');
        expect(words.subjectNotSent).toBe(true);
    });

    it('says the moment a letter waits for, and the message a reply answers', () => {
        const held = letter({
            ...emailPreview,
            highlights: { ...emailPreview.highlights, '/args/send_after': '2026-11-30T09:00:00Z' },
        });
        if (held?.kind !== 'approval') throw new Error('no letter');
        expect(openedLetter(held, now, 'UTC').lines).toContainEqual(['Not before', '30 Nov, 09:00']);

        const reply = letter(
            {
                contact: { name: 'Kai Lindt', channel: 'email', value: 'kai@example.test' },
                highlights: {
                    '/contacts/0/channels/0/value': 'kai@example.test',
                    '/args/channel': 'email',
                    '/args/thread': { external_id: 't_501' },
                    '/args/reply_to_message': { external_id: 'm_77' },
                    '/args/body': 'Thanks Kai, Thursday at ten works for me.',
                },
            },
            { operation: 'conversation.reply', to: 'Kai Lindt' },
        );
        if (reply?.kind !== 'approval') throw new Error('no letter');
        const words = openedLetter(reply, now, 'UTC');
        expect(words.title).toBe('Reply');
        expect(words.lines).toContainEqual(['From', 'the account this conversation is in']);
        expect(words.lines).toContainEqual(['In reply to', 'the message m_77']);
        expect(words.body).toBe('Thanks Kai, Thursday at ten works for me.');
    });

    it('says one the card does not draw whole is decided in Jason Desktop or in words', () => {
        const opened = letter(emailPreview, { whole: false, mark: null });
        if (opened?.kind !== 'approval') throw new Error('no letter');
        expect(openedLetter(opened, now, 'UTC').decide).toBe(
            'The card does not show all of this one, so it is decided in Jason Desktop, or in words.',
        );
    });

    it('draws a search by what it does, with no letter', () => {
        const opened = letter(
            { intent: 'Find people for this agent', highlights: { '/args/count': 50 } },
            { operation: 'audience.search', whole: false, mark: null },
        );
        if (opened?.kind !== 'approval') throw new Error('no letter');
        const words = openedLetter(opened, now, 'UTC');
        expect(words.body).toBeNull();
        expect(words.intent).toBe('Find people for this agent');
    });
});

describe('the sentence under an opened item, by where the card stands', () => {
    it('inline, points at the buttons right under the card', () => {
        const opened = letter(emailPreview);
        if (opened?.kind !== 'approval') throw new Error('no letter');
        expect(openedLetter(opened, now, 'UTC', false).decide).toBe('Decide with the buttons right under this card.');
    });

    it("in the pane, points at the buttons under the card's row in the conversation", () => {
        const opened = letter(emailPreview);
        if (opened?.kind !== 'approval') throw new Error('no letter');
        expect(openedLetter(opened, now, 'UTC', true).decide).toBe(
            "Decide with the buttons under this card's row in the conversation.",
        );
    });

    it('with no mark, says it is decided elsewhere in either place', () => {
        const opened = letter(emailPreview, { whole: false, mark: null });
        if (opened?.kind !== 'approval') throw new Error('no letter');
        const elsewhere = 'The card does not show all of this one, so it is decided in Jason Desktop, or in words.';
        expect(openedLetter(opened, now, 'UTC', false).decide).toBe(elsewhere);
        expect(openedLetter(opened, now, 'UTC', true).decide).toBe(elsewhere);
    });

    it('holds for a question too', () => {
        const opened = needs({
            kind: 'question',
            id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
            question: 'Keep Friday?',
            options: [{ label: 'Keep Friday', detail: null }],
            mark: '5ab9ac37e9704973',
        }).opened;
        if (opened?.kind !== 'question') throw new Error('no question');
        expect(openedQuestion(opened, now, false).decide).toBe('Decide with the buttons right under this card.');
        expect(openedQuestion(opened, now, true).decide).toBe(
            "Decide with the buttons under this card's row in the conversation.",
        );
    });
});

describe('an opened question', () => {
    it('says its sentence and each option with its detail', () => {
        const opened = needs({
            kind: 'question',
            id: 'dec_01ARZ3NDEKTSV4RRFFQ69G5F01',
            campaign: { id: 'cmp_01ARZ3NDEKTSV4RRFFQ69G5F01', name: 'Autumn outreach' },
            since: '2026-11-29T08:00:00Z',
            to: 'Kai Lindt',
            question: 'Keep the follow-up for Friday?',
            options: [
                { label: 'Keep Friday', detail: 'The letter goes Friday morning.' },
                { label: 'Move it to Monday', detail: null },
            ],
            mark: '5ab9ac37e9704973',
        }).opened;
        if (opened?.kind !== 'question') throw new Error('no question');
        const words = openedQuestion(opened, now);
        expect(words.question).toBe('Keep the follow-up for Friday?');
        expect(words.meta).toEqual(['Kai Lindt', 'Autumn outreach', '2 h']);
        expect(words.options).toEqual([
            { label: 'Keep Friday', detail: 'The letter goes Friday morning.' },
            { label: 'Move it to Monday', detail: null },
        ]);
        expect(words.decide).toBe('Decide with the buttons right under this card.');
    });
});

describe('an item that no longer waits', () => {
    it('says what became of it and who settled it', () => {
        const facts = needs(null, {
            settled: {
                kind: 'approval',
                id: 'apr_01ARZ3NDEKTSV4RRFFQ69G5F01',
                status: 'approved',
                by: { type: 'human', id: 'ada' },
            },
        });
        expect(settledLine(facts)).toBe('This approval no longer waits: it was approved by ada.');
        expect(settledLine(needs(null))).toBeNull();
    });
});
