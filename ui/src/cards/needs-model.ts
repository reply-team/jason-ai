// Pure: what the Needs you card says of its answer. The count line, the header, the item's title and why it waits, the
// letter's lines, its doubts and where a follow-up goes are the words Desktop's Needs you and its chat cards write, taken
// from their own models; the lines Desktop has no words for (the moment a letter waits for, the message a reply answers)
// and the sentence that points at the buttons under the card are the card's own. Nothing here is markup.
import type { ApprovalSummary } from '../api/types';
import { needsLine } from '../console/card-model';
import { followedWords, followsOf, followsRow, followsSentence } from '../console/follows';
import { ageOf, channelWords, toApprovalDetail, toApprovalRow } from '../console/live';
import { t } from '../platform/i18n';
import { reasonLabel } from '../screens/attention/labels';
import { doubtWords, type DoubtWords } from '../screens/send-modes/model';
import { when } from '../time/format';
import type { NeedsFacts, OpenedApproval, OpenedQuestion } from './answer';

/** The card's header, as Desktop's chat card heads it: a read that finds nothing waiting is not headed "Waiting". */
export function needsHead(facts: NeedsFacts): string {
    return facts.approvals === 0 && facts.questions === 0 ? 'Your decisions' : 'Waiting for your decision';
}

/** The count line in the needs card's words, each list with its own floor; null where a list could not be read. */
export function countLine(facts: NeedsFacts): string | null {
    if (facts.approvals === null || facts.questions === null) return null;
    if (facts.approvals === 0 && facts.questions === 0) return 'Nothing is waiting for your decision.';
    return needsLine(
        { count: facts.approvals, more: facts.approvalsMore },
        { count: facts.questions, more: facts.questionsMore },
    );
}

/** The sentence under an item the card can hand to the strip, and under one it cannot. */
const underTheCard = 'Decide with the buttons right under this card.';
/** In the pane the card stands apart from the conversation, where the strip stays under the card's own row. */
const underTheRow = "Decide with the buttons under this card's row in the conversation.";
const pointer = (wide: boolean): string => (wide ? underTheRow : underTheCard);
/**
 * Where the host names a height and the card is taller, the person is told to read the item whole before deciding: the
 * page scrolls, but a host may clip it.
 */
const pointerTall = (what: 'letter' | 'question', wide: boolean): string =>
    `The card is taller than the conversation shows it: expand it and read the ${what} whole, then ${pointer(wide)
        .charAt(0)
        .toLowerCase()}${pointer(wide).slice(1)}`;
const elsewhere = 'The card does not show all of this one, so it is decided in Jason Desktop, or in words.';

/** An opened letter in words: what each part of the page draws, a value the preview does not carry being null. */
export interface LetterWords {
    /** What it does, in Desktop's word: Message, Reply, LinkedIn invite. */
    title: string;
    /** The person it is about, with "to" before them where it reaches them by a message. */
    who: string | null;
    to: boolean;
    meta: string[];
    why: string | null;
    doubts: { heading: string; doubts: DoubtWords[] } | null;
    /** The labelled lines over the letter, each label with its words. */
    lines: [string, string][];
    subject: string | null;
    /** Whether the subject is not sent, the letter going under the subject of the one it follows. */
    subjectNotSent: boolean;
    body: string | null;
    /** What will happen, where there is no letter to show. */
    intent: string | null;
    facts: string[];
    decide: string;
}

const record = (value: unknown): Record<string, unknown> | null =>
    value !== null && typeof value === 'object' && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
const text = (value: unknown): string | null => (typeof value === 'string' && value ? value : null);

export function openedLetter(
    opened: OpenedApproval,
    now: number,
    zone: string,
    wide = false,
    tall = false,
): LetterWords {
    const preview = { ...opened.preview };
    const operation = opened.operation ?? '';
    // Desktop's own row of the list, made from what the card was given, so its title and person are Desktop's.
    const summary: ApprovalSummary = {
        id: opened.id,
        work_item_id: '',
        campaign_id: opened.campaign?.id ?? '',
        operation,
        status: 'pending',
        reason: opened.reason ?? '',
        plugin_id: '',
        requested_at: opened.since ?? '',
        decided_at: null,
        decided_by: null,
        campaign_name: opened.campaign?.name ?? '',
        contact_name: opened.to,
    };
    const row = toApprovalRow(summary, now, preview);
    const detail = toApprovalDetail(preview, operation);
    const highlights = record(preview['highlights']);
    // On email, Desktop's Follows row as Desktop draws it. On any other channel the runtime still composes /follows; a new
    // letter there (no work item) is said in the same channel-neutral words, and a follow-up is not drawn, so the server
    // gives such a letter no mark.
    const email = detail.channel === channelWords('email');
    const composed = followsOf(highlights?.['/follows']);
    const follows = email
        ? followsRow(
              detail.follows,
              true,
              opened.followed === null ? null : followedWords(opened.followed, new Date(now)),
          )
        : composed !== null && composed.workItem === null
          ? { words: followsSentence(composed, null), subjectNotSent: false }
          : null;
    const sendAfter = text(highlights?.['/args/send_after']);
    const thread = text(record(highlights?.['/args/thread'])?.['external_id']);
    const answers = text(record(highlights?.['/args/reply_to_message'])?.['external_id']);
    const lines: [string, string][] = [
        ...(detail.to ? [['To', detail.to] as [string, string]] : []),
        ...(detail.from ? [['From', detail.from] as [string, string]] : []),
        ...(detail.channel ? [['Channel', detail.channel] as [string, string]] : []),
        ...(follows ? [[t('follows.row'), follows.words] as [string, string]] : []),
        ...(sendAfter ? [['Not before', when(new Date(sendAfter), new Date(now), zone)] as [string, string]] : []),
        ...(thread ? [['In the thread', thread] as [string, string]] : []),
        ...(answers ? [['In reply to', `the message ${answers}`] as [string, string]] : []),
    ];
    return {
        title: row.what,
        who: row.who,
        to: row.byMessage,
        meta: [opened.campaign?.name ?? null, opened.since ? ageOf(opened.since, now) : null].filter(
            (part): part is string => part !== null && part !== '',
        ),
        why: opened.reason ? reasonLabel(opened.reason) : null,
        doubts: doubtWords(preview),
        lines,
        subject: detail.subject,
        subjectNotSent: (follows?.subjectNotSent ?? false) && detail.subject !== null,
        body: detail.body,
        intent: detail.subject === null && detail.body === null ? detail.intent : null,
        facts: detail.facts,
        decide: opened.whole && opened.mark !== null ? (tall ? pointerTall('letter', wide) : pointer(wide)) : elsewhere,
    };
}

export interface QuestionWords {
    question: string;
    meta: string[];
    options: { label: string; detail: string | null }[];
    decide: string;
}

export function openedQuestion(opened: OpenedQuestion, now: number, wide = false, tall = false): QuestionWords {
    return {
        question: opened.question ?? opened.id,
        meta: [opened.to, opened.campaign?.name ?? null, opened.since ? ageOf(opened.since, now) : null].filter(
            (part): part is string => part !== null && part !== '',
        ),
        options: opened.options,
        decide: opened.mark !== null ? (tall ? pointerTall('question', wide) : pointer(wide)) : elsewhere,
    };
}

/** What became of the item the call named, where it no longer waits; null where there is none. */
export function settledLine(facts: NeedsFacts): string | null {
    const settled = facts.settled;
    if (settled === null) return null;
    const what = settled.kind === 'approval' ? 'This approval' : 'This question';
    const status = settled.status ? ` it was ${settled.status.replace(/_/g, ' ')}` : ' it was settled';
    const by = settled.by?.id ? ` by ${settled.by.id}` : '';
    return `${what} no longer waits:${status}${by}.`;
}
