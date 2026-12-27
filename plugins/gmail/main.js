// The Gmail provider: letters from the person's own mailbox, one work item one letter to one person. curl speaks SMTP and IMAP
// to Gmail (modules/curl.js) with an app password; the letter's own format is in modules/mail.js.
//
// A letter's Message-ID is made of Jason's own identifiers: the work item, the campaign and the contact. So every attempt of a
// send carries the same one, a repeat finds the letter an earlier attempt sent, and an answer names, in its References, whose
// letter it answers (modules/mark.js). Nothing is stored, and no address stands in an identifier.

import * as curl from "./modules/curl.js";
import * as mail from "./modules/mail.js";
import * as mark from "./modules/mark.js";

// The one mailbox, as sender.list names it and a send names its sender.
const MAILBOX = "mailbox";

const READ_SECONDS = 15;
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
  certificate: { class: "permanent", code: "provider_call_failed", says: "the server's certificate could not be verified, so nothing was handed over" },
  not_started: { class: "permanent", code: "provider_call_failed", says: "curl did not start" },
  no_mail: { class: "permanent", code: "provider_call_failed", says: "the curl on this computer cannot send or read mail, because it was built without SMTP or IMAP: install the full curl package, then run `jason plugin reload`" },
};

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

// The mailbox the person named, with its password. Google shows an app password in groups of four; the spaces are not part of it.
function account() {
  const address = (host.config("address") || "").trim();
  const password = (host.config("app_password") || "").replace(/ /g, "");
  if (address === "" || password === "") {
    fail("permanent", "unauthorized", "no mailbox is set: the plugin needs its settings address and app_password");
  }
  if (!mail.isAddress(address)) {
    fail("permanent", "provider_call_failed", "the setting address is not one plain email address");
  }
  if (!/^[\x21-\x7e]{1,128}$/.test(password)) {
    fail("permanent", "provider_call_failed", "the setting app_password holds a character no app password has");
  }
  const name = (host.config("name") || "").trim();
  if (/[\u0000-\u001f\u007f\u2028\u2029]/.test(name) || name.length > 200) {
    fail("permanent", "provider_call_failed", "the setting name is not one line of at most 200 characters");
  }
  return { address, password, name: name === "" ? null : name };
}

export function invoke(operation, input, context) {
  switch (operation) {
    case "sender.list":
      return senders(input.args);
    case "message.send":
      return send(input, context);
    default:
      throw host.fail({ class: "validation", code: "unknown_operation", message: "unknown operation " + operation });
  }
}

function senders(args) {
  if (args.sender_channel === "linkedin") {
    fail("permanent", "feature_unavailable", "a Gmail mailbox sends email and nothing on LinkedIn");
  }
  const mine = account();
  const answer = curl.read(mine, READ_SECONDS, "INBOX", "NOOP");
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

  if (context.attempt_number > 1 && alreadySent(mine, id, context, ids)) {
    host.log("info", "found the letter an earlier attempt sent; nothing was sent again");
    return done();
  }

  const followed = input.follows && input.follows.reference ? thread(mine, input.follows.reference, person, to, ids) : null;
  const headers = [
    "From: " + (mine.name === null ? "" : mail.encoded(mine.name) + " ") + "<" + mine.address + ">",
    "To: <" + to + ">",
    "Subject: " + (followed === null ? mail.subject(args.message.subject) : followed.subject),
    "Date: " + mail.date(new Date()),
    "Message-ID: " + id,
  ];
  if (followed !== null) {
    headers.push("In-Reply-To: " + followed.id, "References: " + followed.references.join("\r\n "));
  }

  // curl's limit ends before the invocation's, so a send cut short is still said to be one.
  const left = Math.floor((new Date(context.deadline).getTime() - Date.now()) / 1000) - 10;
  if (left < 15) {
    fail("transient", "provider_unavailable", "too little time was left to send; nothing was sent", ids);
  }
  const answer = curl.send(mine, Math.min(SEND_SECONDS, left), { to, headers, body: mail.body(args.message.body) });
  if (answer.trouble) {
    raise(answer, ids);
  }
  return done();
}

// Whether an earlier attempt's letter is in the mailbox. An absence right after a lost attempt settles nothing yet.
function alreadySent(mine, id, context, ids) {
  const mailbox = lettersMailbox(mine, ids);
  if (mailbox === null) {
    fail("permanent", "send_not_settled",
      "the mailbox shows no All Mail or Sent folder over IMAP, so whether an earlier attempt sent the letter cannot be told; nothing was sent now", ids);
  }
  if (find(mine, mailbox, id, ids) !== null) {
    return true;
  }
  if (context.unsettled_since && Date.now() - new Date(context.unsettled_since).getTime() < SETTLES_MS) {
    fail("transient", "provider_unavailable", "an earlier attempt may still be reaching the mailbox; nothing was sent now", ids);
  }
  return false;
}

// The letter to follow, as the mailbox holds it: one this plugin sent, to this person at this address.
function thread(mine, reference, person, to, ids) {
  const letter = mark.read(reference, mine.address);
  if (letter === null || letter.contact !== person.id) {
    fail("permanent", "follows_not_found", "the letter to follow is not one this plugin sent to this person; nothing was sent", ids);
  }
  const mailbox = lettersMailbox(mine, ids);
  const uid = mailbox === null ? null : find(mine, mailbox, reference, ids);
  if (uid === null) {
    fail("permanent", "follows_not_found", "the mailbox does not show the letter to follow; nothing was sent", ids);
  }
  const answer = curl.headers(mine, READ_SECONDS, mailbox, uid, ["SUBJECT", "TO", "REFERENCES"]);
  if (answer.trouble) {
    raise(answer, ids);
  }
  const sentTo = mail.field(answer.text, "To");
  if (sentTo === null || sentTo.replace(/^.*<|>.*$/g, "").toLowerCase() !== to.toLowerCase()) {
    fail("permanent", "follows_not_found", "the letter to follow went to another address; nothing was sent", ids);
  }
  const held = mail.field(answer.text, "Subject");
  const subject = held === null ? null : mail.replySubject(held);
  if (subject === null) {
    fail("permanent", "follows_not_placed", "the subject of the letter to follow could not be read; nothing was sent", ids);
  }
  const earlier = (mail.field(answer.text, "References") || "").split(/\s+/).filter((each) => mark.read(each, mine.address) !== null && each !== reference);
  return { id: reference, subject, references: [...earlier.slice(-10), reference] };
}

// The folder that holds every letter, or else the sent ones. Its name is in the account's language, so it is found by what LIST
// says it is for (https://developers.google.com/workspace/gmail/imap/imap-extensions), or null where IMAP shows neither.
function lettersMailbox(mine, ids) {
  const answer = curl.read(mine, READ_SECONDS, "", 'LIST "" "*"');
  if (answer.trouble) {
    raise(answer, ids);
  }
  const named = {};
  for (const line of answer.text.split(/\r?\n/)) {
    const found = /^\* LIST \(([^)]*)\) (?:"[^"]*"|NIL) (?:"((?:[^"\\]|\\.)*)"|([^\s"{]+))$/.exec(line);
    const use = found && /\\(All|Sent)(?= |$)/i.exec(found[1]);
    if (use) {
      named[use[1].toLowerCase()] = found[2] === undefined ? found[3] : found[2].replace(/\\(.)/g, "$1");
    }
  }
  return named.all || named.sent || null;
}

// The UID of the letter with this Message-ID in one folder, or null.
function find(mine, mailbox, id, ids) {
  const answer = curl.read(mine, READ_SECONDS, mailbox, 'UID SEARCH HEADER Message-ID "' + id + '"');
  if (answer.trouble) {
    raise(answer, ids);
  }
  const found = /^\* SEARCH((?: \d+)*)\s*$/m.exec(answer.text);
  if (found === null) {
    raise({ trouble: "unavailable", code: "no search result" }, ids);
  }
  const uids = found[1].trim();
  return uids === "" ? null : uids.split(" ")[0];
}
