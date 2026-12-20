// The Pipedrive subscriber: for each journal line about a person that it was granted, it finds the Pipedrive person by
// email, looks whether it already wrote this fact on that person's notes, and if not adds one note to that person. It reads
// Jason through contact.get alone, writes nothing into Jason, never changes or deletes a Pipedrive record, and creates a
// person only for a message Jason sent and only where the setting create_persons is true. The envelope it was handed goes
// on with one key of its own, `pipedrive`, which says what became of the line.
//
// Pipedrive finds a person by address only through its search, a GET whose query carries the address, as Pipedrive's API
// asks. The plugin host logs a request's path, never its query, and no log line, failure or envelope of this plugin carries
// an address either. The one read that finds a person otherwise, the list of the newest persons before a create, has no
// address in its URL at all. The token travels in the x-api-token header alone, never in a URL.

// Pipedrive's API, on the one host its reference names for every company: persons on version 2, notes on version 1, where
// Pipedrive keeps them. One constant for each generation, so a later version is a one-line change.
const HOST = "https://api.pipedrive.com";
const V1 = HOST + "/api/v1";
const V2 = HOST + "/api/v2";

// The search returns at most 100 persons at a time; the replay check reads 100 notes at a page, eight pages at most. A page
// of 100 notes of up to about 40,000 characters of Latin text (a byte each) stays under the plugin host's cap on an answer (4 MiB by default); Pipedrive
// names no maximum for a note, and a page of longer notes is cut short and ends
// pipedrive_answer_unreadable, with no note written. The guard before a create reads the newest 100 persons
// of the company in one page: every person's answer carries all its custom fields (the list's `custom_fields` parameter
// narrows them to at most 15 named keys, and leaving it out returns all of them), so the page stays at Pipedrive's default
// of 100 and does not go to its maximum of 500.
const SEARCH_LIMIT = 100;
const NEWEST = 100;
const PAGE = 100;
const PAGES = 8;

const REACTIONS = { act: "act on it", draft: "a draft to review", escalate: "a person to look", none: "nothing" };
const NATURES = { person: "a person's answer", automatic: "an automatic reply", bounce: "a failed delivery", opt_out: "asks not to be written to" };

// A closed word in plain words, or, for a word this version does not know, the word itself, escaped.
function word(table, value) {
  return Object.prototype.hasOwnProperty.call(table, value) ? table[value] : escape(value);
}

// What the settings say for a key, and where they say nothing what the environment says.
function setting(key, variable) {
  const configured = host.config(key);
  return typeof configured === "string" && configured.length > 0 ? configured : host.env(variable);
}

function named(value) {
  return typeof value === "string" && value.length > 0;
}

// The five characters HTML gives a meaning, escaped in every value a note's content carries.
function escape(value) {
  return String(value)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

// A part of the marker: identifiers only, every character outside letters, digits and . _ : / - written as %XX, so the
// marker reads the same in the content Pipedrive stores whatever it does with markup.
function part(value) {
  return encodeURIComponent(String(value))
    .replace(/[!'()*~]/g, (c) => "%" + c.charCodeAt(0).toString(16).toUpperCase())
    .replace(/%2F/g, "/")
    .replace(/%3A/g, ":");
}

function campaign(line) {
  return named(line.campaign_name) ? line.campaign_name : named(line.campaign_id) ? line.campaign_id : "a campaign";
}

// What a send is known by: the provider's identifier for the message where it gives one, so the send Jason made and the same
// send read from the account's events are one note; the line itself where it gives none.
function sendKey(plugin, message, line) {
  return named(message) ? "msg:" + part(plugin) + ":" + part(message) : "line:" + part(line.id);
}

// Each kind's fact: who it is about, the note's paragraphs (every inserted value escaped), its key and its moment, and
// whether a person missing in Pipedrive may be created for it. Only a message Jason sent may create one, and every other
// kind about the same person finds the person that message made, or is skipped. Its chain runs one line at a time, and each
// line searches twice and then reads the newest persons of the company before it creates; that keeps two sends to one new
// address from making two persons only while the search or the list shows the person the first one made, which Pipedrive's
// pages do not say of either.
const KINDS = {
  message_sent_observed(line, n) {
    return {
      contact: line.contact_id,
      key: sendKey(n.plugin, n.message_id, line),
      moment: n.sent_at || line.ts,
      creates: true,
      paragraphs: [
        "Jason sent a message by " + escape(n.channel) + " in the campaign " + escape(campaign(line)) + ".",
        "Sent through " + escape(n.plugin) + ".",
      ],
    };
  },
  provider_send_observed(line, n) {
    return {
      contact: line.contact_id || n.contact_id,
      key: sendKey(n.plugin, n.message, line),
      moment: n.occurred_at || line.ts,
      creates: false,
      paragraphs: [
        "A message went by " + escape(n.channel) + " in the provider's campaign behind " + escape(campaign(line)) + ", read from the account.",
        "Read through " + escape(n.plugin) + ".",
      ],
    };
  },
  message_bounce_observed(line, n) {
    const paragraphs = [
      "A message Jason sent by " + escape(n.channel) + " in " + escape(campaign(line)) + " bounced: "
        + escape(n.bounce || "kind not given") + (named(n.bounce_code) ? " (" + escape(n.bounce_code) + ")" : "") + ".",
    ];
    if (typeof line.key === "string" && line.key.endsWith("/stop")) {
      paragraphs.push("Jason stopped writing to this address.");
    }
    return { contact: line.contact_id, key: "bounce:" + part(line.key), moment: n.bounced_at || line.ts, creates: false, paragraphs };
  },
  inbound_reply_observed(line, n) {
    const paragraphs = [
      escape(named(line.contact_name) ? line.contact_name : "The person") + " wrote back by "
        + escape(n.channel || "a channel the provider did not name") + " in " + escape(campaign(line)) + ".",
    ];
    if (n.has_meeting_intent === true) {
      paragraphs.push("The provider marks it as asking for a meeting.");
    }
    return { contact: line.contact_id || n.contact_id, key: "reply:" + part(line.key), moment: n.last_activity_at || line.ts, creates: false, paragraphs };
  },
  reply_classified(line, n) {
    const nature = n.nature === null || n.nature === undefined ? "" : ", " + word(NATURES, n.nature);
    const reaction = word(REACTIONS, n.reaction);
    // Whose verdict it is, in the contract's terms: one recorded under the chat marker is never a person's own word,
    // whoever the line's actor is; otherwise a person's where the actor is one, and Jason's where it is not.
    const confined = n.confined === true;
    const byPerson = !confined && line.actor && line.actor.type === "human";
    const paragraphs = [
      (byPerson ? "A verdict recorded by a person on a reply in " : "Jason's verdict on a reply in ") + escape(campaign(line)) + ": "
        + escape(n.category) + nature + ", confidence " + Math.round(Number(n.confidence) * 100) + "%, to do: " + reaction + ".",
    ];
    if (confined) {
      paragraphs.push("Recorded under Jason's chat marker, not as a person's own verdict.");
    }
    return { contact: line.contact_id || n.contact_id, key: "line:" + part(line.id), moment: n.message_at || line.ts, creates: false, paragraphs };
  },
  suppression_added(line, n) {
    if (n.channel !== "email") {
      return { skip: "channel_not_email" };
    }
    return {
      email: n.value,
      key: "line:" + part(line.id),
      moment: line.ts,
      creates: false,
      paragraphs: ["Put on Jason's do-not-contact list for " + escape(n.channel) + ": Jason will not write to this address."],
    };
  },
};

// One request to Pipedrive: a GET, or a POST with a JSON body. The token goes in the x-api-token header, as Pipedrive's
// reference asks for every request, and never in a URL. Nine seconds a call, so the most calls one line takes (the search,
// the search again, the list of the newest persons, which may find a person made meanwhile with notes of its own, eight pages
// of the check and the note: twelve, 108 seconds) end within the invocation's two minutes with time to spare for the child's
// start and the parsing, and no path ends at the host's timeout. A line that creates takes six: a person just made has no
// note yet.
function pipedrive(token, method, url, body) {
  const request = { method, url, headers: { "x-api-token": token }, timeout_ms: 9000 };
  if (body !== undefined) {
    request.headers["Content-Type"] = "application/json";
    request.body = JSON.stringify(body);
  }
  return host.http(request);
}

// The answer in the one shape Pipedrive documents for a request that worked: a JSON object whose `success` is true and whose
// `data` is as the step expects. Anything else is null.
function documented(response, accepts) {
  let answer;
  try {
    answer = JSON.parse(response.body);
  } catch (unreadable) {
    return null;
  }
  return answer && typeof answer === "object" && !Array.isArray(answer) && answer.success === true && accepts(answer.data) ? answer : null;
}

function object(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

// An id as Pipedrive gives one: a whole number above zero.
function id(value) {
  return typeof value === "number" && Number.isInteger(value) && value > 0;
}

function ok(response) {
  return response.status >= 200 && response.status < 300;
}

function header(response, name) {
  const value = response.headers && response.headers[name];
  return typeof value === "string" ? value.toLowerCase() : "";
}

// A refusal in this plugin's own words. A message names the step and the status only: never the token, an address or
// Pipedrive's own text, and no body is read but for the content type of a 403.
function refusal(response, step) {
  const status = response.status;
  // Pipedrive's one answer for both of its limits, the burst and the company's daily budget; and the 403 page its edge
  // answers traffic that goes on after one with, which is the only 403 that is not JSON.
  if (status === 429 || (status === 403 && header(response, "content-type").startsWith("text/html"))) {
    return host.fail({ class: "transient", code: "pipedrive_rate_limited", message: "Pipedrive asked for fewer requests, or the company's daily budget of requests is spent (" + step + ", " + status + ")" });
  }
  if (status === 0 || status === 408 || status >= 500) {
    return host.fail({ class: "transient", code: "pipedrive_unavailable", message: "Pipedrive did not answer for now (" + step + ", " + status + ")" });
  }
  if (status === 401) {
    return host.fail({ class: "permanent", code: "pipedrive_unauthorized", message: "Pipedrive refused the token (" + step + ", 401): paste a current one" });
  }
  if (status === 402) {
    return host.fail({ class: "permanent", code: "pipedrive_account_closed", message: "Pipedrive says the company's account is not open (" + step + ", 402)" });
  }
  if (status === 403) {
    return host.fail({ class: "permanent", code: "pipedrive_forbidden", message: "Pipedrive did not allow the token's user this request (" + step + ", 403)" });
  }
  if (status === 410) {
    return host.fail({ class: "permanent", code: "pipedrive_gone", message: "Pipedrive no longer serves this request (" + step + ", 410): the plugin needs an update" });
  }
  return host.fail({ class: "permanent", code: "pipedrive_refused", message: "Pipedrive refused the request (" + step + ", " + status + ")" });
}

// An answer that worked by its status and is not the one Pipedrive documents: nothing is taken as found or written. It is
// transient because every attempt searches and reads the notes before it writes, so the retry finds a note that landed
// and writes no second. A create is the one step this does not cover (createPerson).
function unreadable(step) {
  return host.fail({ class: "transient", code: "pipedrive_answer_unreadable", message: "Pipedrive's answer was not what its reference describes (" + step + ")" });
}

// The person's id, or null where Pipedrive holds no person for the address. The address is the search's term, exact and on
// the email field. A person counts as found only where one of its emails is the address, compared without regard to case;
// where several are, the one with the lowest id, every time while the persons holding the address do not change, so a line
// handed again finds its note on the same person.
// "None" is read exactly: a documented answer whose items are empty or hold no person with the address. Any other answer is
// unreadable, and where the search says more persons follow than it gave, the plugin does not choose.
function findPerson(token, email) {
  const step = "finding the person";
  const response = pipedrive(token, "GET", V2 + "/persons/search?term=" + encodeURIComponent(email) + "&fields=email&exact_match=true&limit=" + SEARCH_LIMIT);
  if (!ok(response)) {
    throw refusal(response, step);
  }
  const answer = documented(response, (data) => object(data) && Array.isArray(data.items));
  if (!answer) {
    throw unreadable(step);
  }
  const wanted = email.toLowerCase();
  let lowest = null;
  for (const entry of answer.data.items) {
    const item = object(entry) ? entry.item : null;
    if (!object(item) || !id(item.id) || !Array.isArray(item.emails) || !item.emails.every((value) => typeof value === "string")) {
      throw unreadable(step);
    }
    if (item.emails.some((value) => value.toLowerCase() === wanted) && (lowest === null || item.id < lowest)) {
      lowest = item.id;
    }
  }
  const more = object(answer.additional_data) ? answer.additional_data.next_cursor : null;
  if (more !== undefined && more !== null) {
    throw host.fail({ class: "permanent", code: "pipedrive_search_incomplete", message: "more persons hold the address than one search gives, so nothing was written" });
  }
  return lowest;
}

// The person's id among the newest persons of the company, or null where none of them holds the address. It is read only
// where the search found nobody twice and a person is about to be made, because Pipedrive's search may not show a person made
// a moment ago, which its pages do not say, and a person made by an earlier run of this very line, or by the send before it,
// would be made again. The list is a path of its own, not the search ("Get all persons", version 2): the newest first by
// add time, one page of NEWEST, in the answer each person's `emails` as objects of value, primary and label. Whether the list
// shows a person made a moment ago is not documented either, and nothing carried between runs makes it certain, so a second
// person remains possible where it does not, or where more persons than the page holds were added since.
// The list has no parameter for an address, so this read has none in its URL. Its answer is read as strictly as the search's,
// but for the empty company: `data` null is nobody, as an empty array is, for Pipedrive does not show what it answers a
// company with no persons. Any other shape, a malformed person among them, is unreadable and nothing is created. A person
// the list marks deleted is not used; a person with no address, an empty `emails`, holds none. Where several persons hold the
// address, the lowest id, as the search does.
function findNewest(token, email) {
  const step = "reading the newest persons";
  const response = pipedrive(token, "GET", V2 + "/persons?sort_by=add_time&sort_direction=desc&limit=" + NEWEST);
  if (!ok(response)) {
    throw refusal(response, step);
  }
  const answer = documented(response, (data) => data === null || Array.isArray(data));
  if (!answer) {
    throw unreadable(step);
  }
  const wanted = email.toLowerCase();
  let lowest = null;
  for (const person of answer.data || []) {
    if (!object(person) || !id(person.id) || !Array.isArray(person.emails) || !person.emails.every((entry) => object(entry) && typeof entry.value === "string")) {
      throw unreadable(step);
    }
    if (person.is_deleted !== true && person.emails.some((entry) => entry.value.toLowerCase() === wanted) && (lowest === null || person.id < lowest)) {
      lowest = person.id;
    }
  }
  return lowest;
}

// A person made for the address, with the names Jason holds: the first and last name where both are set, else the one name
// set, else the address, as Pipedrive asks a name unless both of the others are given. A refusal is Pipedrive's: nothing is
// read again, since Pipedrive does not refuse a second person with the same address. A create whose answer was lost, or
// came back as a 2xx that is not the documented answer, or as a 5xx other than 503, may have made the person (500 is
// Pipedrive's "Generic server error", and the other 5xx are not documented for the endpoint); whether the search or the
// list shows a person made a moment ago is not documented, so a retry later could make a second. It ends permanent instead,
// and the person's rewind of the kind to that line finds the person if it was made, or makes it. A 503 is Pipedrive's
// "Scheduled maintenance": it did not take the request up, so it stays transient.
function unconfirmed() {
  return host.fail({ class: "permanent", code: "pipedrive_create_unconfirmed", message: "Pipedrive may have made the person and did not confirm it (creating the person): look for the person in Pipedrive, then rewind the kind to this line" });
}

function createPerson(token, email, held) {
  const step = "creating the person";
  const body = {};
  const first = held && named(held.first_name) ? held.first_name : null;
  const last = held && named(held.last_name) ? held.last_name : null;
  if (first !== null && last !== null) {
    body.first_name = first;
    body.last_name = last;
  } else {
    body.name = first !== null ? first : last !== null ? last : email;
  }
  body.emails = [{ value: email, primary: true, label: "work" }];
  const response = pipedrive(token, "POST", V2 + "/persons", body);
  if (response.status === 0 || (response.status >= 500 && response.status !== 503)) {
    throw unconfirmed();
  }
  if (!ok(response)) {
    throw refusal(response, step);
  }
  const answer = documented(response, (data) => object(data) && id(data.id));
  if (!answer) {
    throw unconfirmed();
  }
  return answer.data.id;
}

// Whether a note of the person already carries the marker: every note of the person, eight pages of 100 at most. A check
// that cannot read every note writes nothing.
function alreadyWritten(token, personId, marker) {
  const step = "reading the person's notes";
  let start = 0;
  for (let page = 0; page < PAGES; page++) {
    const response = pipedrive(token, "GET", V1 + "/notes?person_id=" + personId + "&sort=add_time%20DESC&start=" + start + "&limit=" + PAGE);
    if (!ok(response)) {
      throw refusal(response, step);
    }
    const answer = documented(response, (data) => data === null || Array.isArray(data));
    const pagination = answer && object(answer.additional_data) ? answer.additional_data.pagination : null;
    if (!object(pagination) || typeof pagination.more_items_in_collection !== "boolean") {
      throw unreadable(step);
    }
    for (const note of answer.data || []) {
      if (!object(note) || typeof note.content !== "string") {
        throw unreadable(step);
      }
      if (carries(note.content, marker)) {
        return true;
      }
    }
    if (!pagination.more_items_in_collection) {
      return false;
    }
    if (!Number.isInteger(pagination.next_start) || pagination.next_start <= start) {
      throw unreadable(step);
    }
    start = pagination.next_start;
  }
  throw host.fail({ class: "permanent", code: "pipedrive_check_incomplete", message: "the person has more notes than the check reads, so nothing was written" });
}

// Whether a note's content carries the marker as a whole token: an occurrence counts only where neither the character before
// it nor the one after it could be part of a marker, so jason:msg:reply:123 is not found inside jason:msg:reply:12345, nor
// jason:bounce:wi_X inside jason:bounce:wi_X/stop, whatever Pipedrive does with the markup around it.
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

// The fact's moment as Pipedrive's add_time takes it, in UTC: YYYY-MM-DD HH:MM:SS. A moment that cannot be read is left
// out, and Pipedrive takes the moment the note is stored.
function addTime(moment) {
  const at = Date.parse(moment);
  return isNaN(at) ? null : new Date(at).toISOString().slice(0, 19).replace("T", " ");
}

function writeNote(token, personId, fact, marker) {
  const paragraphs = fact.paragraphs.concat([escape(marker)]);
  const body = { content: paragraphs.map((text) => "<p>" + text + "</p>").join(""), person_id: personId };
  const time = addTime(fact.moment);
  if (time !== null) {
    body.add_time = time;
  }
  const response = pipedrive(token, "POST", V1 + "/notes", body);
  // A note whose answer was lost is transient, not ambiguous: the retry comes after a wait and reads the notes first.
  if (!ok(response)) {
    throw refusal(response, "writing the note");
  }
  // Only Pipedrive's documented answer, success and the note's id, says a note was written.
  const answer = documented(response, (data) => object(data) && id(data.id));
  if (!answer) {
    throw unreadable("writing the note");
  }
  return answer.data.id;
}

// The envelope handed on, with what became of the line under `pipedrive`.
function answer(input, pipedrive) {
  const envelope = {};
  const given = input.envelope && typeof input.envelope === "object" ? input.envelope : {};
  for (const key of Object.keys(given)) {
    envelope[key] = given[key];
  }
  envelope.pipedrive = pipedrive;
  return { result: { envelope } };
}

// A line this plugin writes nothing for, which is no failure: said on stderr by the line's id and the reason, and in the envelope.
function skipped(input, reason) {
  host.log("info", "skipped the line", { line: input.line.id, reason });
  return answer(input, { outcome: "skipped", reason });
}

// The person Jason holds, or null where Jason holds none by the line's id. A read whose answer was lost or late (the door's
// class ambiguous: it "may have acted") goes on as transient under the door's own code, since contact.get is a read and safe
// to repeat; any other refusal of the API goes on as it came.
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

export function invoke(operation, input) {
  if (typeof operation !== "string" || !input || !input.line || input.line.kind !== operation || !Object.prototype.hasOwnProperty.call(KINDS, operation)) {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "the Pipedrive plugin takes a journal line of a kind it declares, under the line's own kind" });
  }
  const token = setting("token", "PIPEDRIVE_API_TOKEN");
  if (!named(token)) {
    throw host.fail({ class: "permanent", code: "pipedrive_token_missing", message: "neither the key token under Plugins:Config:pipedrive nor PIPEDRIVE_API_TOKEN names a token" });
  }

  const line = input.line;
  const fact = KINDS[operation](line, line.new && typeof line.new === "object" ? line.new : {});
  if (fact.skip) {
    return skipped(input, fact.skip);
  }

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
    if (!fact.creates || !creating()) {
      return skipped(input, "person_not_in_pipedrive");
    }
    // Searched again at once before the create, so a person the search shows since the first search is used rather than
    // doubled; and then the newest persons are read, the last read before the create, so a person made by an earlier run of
    // this line or by the send before it, which the search does not show yet, is used rather than doubled.
    personId = findPerson(token, email);
    if (personId === null) {
      personId = findNewest(token, email);
      if (personId !== null) {
        host.log("info", "found the person among the newest persons", { line: line.id });
      } else {
        personId = createPerson(token, email, held);
      }
    }
  }

  const marker = "jason:" + fact.key;
  if (alreadyWritten(token, personId, marker)) {
    host.log("info", "the note was already written", { line: line.id });
    return answer(input, { outcome: "already_written", person: String(personId) });
  }
  const note = writeNote(token, personId, fact, marker);
  host.log("info", "wrote the note", { line: line.id, note: String(note) });
  return answer(input, { outcome: "written", person: String(personId), note: String(note) });
}
