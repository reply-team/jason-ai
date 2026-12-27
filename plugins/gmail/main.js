// The Gmail provider: letters from the person's own mailbox, one work item one letter to one person, and the answers to them. curl
// speaks SMTP and IMAP to Gmail (modules/curl.js) with an app password. A letter to send is written by modules/mail.js; the mailbox
// is read by modules/mailbox.js alone, and a letter somebody else wrote by modules/incoming.js.
//
// A letter's Message-ID is made of Jason's own identifiers: the work item, the campaign and the contact. So every attempt of a
// send carries the same one, a repeat finds the letter an earlier attempt sent, and an answer names, in its References, whose
// letter it answers (modules/mark.js). Nothing is stored, and no address stands in an identifier.

import * as conversation from "./modules/conversation.js";
import * as curl from "./modules/curl.js";
import * as feed from "./modules/feed.js";
import * as incoming from "./modules/incoming.js";
import * as mail from "./modules/mail.js";
import * as mailbox from "./modules/mailbox.js";
import * as mark from "./modules/mark.js";

// The one mailbox, as sender.list names it and a send names its sender.
const MAILBOX = "mailbox";

const SEND_SECONDS = 45;

// How long after a lost attempt began a letter the mailbox does not show yet may still appear in it.
const SETTLES_MS = 60000;

const TROUBLES = {
  lost: { class: "ambiguous", code: "provider_answer_lost", says: "Gmail gave no answer after it was handed the letter, so it may have gone" },
  password_refused: {
    class: "blocked", code: "provider_blocked", says: "Gmail does not accept the address and the app password",
    block: { scope: "account", reason: "credential", link: "https://myaccount.google.com/apppasswords" },
  },
  limit: {
    class: "blocked", code: "provider_blocked", says: "Gmail says the mailbox has sent as much as it may for now",
    block: { scope: "sender", sender_external_id: MAILBOX, channel: "email", reason: "limit" },
  },
  busy: { class: "transient", code: "rate_limited", says: "Gmail refused for now" },
  unavailable: { class: "transient", code: "provider_unavailable", says: "Gmail could not be reached, or did not answer in time" },
  refused: { class: "permanent", code: "provider_call_failed", says: "Gmail or curl refused the call" },
  too_long: { class: "transient", code: "provider_unavailable", says: "Gmail's answer was longer than curl reads" },
  too_large: { class: "permanent", code: "provider_call_failed", says: "Gmail's answer was larger than a plugin may read" },
  certificate: { class: "permanent", code: "provider_call_failed", says: "the server's certificate could not be verified, so nothing was handed over" },
  not_started: { class: "permanent", code: "provider_call_failed", says: "curl did not start" },
  no_mail: { class: "permanent", code: "provider_call_failed", says: "the curl on this computer cannot send or read mail, because it was built without SMTP or IMAP: install the full curl package, then run `jason plugin reload`" },
};

// The same in the events contract's four codes; what is not here is events_unreachable, and read again later.
const EVENTS = { password_refused: "events_unauthorized", no_mail: "events_unsupported" };

function fail(kind, code, message, ids) {
  throw host.fail({ class: kind, code, message, ...(ids ? { external_ids: ids } : {}) });
}

function raise(answer, ids) {
  const trouble = TROUBLES[answer.trouble];
  throw host.fail({
    class: trouble.class,
    code: trouble.code,
    message: trouble.says + " (" + answer.code + ")",
    ...(trouble.block ? { block: trouble.block } : {}),
    ...(ids ? { external_ids: ids } : {}),
  });
}

// The mailbox the person named, with its password. Google shows an app password in groups of four; the spaces, of
// whatever kind they are copied as, are not part of it.
function account(refuse = fail) {
  const address = (host.config("address") || "").trim();
  const password = (host.config("app_password") || "").replace(/\s/g, "");
  if (address === "" || password === "") {
    refuse("permanent", "unauthorized", "no mailbox is set: the plugin needs its settings address and app_password");
  }
  if (!mail.isAddress(address)) {
    refuse("permanent", "provider_call_failed", "the setting address is not one plain email address");
  }
  if (!/^[\x21-\x7e]{1,128}$/.test(password)) {
    refuse("permanent", "provider_call_failed", "the setting app_password holds a character no app password has");
  }
  const name = (host.config("name") || "").trim();
  if (/[\u0000-\u001f\u007f\u2028\u2029]/.test(name) || name.length > 200) {
    refuse("permanent", "provider_call_failed", "the setting name is not one line of at most 200 characters");
  }
  return { address, password, name: name === "" ? null : name };
}

export function invoke(operation, input, context) {
  switch (operation) {
    case "sender.list":
      return senders(input.args, context);
    case "message.send":
      return send(input, context);
    case "conversation.get":
      return get(input.args, context);
    case "conversation.list":
      return list(input, context);
    case "conversation.reply":
      return reply(input, context);
    case "events.read":
      return events(input, context);
    default:
      throw host.fail({ class: "validation", code: "unknown_operation", message: "unknown operation " + operation });
  }
}

function senders(args, context) {
  if (args.sender_channel === "linkedin") {
    fail("permanent", "feature_unavailable", "a Gmail mailbox sends email and nothing on LinkedIn");
  }
  const mine = account();
  const answer = curl.read(mine, Math.min(45, left(context) - 8), [{ folder: "INBOX", command: "NOOP" }]);
  if (answer.trouble && answer.trouble !== "password_refused") {
    raise(answer);
  }
  const signedIn = !answer.trouble;
  const item = {
    external_id: MAILBOX,
    channel: "email",
    name: mine.name,
    address: mine.address,
    status: signedIn ? "active" : "disconnected",
    owner: "own",
    vendor: { status: signedIn ? "signed_in" : "password_refused" },
  };
  return {
    result: {
      items: args.offset === 0 ? [item] : [],
      has_more: false,
      channels: { email: "listed", linkedin: args.sender_channel === "email" ? "not_asked" : "not_included" },
      vendor: { ordering: "email_then_linkedin" },
    },
  };
}

function send(input, context) {
  const { args } = input;
  const person = input.contacts[0];
  if (args.channel !== "email") {
    fail("permanent", "feature_unavailable", "a Gmail mailbox sends email and nothing on LinkedIn; nothing was sent");
  }
  const mine = account();
  if (args.sender.external_id !== MAILBOX) {
    fail("permanent", "sender_not_found", "this plugin sends from one mailbox, listed as " + MAILBOX + "; nothing was sent");
  }
  if (args.sender.address === null || args.sender.address.toLowerCase() !== mine.address.toLowerCase()) {
    fail("validation", "sender_mismatch", "the sender's address is not the mailbox the plugin is set to; nothing was sent");
  }
  // The person's identifier here is Jason's own, so a pin that says another is not this package's.
  if (person.external_ids.contact !== undefined && person.external_ids.contact !== person.id) {
    fail("permanent", "contact_not_found", "the identifier pinned for this person is not one this plugin gives; nothing was sent");
  }
  const to = person.channels[0].value.trim();
  if (!mail.isAddress(to)) {
    fail("validation", "invalid_channel_value", "the person's address is not one plain ASCII email address; nothing was sent");
  }
  if (args.message.body.includes("\u0000") || args.message.subject.includes("\u0000")) {
    fail("validation", "message_invalid", "the letter holds a NUL character; nothing was sent");
  }

  const ids = { contact: person.id };
  const id = mark.make(input.idempotency_key, input.campaign.id, person.id, mine.address);
  if (id.length > 256) {
    fail("permanent", "provider_call_failed", "the mailbox's domain is too long; nothing was sent");
  }
  const done = () => ({
    result: {
      items: [{
        contact_id: person.id,
        status: "sent",
        reference: id,
        channel: "email",
        format: "email",
        sender_external_id: MAILBOX,
        message: { external_id: id, sent_at: null },
        external_ids: { contact: person.id, send: id },
      }],
    },
    external_ids: { contact: person.id, send: id },
  });

  const box = mailbox.open(mine, () => left(context), (answer) => raise(answer, ids));
  if (context.attempt_number > 1 && alreadySent(box, id, context, ids)) {
    host.log("info", "found the letter an earlier attempt sent; nothing was sent again");
    return done();
  }

  const followed = input.follows && input.follows.reference ? thread(box, mine, input.follows.reference, person, to, ids) : null;
  const headers = [
    ...opening(mine, to, id),
    "Subject: " + (followed === null ? mail.subject(args.message.subject) : followed.subject),
  ];
  if (followed !== null) {
    headers.push("In-Reply-To: " + followed.id, "References: " + followed.references.join("\r\n "));
  }

  hand(mine, to, headers, args.message.body, context, ids);
  return done();
}

// The headers every letter begins with.
function opening(mine, to, id) {
  return [
    "From: " + (mine.name === null ? "" : mail.encoded(mine.name) + " ") + "<" + mine.address + ">",
    "To: <" + to + ">",
    "Date: " + mail.date(new Date()),
    "Message-ID: " + id,
  ];
}

function left(context) {
  return Math.floor((new Date(context.deadline).getTime() - Date.now()) / 1000);
}

// Hands a letter over, or fails. curl's limit ends before the invocation's, so a send cut short is still said to be one.
function hand(mine, to, headers, text, context, ids) {
  const seconds = left(context) - 10;
  if (seconds < 15) {
    fail("transient", "provider_unavailable", "too little time was left to send; nothing was sent", ids);
  }
  const answer = curl.send(mine, Math.min(SEND_SECONDS, seconds), { to, headers, body: mail.body(text) });
  if (answer.trouble) {
    raise(answer, ids);
  }
}

// Whether an earlier attempt's letter is in the mailbox. An absence right after a lost attempt settles nothing yet.
function alreadySent(box, id, context, ids) {
  const folder = box.folder("all") || box.folder("sent");
  if (folder === null) {
    fail("permanent", "send_not_settled",
      "the mailbox shows no All Mail or Sent folder over IMAP, so whether an earlier attempt sent the letter cannot be told; nothing was sent now", ids);
  }
  if (box.find(folder, id) !== null) {
    return true;
  }
  if (context.unsettled_since && Date.now() - new Date(context.unsettled_since).getTime() < SETTLES_MS) {
    fail("transient", "provider_unavailable", "an earlier attempt may still be reaching the mailbox; nothing was sent now", ids);
  }
  return false;
}

// The letter to follow, as the mailbox holds it: one this plugin sent, to this person at this address.
function thread(box, mine, reference, person, to, ids) {
  const letter = mark.read(reference, mine.address);
  if (letter === null || letter.contact !== person.id) {
    fail("permanent", "follows_not_found", "the letter to follow is not one this plugin sent to this person; nothing was sent", ids);
  }
  const folder = box.folder("all") || box.folder("sent");
  const uid = folder === null ? null : box.find(folder, reference);
  const [held] = uid === null ? [] : box.heads(folder, [uid], "SUBJECT TO REFERENCES");
  if (held === undefined) {
    fail("permanent", "follows_not_found", "the mailbox does not show the letter to follow; nothing was sent", ids);
  }
  const all = incoming.fields(held.head);
  if (!incoming.addresses(incoming.first(all, "to"), 10).includes(to.toLowerCase())) {
    fail("permanent", "follows_not_found", "the letter to follow went to another address; nothing was sent", ids);
  }
  const subject = mail.replySubject(incoming.first(all, "subject") || "");
  if (subject === null) {
    fail("permanent", "follows_not_placed", "the subject of the letter to follow could not be read; nothing was sent", ids);
  }
  const earlier = (incoming.first(all, "references") || "").split(/\s+/).filter((each) => mark.read(each, mine.address) !== null && each !== reference);
  return { id: reference, subject, references: [...earlier.slice(-10), reference] };
}

// The conversations in which a letter of the plugin's was answered: a person's, or a campaign's. Their identifiers here are Jason's own, so a
// campaign is linked by naming it by its own identifier, and any other is one the mailbox holds nothing of. Every one listed was written into
// by the other side, whichever `source` is asked for.
function list(input, context) {
  const { args } = input;
  const named = args.campaign ? args.campaign.external_id : null;
  const pinned = input.campaign && input.campaign.external_ids.campaign;
  const contact = input.contacts ? input.contacts[0].external_ids.contact : null;
  if (contact === undefined) {
    fail("permanent", "contact_not_linked", "this plugin has written nothing to this person");
  }
  const campaign = contact === null ? pinned || named : null;
  const linked = contact === null && !pinned ? { external_ids: { campaign } } : {};
  const mine = account();
  const page = (items, more) => ({ result: { items, has_more: more, vendor: { ordering: "last_activity_desc" } }, ...linked });
  if (args.thread_channel === "linkedin" || args.category || !(contact === null ? mark.isCampaign(campaign) : mark.isContact(contact))) {
    return page([], false);
  }

  const box = mailbox.open(mine, () => left(context), raise);
  const all = conversation.list(box, mine, { contact, campaign }, args.since ? new Date(args.since).getTime() : null);
  const items = [];
  let weight = 8192;
  for (const each of all.slice(args.offset, args.offset + args.limit)) {
    const item = {
      external_id: each.thread,
      channel: "email",
      subject: conversation.cut(each.subject, 1000) || null,
      preview: null,
      last_activity_at: new Date(each.moment).toISOString(),
      unread: each.unread,
      contact: { external_id: each.contact, name: null },
      campaign_external_id: each.campaign,
      has_meeting_intent: null,
      vendor: { is_last_message_planned: null, state: null, category: null },
    };
    weight += conversation.weigh(item);
    if (items.length > 0 && weight > 786432) {
      break;
    }
    items.push(item);
  }
  return page(items, args.offset + items.length < all.length);
}

// One of the plugin's own conversations, the oldest letter first. A letter whose text cannot be read is there without it.
function get(args, context) {
  const mine = account();
  const box = mailbox.open(mine, () => left(context), (answer) => {
    if (answer.trouble === "too_large") {
      fail("permanent", "provider_answer_too_large", "a letter of the conversation is larger than a plugin may read");
    }
    raise(answer);
  });
  const held = conversation.read(box, mine, args.thread.external_id);
  if (held === null) {
    fail("permanent", "conversation_not_found", NOT_OURS);
  }
  const messages = [];
  let weight = 8192;
  box.letters(held.folder, held.letters.slice(args.offset, args.offset + args.limit), (letter, source) => {
    const message = conversation.message(letter, source);
    weight += conversation.weigh(message);
    if (messages.length > 0 && weight > 786432) {
      return false;
    }
    messages.push(message);
    // Another run would be cut short by the time that is left: the page ends here, and the next one goes on.
    return left(context) > 15;
  });
  return {
    result: {
      thread: {
        external_id: args.thread.external_id,
        channel: "email",
        subject: conversation.cut(held.letters[0].subject, 1000) || null,
        contact: { external_id: held.sent[held.sent.length - 1].mark.contact, name: null },
        campaign_external_id: held.sent[held.sent.length - 1].mark.campaign,
        unread: held.letters.some((each) => !each.seen && !each.own),
        vendor: { category: null, has_ai_draft: false },
      },
      messages,
      has_more: args.offset + messages.length < held.letters.length,
      vendor: { ordering: "oldest_first" },
    },
  };
}

const NOT_OURS = "the mailbox holds no conversation of this identifier in which a letter this plugin sent was answered or followed up";

// An answer in one of the plugin's own conversations, to the person it wrote to there and to nobody else on it.
function reply(input, context) {
  const { args } = input;
  const person = input.contacts[0];
  if (args.channel !== "email") {
    fail("validation", "channel_mismatch", "a Gmail conversation is on email; nothing was sent");
  }
  if (args.body.includes("\u0000")) {
    fail("validation", "message_invalid", "the answer holds a NUL character; nothing was sent");
  }
  const mine = account();
  const held = conversation.read(mailbox.open(mine, () => left(context), raise), mine, args.thread.external_id);
  if (held === null) {
    fail("permanent", "conversation_not_found", NOT_OURS + "; nothing was sent");
  }
  const to = person.channels[0].value.trim();
  const pinned = person.external_ids.contact === undefined || person.external_ids.contact === person.id;
  if (!pinned || !mail.isAddress(to) || !held.sent.some((each) => each.mark.contact === person.id && each.to.includes(to.toLowerCase()))) {
    fail("validation", "thread_contact_mismatch", "this plugin wrote to somebody else, or to another address, in this conversation; nothing was sent");
  }
  const ids = { contact: person.id };
  // Under a letter of the plugin's own or an answer to one, never under anything else that stands there.
  const letters = held.letters.filter((each) => each.mark !== null || each.answers);
  const answered = args.reply_to_message ? letters.find((each) => each.id === args.reply_to_message.external_id) : letters[letters.length - 1];
  if (answered === undefined) {
    fail("permanent", "provider_call_failed", "the letter to answer is not in the conversation, or is neither this plugin's nor an answer to one; nothing was sent", ids);
  }
  const id = mark.make(input.idempotency_key, input.campaign.id, person.id, mine.address);
  hand(mine, to, [...opening(mine, to, id), ...conversation.answering(answered)], args.body, context, ids);
  return {
    result: {
      items: [{
        contact_id: person.id,
        status: "sent",
        thread_external_id: args.thread.external_id,
        channel: "email",
        message: { external_id: id, sent_at: null },
        external_ids: ids,
      }],
    },
    external_ids: ids,
  };
}

// The answers to this plugin's letters that reached the mailbox after the cursor, or since a moment, each a thread the other side
// moved. Gmail is asked, in numbers, for the letters that say they answer one of the plugin's and for those in a conversation answered
// lately; any other leaves nothing: no event, no count and no line, and none of its headers is read.
function events(input, context) {
  const refuse = (kind, code, message) => fail("permanent", code === "unauthorized" ? "events_unauthorized" : "events_unsupported", message);
  const unknown = () => fail("permanent", "events_cursor_unknown", "the mailbox numbers its letters anew, or the cursor is not one this plugin wrote");
  const at = (moment) => (moment === null ? null : new Date(moment).getTime());
  const mine = account(refuse);
  const place = input.cursor === null
    ? { validity: null, uid: 0, since: at(input.since), until: at(input.until) }
    : feed.read(input.cursor) || unknown();
  const box = mailbox.open(mine, () => left(context), (answer) => {
    const code = EVENTS[answer.trouble];
    fail(code === undefined ? "transient" : "permanent", code || "events_unreachable", TROUBLES[answer.trouble].says + " (" + answer.code + ")");
  });
  const folder = box.folder("all");
  if (folder === null) {
    fail("permanent", "events_unsupported", "the mailbox does not show All Mail over IMAP: show it in IMAP in Gmail's settings, under Labels");
  }

  const read = box.news(folder, mark.tail(mine.address), place);
  if (place.validity !== null && read.validity !== place.validity) {
    unknown();
  }
  const some = read.uids.slice(0, Math.min(mailbox.HEADS, input.limit));
  const letters = box.heads(folder, some, "FROM IN-REPLY-TO REFERENCES X-FAILED-RECIPIENTS")
    .filter((letter) => !letter.draft && feed.within(place, letter.moment))
    .map((letter) => ({ ...letter, answer: incoming.answers(letter.head, mine.address) }))
    .filter((letter) => letter.answer !== null);

  // An answer that does not say what it answers is one if it comes from the address that letter went to.
  const asked = letters.filter((letter) => !letter.answer.sure && mail.isAddress(letter.answer.from));
  const went = box.went(folder, asked.map((letter) => ({ id: letter.answer.mark.id, to: letter.answer.from })));
  const known = new Set(asked.filter((letter, index) => went[index]));
  const found = letters.filter((letter) => letter.answer.sure || known.has(letter)).map((letter) => ({
    kind: "thread_moved",
    id: null,
    occurred_at: new Date(letter.moment).toISOString(),
    thread: letter.thread,
    contact: letter.answer.mark.contact,
    campaign: null,
    moved_by: "other_side",
    channel: "email",
    unread: !letter.seen,
    has_meeting_intent: null,
  }));

  // The cursor stands behind the last letter looked at. Once nothing is left, the next read starts at the letters still to come,
  // whatever this one began from.
  const last = some.length < read.uids.length ? some[some.length - 1] : read.to;
  const more = last < read.next - 1;
  const cursor = more ? { ...place, validity: read.validity, uid: last } : { validity: read.validity, uid: read.next - 1, since: null };
  return { result: { events: found, cursor: feed.write(cursor), has_more: more } };
}
