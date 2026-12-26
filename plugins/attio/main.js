// The Attio subscriber: for each journal line about a person that it was granted, it finds the Attio person by email, looks
// whether it already wrote this fact on that person's notes, and if not adds one note to that person. It reads Jason
// through contact.get alone, writes nothing into Jason, and never changes or deletes anything in Attio. A message Jason sent,
// and no other kind, may also create the person, where the setting create_persons is true, and add the person to a list,
// where the setting list names one. The envelope it was handed goes on with one key of its own, `attio`, which says what
// became of the line.
//
// Attio finds a person by address through a query, a POST whose body carries the address, so no address is in any URL. The
// plugin host logs a request's path alone, and no log line, failure or envelope of this plugin carries an address either.
// The token travels in the Authorization header alone.

// Attio's API, on the one host its reference names for every workspace.
const HOST = "https://api.attio.com";
const V2 = HOST + "/v2";
const PEOPLE = V2 + "/objects/people/records";

// An address is unique among Attio's people, so one answer of SEARCH_LIMIT is more than a search should ever fill; one that is
// full may have more behind it. The guard before a create reads the newest NEWEST persons in one page. The replay check reads
// PAGE notes at a page, Attio's maximum, PAGES pages at most. Attio answers each note's content twice, as plain text and as
// markdown, so a page of notes longer than about 40,000 characters of Latin text each passes the plugin host's cap on an
// answer (4 MiB by default), is cut short, and ends attio_answer_unreadable with no note written. ENTRIES is Attio's maximum
// for the lists a person is in.
const SEARCH_LIMIT = 10;
const NEWEST = 100;
const PAGE = 50;
const PAGES = 8;
const ENTRIES = 1000;

const REACTIONS = { act: "act on it", draft: "a draft to review", escalate: "a person to look", none: "nothing" };
const NATURES = { person: "a person's answer", automatic: "an automatic reply", bounce: "a failed delivery", opt_out: "asks not to be written to" };

// A value as one line of a plain-text note: a line break in a name would read as a line of the note's own.
function flat(value) {
  return String(value).replace(/[\s\u0000-\u001f\u007f-\u009f]+/g, " ").trim();
}

// A closed word in plain words, or, for a word this version does not know, the word itself.
function word(table, value) {
  return Object.prototype.hasOwnProperty.call(table, value) ? table[value] : flat(value);
}

// What the settings say for a key, and where they say nothing what the environment says.
function setting(key, variable) {
  const configured = host.config(key);
  return typeof configured === "string" && configured.length > 0 ? configured : host.env(variable);
}

function named(value) {
  return typeof value === "string" && value.length > 0;
}

// A part of the marker: identifiers only, every character outside letters, digits and . _ : / - written as %XX.
function part(value) {
  return encodeURIComponent(String(value))
    .replace(/[!'()*~]/g, (c) => "%" + c.charCodeAt(0).toString(16).toUpperCase())
    .replace(/%2F/g, "/")
    .replace(/%3A/g, ":");
}

function campaign(line) {
  return named(line.campaign_name) ? flat(line.campaign_name) : named(line.campaign_id) ? line.campaign_id : "a campaign";
}

// What a send is known by: the provider's identifier for the message where it gives one, so the send Jason made and the same
// send read from the account's events are one note; the line itself where it gives none.
function sendKey(plugin, message, line) {
  return named(message) ? "msg:" + part(plugin) + ":" + part(message) : "line:" + part(line.id);
}

// Each kind's fact: who it is about, the note's title and lines, its key and its moment, and whether it is a message Jason
// sent, the one kind that may create a person or add one to a list. Its chain runs one line at a time, so no two lines
// create or add side by side.
const KINDS = {
  message_sent_observed(line, n) {
    return {
      contact: line.contact_id,
      key: sendKey(n.plugin, n.message_id, line),
      moment: n.sent_at || line.ts,
      sent: true,
      title: "Jason: message sent",
      lines: [
        "Jason sent a message by " + flat(n.channel) + " in the campaign " + campaign(line) + ".",
        "Sent through " + flat(n.plugin) + ".",
      ],
    };
  },
  provider_send_observed(line, n) {
    return {
      contact: line.contact_id || n.contact_id,
      key: sendKey(n.plugin, n.message, line),
      moment: n.occurred_at || line.ts,
      sent: false,
      title: "Jason: message sent by the provider",
      lines: [
        "A message went by " + flat(n.channel) + " in the provider's campaign behind " + campaign(line) + ", read from the account.",
        "Read through " + flat(n.plugin) + ".",
      ],
    };
  },
  message_bounce_observed(line, n) {
    const lines = [
      "A message Jason sent by " + flat(n.channel) + " in " + campaign(line) + " bounced: "
        + flat(n.bounce || "kind not given") + (named(n.bounce_code) ? " (" + flat(n.bounce_code) + ")" : "") + ".",
    ];
    if (typeof line.key === "string" && line.key.endsWith("/stop")) {
      lines.push("Jason stopped writing to this address.");
    }
    return { contact: line.contact_id, key: "bounce:" + part(line.key), moment: n.bounced_at || line.ts, sent: false, title: "Jason: message bounced", lines };
  },
  inbound_reply_observed(line, n) {
    const lines = [
      (named(line.contact_name) ? flat(line.contact_name) : "The person") + " wrote back by "
        + flat(n.channel || "a channel the provider did not name") + " in " + campaign(line) + ".",
    ];
    if (n.has_meeting_intent === true) {
      lines.push("The provider marks it as asking for a meeting.");
    }
    return { contact: line.contact_id || n.contact_id, key: "reply:" + part(line.key), moment: n.last_activity_at || line.ts, sent: false, title: "Jason: reply received", lines };
  },
  reply_classified(line, n) {
    const nature = n.nature === null || n.nature === undefined ? "" : ", " + word(NATURES, n.nature);
    // Whose verdict it is, in the contract's terms: one recorded under the chat marker is never a person's own word,
    // whoever the line's actor is; otherwise a person's where the actor is one, and Jason's where it is not.
    const confined = n.confined === true;
    const byPerson = !confined && line.actor && line.actor.type === "human";
    const lines = [
      (byPerson ? "A verdict recorded by a person on a reply in " : "Jason's verdict on a reply in ") + campaign(line) + ": "
        + flat(n.category) + nature + ", confidence " + Math.round(Number(n.confidence) * 100) + "%, to do: " + word(REACTIONS, n.reaction) + ".",
    ];
    if (confined) {
      lines.push("Recorded under Jason's chat marker, not as a person's own verdict.");
    }
    return { contact: line.contact_id || n.contact_id, key: "line:" + part(line.id), moment: n.message_at || line.ts, sent: false, title: "Jason: verdict on a reply", lines };
  },
  suppression_added(line, n) {
    if (n.channel !== "email") {
      return { skip: "channel_not_email" };
    }
    return {
      email: n.value,
      key: "line:" + part(line.id),
      moment: line.ts,
      sent: false,
      title: "Jason: do not contact",
      lines: ["Put on Jason's do-not-contact list for email: Jason will not write to this address."],
    };
  },
};

// One request to Attio: a GET, or a POST with a JSON body. Seven and a half seconds a call, so the most calls one line takes
// (the search, the search again, the newest persons, eight pages of the check, the note, the person's lists and the entry:
// fourteen, 105 seconds) end within the invocation's two minutes, and no path ends at the host's timeout.
function attio(token, method, url, body) {
  const request = { method, url, headers: { Authorization: "Bearer " + token }, timeout_ms: 7500 };
  if (body !== undefined) {
    request.headers["Content-Type"] = "application/json";
    request.body = JSON.stringify(body);
  }
  return host.http(request);
}

function object(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

// An id as Attio gives one: a UUID, the only thing of an answer that goes into a URL.
function uuid(value) {
  return typeof value === "string" && /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(value);
}

// The `data` of an answer that worked, where it is as the step expects, or undefined.
function data(response, accepts) {
  let answer;
  try {
    answer = JSON.parse(response.body);
  } catch (unreadable) {
    return undefined;
  }
  return object(answer) && accepts(answer.data) ? answer.data : undefined;
}

function ok(response) {
  return response.status >= 200 && response.status < 300;
}

// A refusal in this plugin's own words. A message names the step and the status only: never the token, an address or
// Attio's own text, whose body is not read.
function refusal(response, step) {
  const status = response.status;
  if (status === 429) {
    return host.fail({ class: "transient", code: "attio_rate_limited", message: "Attio asked for fewer requests (" + step + ", 429)" });
  }
  if (status === 0 || status === 408 || status >= 500) {
    return host.fail({ class: "transient", code: "attio_unavailable", message: "Attio did not answer for now (" + step + ", " + status + ")" });
  }
  if (status === 401) {
    return host.fail({ class: "permanent", code: "attio_unauthorized", message: "Attio refused the token (" + step + ", 401): paste a current one" });
  }
  if (status === 403) {
    return host.fail({ class: "permanent", code: "attio_forbidden", message: "Attio did not allow the token this request (" + step + ", 403): check the token's scopes" });
  }
  if (status === 404) {
    return host.fail({ class: "permanent", code: "attio_not_found", message: "Attio does not know what the request names (" + step + ", 404)" });
  }
  return host.fail({ class: "permanent", code: "attio_refused", message: "Attio refused the request (" + step + ", " + status + ")" });
}

// An answer that worked by its status and is not the one Attio documents: nothing is taken as found or written. It is
// transient because every attempt reads before it writes, so the retry finds a note that landed and writes no second. The
// two creates that a read may not show in time, a person and a list entry, are not covered by it (unconfirmed).
function unreadable(step) {
  return host.fail({ class: "transient", code: "attio_answer_unreadable", message: "Attio's answer was not what its reference describes (" + step + ")" });
}

// Whether a POST may have made its record without saying so: the answer was lost, or is a 5xx other than 503, which is a
// server that did not take the request up.
function uncertain(response) {
  return response.status === 0 || response.status === 408 || (response.status >= 500 && response.status !== 503);
}

// The person among the records of an answer that holds the address, or null; undefined where a record is not as documented.
// An address counts without regard to case, in either form Attio gives it: normalized, and as it was typed. Attio keeps an
// address unique among people; should several hold it all the same, the lowest id, the same one every time.
function holder(records, email) {
  const wanted = email.toLowerCase();
  let lowest = null;
  for (const record of records) {
    const emails = object(record) && object(record.id) && uuid(record.id.record_id) && object(record.values) ? record.values.email_addresses : null;
    if (!Array.isArray(emails) || !emails.every((entry) => object(entry) && typeof entry.email_address === "string")) {
      return undefined;
    }
    const holds = emails.some((entry) => entry.email_address.toLowerCase() === wanted
      || (typeof entry.original_email_address === "string" && entry.original_email_address.toLowerCase() === wanted));
    if (holds && (lowest === null || record.id.record_id < lowest)) {
      lowest = record.id.record_id;
    }
  }
  return lowest;
}

function query(token, step, body) {
  const response = attio(token, "POST", PEOPLE + "/query", body);
  if (!ok(response)) {
    throw refusal(response, step);
  }
  const records = data(response, Array.isArray);
  if (records === undefined) {
    throw unreadable(step);
  }
  return records;
}

// The person's id, or null where Attio holds no person for the address: an exact match on the email attribute. Attio compares
// its normalized form, and its pages do not say whether the filter's value is normalized too, so an address with capitals is
// asked for as Jason holds it and in lower case.
function findPerson(token, email) {
  const step = "finding the person";
  const equals = (value) => ({ email_addresses: { email_address: { $eq: value } } });
  const lower = email.toLowerCase();
  const filter = lower === email ? equals(email) : { $or: [equals(email), equals(lower)] };
  const records = query(token, step, { filter, limit: SEARCH_LIMIT });
  if (records.length >= SEARCH_LIMIT) {
    throw host.fail({ class: "permanent", code: "attio_search_incomplete", message: "more persons may hold the address than one search gives, so nothing was written" });
  }
  const found = holder(records, email);
  if (found === undefined) {
    throw unreadable(step);
  }
  return found;
}

// The person's id among the newest persons of the workspace, or null. It is read only where the search found nobody twice and
// a person is about to be made: Attio's pages do not say how soon a filter shows a person made a moment ago, by an earlier
// run of this very line or by the send before it.
function findNewest(token, email) {
  const step = "reading the newest persons";
  const found = holder(query(token, step, { sorts: [{ direction: "desc", attribute: "created_at" }], limit: NEWEST }), email);
  if (found === undefined) {
    throw unreadable(step);
  }
  return found;
}

function unconfirmed(what, step) {
  return host.fail({ class: "permanent", code: "attio_create_unconfirmed", message: "Attio may have made the " + what + " and did not confirm it (" + step + "): look in Attio, then rewind the kind to this line" });
}

// The name as Attio takes it: an object needs all three of its parts, so it is sent only where Jason holds both names; one
// name goes as a string, which Attio reads as a first name while it holds no comma; none leaves the name out.
function nameOf(held) {
  const first = held && named(held.first_name) ? flat(held.first_name) : "";
  const last = held && named(held.last_name) ? flat(held.last_name) : "";
  if (first.length > 0 && last.length > 0) {
    return [{ first_name: first, last_name: last, full_name: first + " " + last }];
  }
  const one = flat((first + last).replace(/,/g, " "));
  return one.length > 0 ? one : null;
}

// A person made for the address, by Attio's create, which refuses an address another person holds (409), and never by its
// assert, which would change that person. A 409 made nothing: it is transient, and the retry searches again. A create whose
// answer was lost or is not the documented one may have made the person, so it is not tried again by itself.
function createPerson(token, email, held) {
  const step = "creating the person";
  const values = { email_addresses: [{ email_address: email }] };
  const name = nameOf(held);
  if (name !== null) {
    values.name = name;
  }
  const response = attio(token, "POST", PEOPLE, { data: { values } });
  if (uncertain(response)) {
    throw unconfirmed("person", step);
  }
  if (response.status === 409) {
    throw host.fail({ class: "transient", code: "attio_person_conflict", message: "Attio already holds the address and its search did not show the person yet (" + step + ", 409)" });
  }
  if (!ok(response)) {
    throw refusal(response, step);
  }
  const made = data(response, (value) => object(value) && object(value.id) && uuid(value.id.record_id));
  if (made === undefined) {
    throw unconfirmed("person", step);
  }
  return made.id.record_id;
}

// Whether a note of the person already carries the marker: every note of the person, by offset until a page that is not full,
// as Attio's pagination guide says. A check that cannot read every note writes nothing.
function alreadyWritten(token, personId, marker) {
  const step = "reading the person's notes";
  for (let page = 0; page < PAGES; page++) {
    const response = attio(token, "GET", V2 + "/notes?parent_object=people&parent_record_id=" + personId + "&limit=" + PAGE + "&offset=" + page * PAGE);
    if (!ok(response)) {
      throw refusal(response, step);
    }
    const notes = data(response, Array.isArray);
    if (notes === undefined || !notes.every((note) => object(note) && typeof note.content_plaintext === "string")) {
      throw unreadable(step);
    }
    if (notes.some((note) => carries(note.content_plaintext, marker))) {
      return true;
    }
    if (notes.length < PAGE) {
      return false;
    }
  }
  throw host.fail({ class: "permanent", code: "attio_check_incomplete", message: "the person has more notes than the check reads, so nothing was written" });
}

// Whether a note's content carries the marker as a whole token: an occurrence counts only where neither the character before
// it nor the one after it could be part of a marker, so jason:msg:reply:123 is not found inside jason:msg:reply:12345.
const MARKER_CHARACTER = /[A-Za-z0-9._:\/%-]/;
function carries(text, marker) {
  for (let at = text.indexOf(marker); at >= 0; at = text.indexOf(marker, at + 1)) {
    const before = at === 0 ? "" : text.charAt(at - 1);
    const after = text.charAt(at + marker.length);
    if (!MARKER_CHARACTER.test(before) && !MARKER_CHARACTER.test(after)) {
      return true;
    }
  }
  return false;
}

// The fact's moment as the note's created_at. Attio allows none before 1970 or in the future, so a moment it would refuse, or
// one that cannot be read, is left out, and Attio takes the moment the note is stored.
function createdAt(moment) {
  const at = Date.parse(moment);
  return isNaN(at) || at < 0 || at > Date.now() ? null : new Date(at).toISOString();
}

function writeNote(token, personId, fact, marker) {
  const step = "writing the note";
  const note = {
    parent_object: "people",
    parent_record_id: personId,
    title: fact.title,
    format: "plaintext",
    content: fact.lines.concat([marker]).join("\n"),
  };
  const time = createdAt(fact.moment);
  if (time !== null) {
    note.created_at = time;
  }
  const response = attio(token, "POST", V2 + "/notes", { data: note });
  // A note whose answer was lost is transient, not ambiguous: the retry comes after a wait and reads the notes first.
  if (!ok(response)) {
    throw refusal(response, step);
  }
  const made = data(response, (value) => object(value) && object(value.id) && uuid(value.id.note_id));
  if (made === undefined) {
    throw unreadable(step);
  }
  return made.id.note_id;
}

// The person added to the list, unless an entry of that list already has the person: Attio allows several entries for one
// record, so the lists the person is in are read first. An entry carries no value of its own.
function addToList(token, personId, list) {
  const reading = "reading the person's lists";
  const read = attio(token, "GET", PEOPLE + "/" + personId + "/entries?limit=" + ENTRIES);
  if (!ok(read)) {
    throw refusal(read, reading);
  }
  const entries = data(read, Array.isArray);
  if (entries === undefined || !entries.every((entry) => object(entry) && typeof entry.list_id === "string" && typeof entry.list_api_slug === "string")) {
    throw unreadable(reading);
  }
  if (entries.some((entry) => entry.list_api_slug === list || entry.list_id.toLowerCase() === list.toLowerCase())) {
    return "already_there";
  }
  if (entries.length >= ENTRIES) {
    throw host.fail({ class: "permanent", code: "attio_check_incomplete", message: "the person is in more lists than the check reads, so no entry was added" });
  }

  const step = "adding the person to the list";
  const response = attio(token, "POST", V2 + "/lists/" + list + "/entries", { data: { parent_object: "people", parent_record_id: personId, entry_values: {} } });
  if (uncertain(response)) {
    throw unconfirmed("list entry", step);
  }
  if (!ok(response)) {
    throw refusal(response, step);
  }
  if (data(response, (value) => object(value) && object(value.id) && uuid(value.id.entry_id)) === undefined) {
    throw unconfirmed("list entry", step);
  }
  return "added";
}

// The envelope handed on, with what became of the line under `attio`.
function answer(input, outcome) {
  const envelope = {};
  const given = object(input.envelope) ? input.envelope : {};
  for (const key of Object.keys(given)) {
    envelope[key] = given[key];
  }
  envelope.attio = outcome;
  return { result: { envelope } };
}

// A line this plugin writes nothing for, which is no failure: said on stderr by the line's id and the reason, and in the envelope.
function skipped(input, reason) {
  host.log("info", "skipped the line", { line: input.line.id, reason });
  return answer(input, { outcome: "skipped", reason });
}

// The person Jason holds, or null where Jason holds none by the line's id. A read whose answer was lost or late (the door's
// class ambiguous) goes on as transient under the door's own code, since contact.get is a read and safe to repeat; any other
// refusal of the API goes on as it came.
function person(contactId) {
  try {
    return host.call("contact.get", { contact_id: contactId });
  } catch (refused) {
    if (refused && refused.code === "contact_not_found") {
      return null;
    }
    if (refused && refused.class === "ambiguous" && typeof refused.code === "string") {
      throw host.fail({ class: "transient", code: refused.code, message: "Jason's answer to contact.get was lost or late; the read is safe to repeat" });
    }
    throw refused;
  }
}

function emailOf(contact) {
  const channels = Array.isArray(contact.channels) ? contact.channels : [];
  const emails = channels.filter((channel) => channel && channel.channel === "email" && named(channel.value));
  const primary = emails.find((channel) => channel.primary === true);
  return primary ? primary.value : emails.length > 0 ? emails[0].value : null;
}

function creating() {
  const create = host.config("create_persons");
  return typeof create === "string" && create.toLowerCase() === "true";
}

// The list a person named, or null. It goes into a path, so only what a slug or an ID is made of is taken.
function listNamed() {
  const list = host.config("list");
  if (!named(list)) {
    return null;
  }
  if (!/^[A-Za-z0-9_-]+$/.test(list)) {
    throw host.fail({ class: "permanent", code: "attio_list_invalid", message: "the key list under Plugins:Config:attio is not a list's slug or ID" });
  }
  return list;
}

export function invoke(operation, input) {
  if (typeof operation !== "string" || !input || !input.line || input.line.kind !== operation || !Object.prototype.hasOwnProperty.call(KINDS, operation)) {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "the Attio plugin takes a journal line of a kind it declares, under the line's own kind" });
  }
  const token = setting("token", "ATTIO_ACCESS_TOKEN");
  if (!named(token)) {
    throw host.fail({ class: "permanent", code: "attio_token_missing", message: "neither the key token under Plugins:Config:attio nor ATTIO_ACCESS_TOKEN names a token" });
  }

  const line = input.line;
  const fact = KINDS[operation](line, object(line.new) ? line.new : {});
  if (fact.skip) {
    return skipped(input, fact.skip);
  }
  const list = fact.sent ? listNamed() : null;

  let email = fact.email;
  let held = null;
  if (!named(email)) {
    if (!named(fact.contact)) {
      return skipped(input, "no_contact_on_line");
    }
    held = person(fact.contact);
    if (held === null) {
      return skipped(input, "contact_not_in_jason");
    }
    email = emailOf(held);
    if (!named(email)) {
      return skipped(input, "no_email");
    }
  }

  let personId = findPerson(token, email);
  if (personId === null) {
    if (!fact.sent || !creating()) {
      return skipped(input, "person_not_in_attio");
    }
    // Searched again at once, and then the newest persons are read, the last read before the create, so a person made since
    // the first search, by an earlier run of this line or by the send before it is used rather than doubled.
    personId = findPerson(token, email) || findNewest(token, email) || createPerson(token, email, held);
  }

  const marker = "jason:" + fact.key;
  const outcome = { outcome: "already_written", person: personId };
  if (alreadyWritten(token, personId, marker)) {
    host.log("info", "the note was already written", { line: line.id });
  } else {
    outcome.outcome = "written";
    outcome.note = writeNote(token, personId, fact, marker);
    host.log("info", "wrote the note", { line: line.id, note: outcome.note });
  }
  if (list !== null) {
    // After the note, so a list Attio refuses costs no fact; the note's marker keeps a later run from writing it again.
    outcome.list = addToList(token, personId, list);
    host.log("info", "looked after the list", { line: line.id, list: outcome.list });
  }
  return answer(input, outcome);
}
