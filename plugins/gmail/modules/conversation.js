// Gmail's conversations that are this plugin's own: those with a letter that answers one the plugin sent, its own follow-up among them.
// Any other is not read, nor is a letter of it asked for.

import * as incoming from "./incoming.js";
import * as mail from "./mail.js";
import * as mark from "./mark.js";
import { HEADS } from "./mailbox.js";

const FIELDS = "FROM TO CC SUBJECT MESSAGE-ID IN-REPLY-TO REFERENCES X-FAILED-RECIPIENTS";

const TEXT = 12000;

// { folder, letters, sent }: every letter of the conversation, the last hundred where it is longer (Gmail begins a new one there), the oldest
// first, and those this plugin sent, here or, where an answer began a conversation of its own, elsewhere. Null where the mailbox holds no such conversation, or it is not the plugin's own, or
// nothing in it answers the plugin's letter yet; then no letter of it was asked for.
export function read(box, account, thread) {
  const folder = /^[1-9][0-9]{0,19}$/.test(thread) ? box.folder("all") : null;
  const found = folder === null ? { answers: [] } : box.conversation(folder, thread, mark.tail(account.address));
  if (found.answers.length === 0) {
    return null;
  }
  const [held] = judged(box, folder, [known(box.heads(folder, found.all.slice(-HEADS), FIELDS), account)], account);
  return held.sent.length === 0 ? null : { folder, ...held };
}

// The conversations that were answered, the one answered last first, each { thread, moment, unread, subject, contact, campaign }: a person's or a
// campaign's, by Jason's own identifier of either. A hundred at most, the newest, and two hundred letters of them. `moment` is when the last
// answer came, as an event of it says; a letter of the owner's or of the plugin's does not move it.
export function list(box, account, { contact, campaign }, since) {
  const folder = box.folder("all");
  if (folder === null) {
    return [];
  }
  const tail = mark.tail(account.address);
  const threads = box.answered(folder, contact === null ? [campaign + ".", tail] : [contact + "." + tail], since);
  const members = box.members(folder, threads);
  const letters = [];
  for (const thread of threads) {
    const some = members.filter((each) => each.thread === thread);
    if (letters.length > 0 && letters.length + some.length > 2 * HEADS) {
      break;
    }
    letters.push(...some.slice(-2 * HEADS));
  }
  const heads = [];
  for (let at = 0; at < letters.length; at += HEADS) {
    heads.push(...box.heads(folder, letters.slice(at, at + HEADS).map((each) => each.uid), FIELDS));
  }

  const read = threads.map((thread) => known(heads.filter((each) => each.thread === thread), account)).filter((each) => each.length > 0);
  const found = [];
  for (const held of judged(box, folder, read, account)) {
    const answers = held.letters.filter((each) => each.answers);
    const about = held.sent.map((each) => each.mark)
      .filter((each) => (contact === null ? each.campaign === campaign : each.contact === contact)).pop();
    const last = answers[answers.length - 1];
    if (about !== undefined && last !== undefined && (since === null || last.moment >= since)) {
      found.push({
        thread: last.thread,
        moment: last.moment,
        unread: held.letters.some((each) => !each.seen && !each.own),
        subject: held.letters[0].subject,
        contact: about.contact,
        campaign: about.campaign,
      });
    }
  }
  return found.sort((a, b) => b.moment - a.moment || (a.thread < b.thread ? -1 : 1));
}

// Conversations by their letters: { letters, sent } of each, `sent` the letters this plugin sent. Gmail begins a new conversation under a
// new subject, so an answer may stand in one with none of them; the letter it names, which is the plugin's, is then looked up by its whole
// Message-ID and counts as sent there, though it is no letter of that conversation. `answers` says of a letter that it is an answer to one of
// the plugin's: it says so itself, or it comes from an address the plugin wrote to there.
function judged(box, folder, conversations, account) {
  const held = conversations.map((letters) => ({ letters, sent: letters.filter((each) => each.mark !== null) }));
  const names = ({ letters }) => letters.filter((each) => !each.own && !each.notice && each.answer !== null && each.answer.sure).map((each) => each.answer.mark.id);
  const alone = held.filter((each) => each.sent.length === 0);
  const wanted = box.findAll(folder, [...new Set(alone.flatMap(names))].slice(0, HEADS));
  const lent = known(box.heads(folder, wanted, FIELDS), account).filter((each) => each.mark !== null);
  for (const each of alone) {
    each.sent = lent.filter((letter) => names(each).includes(letter.id));
  }
  for (const { letters, sent } of held) {
    const wrote = new Set(sent.flatMap((each) => each.to.map(mail.canonical)));
    for (const letter of letters) {
      letter.answers = !letter.own && !letter.notice
        && ((letter.answer !== null && letter.answer.sure) || (letter.from !== null && wrote.has(mail.canonical(letter.from))));
    }
  }
  return held;
}

// Letters by their heads, the oldest first. An unsent draft is no letter.
function known(heads, account) {
  const mailbox = mail.canonical(account.address);
  return heads
    .filter((each) => !each.draft)
    .map((each) => {
      const all = incoming.fields(each.head);
      const from = incoming.address(incoming.first(all, "from"));
      const id = incoming.first(all, "message-id");
      const own = from !== null && mail.canonical(from) === mailbox;
      return {
        uid: each.uid,
        thread: each.thread,
        moment: each.moment,
        seen: each.seen,
        size: each.size,
        from,
        own,
        id: id !== null && isId(id) ? id : null,
        to: incoming.addresses(incoming.first(all, "to"), 10),
        cc: incoming.addresses(incoming.first(all, "cc"), 10),
        subject: line(incoming.words(incoming.first(all, "subject") || "")),
        references: (incoming.first(all, "references") || "").split(/\s+/).filter(isId),
        mark: own && id !== null ? mark.read(id, account.address) : null,
        answer: incoming.answers(each.head, account.address),
        notice: incoming.notice(all),
      };
    })
    .sort((a, b) => a.moment - b.moment || a.uid - b.uid);
}

// A Message-ID that may stand in a header of ours, whoever wrote it.
function isId(text) {
  return /^<[!-;=?-~]{1,250}>$/.test(text);
}

// Text on one line, with nothing in it that would begin another.
function line(text) {
  return text.replace(/[\u0000-\u001f\u007f\u0085\u2028\u2029]+/g, " ").trim();
}

// The headers of an answer to one letter: its subject under "Re:", its Message-ID, and the letters above it, of which a long line
// keeps the first and the nearest.
export function answering(letter) {
  const headers = ["Subject: " + mail.subject("Re: " + cut(letter.subject.replace(/^(\s*re:)+\s*/i, ""), 900))];
  const above = [...letter.references.filter((each) => each !== letter.id), ...(letter.id === null ? [] : [letter.id])];
  if (letter.id !== null) {
    headers.push("In-Reply-To: " + letter.id);
  }
  if (above.length > 0) {
    headers.push("References: " + (above.length > 20 ? [above[0], ...above.slice(-19)] : above).join("\r\n "));
  }
  return headers;
}

// A letter as conversation.get answers one, its text at most 12000 characters. `source` is the letter as it stands.
export function message(letter, source) {
  const held = incoming.text(source);
  const text = held === null ? null : held.text;
  return {
    external_id: letter.id,
    direction: letter.own ? "outbound" : letter.from === null ? "unknown" : "inbound",
    sent_at: new Date(letter.moment).toISOString(),
    from: letter.from,
    to: letter.to.length === 0 ? null : letter.to,
    cc: letter.cc.length === 0 ? null : letter.cc,
    bcc: null,
    subject: letter.subject === "" ? null : cut(letter.subject, 1000),
    body: text === null ? null : cut(text, TEXT),
    truncated: text !== null && text.length > TEXT,
    vendor: { state: null, status_code: null, ai_sent_type: null },
  };
}

// The start of a text, cut where a character ends.
export function cut(text, most) {
  if (text.length <= most) {
    return text;
  }
  const last = text.charCodeAt(most - 1);
  return text.slice(0, last >= 0xd800 && last < 0xdc00 ? most - 1 : most);
}

// What a value costs in the runtime's measure of a result, never less: six bytes for every character it may escape.
export function weigh(value) {
  const text = JSON.stringify(value);
  let bytes = 0;
  for (let at = 0; at < text.length; at += 1) {
    const code = text.charCodeAt(at);
    bytes += code >= 0x7f || "<>&'\"+`".includes(text.charAt(at)) ? 6 : 1;
  }
  return bytes;
}
