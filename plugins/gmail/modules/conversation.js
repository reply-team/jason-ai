// One of Gmail's conversations that is this plugin's own: one that holds a letter the plugin sent. Any other is not read past the
// headers that say so.

import * as incoming from "./incoming.js";
import * as mail from "./mail.js";
import * as mark from "./mark.js";
import { HEADS } from "./mailbox.js";

const FIELDS = "FROM TO CC SUBJECT MESSAGE-ID REFERENCES X-FAILED-RECIPIENTS";

const TEXT = 12000;

// { folder, letters, sent }: every letter of the conversation, the last two hundred where it is longer (Gmail begins a new one after a
// hundred), the oldest first, and those of them this plugin sent. Null where the
// mailbox holds no such conversation, or it is not the plugin's own.
export function read(box, account, thread) {
  const folder = /^[1-9][0-9]{0,19}$/.test(thread) ? box.folder("all") : null;
  if (folder === null) {
    return null;
  }
  const mailbox = account.address.toLowerCase();
  const letters = box.heads(folder, box.conversation(folder, thread).slice(-HEADS), FIELDS)
    .filter((each) => each.thread === thread)
    .map((each) => {
      const all = incoming.fields(each.head);
      const from = incoming.address(incoming.first(all, "from"));
      const id = incoming.first(all, "message-id");
      return {
        uid: each.uid,
        moment: each.moment,
        seen: each.seen,
        size: each.size,
        from,
        own: from === mailbox,
        notice: incoming.notice(all),
        id: id !== null && isId(id) ? id : null,
        to: incoming.addresses(incoming.first(all, "to"), 10),
        cc: incoming.addresses(incoming.first(all, "cc"), 10),
        subject: line(incoming.words(incoming.first(all, "subject") || "")),
        references: (incoming.first(all, "references") || "").split(/\s+/).filter(isId),
        mark: from === mailbox && id !== null ? mark.read(id, mailbox) : null,
      };
    })
    .sort((a, b) => a.moment - b.moment || a.uid - b.uid);
  const sent = letters.filter((each) => each.mark !== null);
  return sent.length === 0 ? null : { folder, letters, sent };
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

// A letter as conversation.get answers one, its text at most 12000 characters. `source` is the letter as it stands, or null.
export function message(letter, source) {
  const held = source === null ? null : incoming.text(source);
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
