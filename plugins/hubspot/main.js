// The HubSpot subscriber: for each journal line about a person that it was granted, it finds the person's HubSpot contact by
// email, looks whether it already wrote this fact there, and if not adds one note to that contact. It reads Jason through
// contact.get alone, writes nothing into Jason, never changes or deletes a HubSpot record, and creates a contact only for a
// message Jason sent and only where the setting create_contacts is true. The envelope it was handed goes on with one key of
// its own, `hubspot`, which says what became of the line.
//
// An address travels in a request's body and nowhere else: the plugin host logs the path of every request, so no path here
// carries one, and no log line, failure or envelope does either.

// HubSpot's CRM API, version 3. One constant, so a later version is a one-line change.
const API = "https://api.hubapi.com/crm/v3";

// The association type HubSpot defines for a note on a contact ("202 (note to contact)",
// https://developers.hubspot.com/docs/guides/api/crm/associations/associations-v4).
const NOTE_TO_CONTACT = 202;

// The replay check reads the contact's notes whose moment is within a day of the fact's, 100 at a page, five pages at most.
// HubSpot takes a note's body of up to 65,536 characters. A page of 100 notes of up to about 41,000 characters of Latin text (a byte each) stays
// under the plugin host's cap on an answer (4 MiB by default), where a page of HubSpot's maximum of 200 would hold only
// notes half as long; a page of longer notes is cut short and ends hubspot_answer_unreadable, with no note written.
const DAY_MS = 86400000;
const PAGE = 100;
const PAGES = 5;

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

// The five characters HTML gives a meaning, escaped in every value a note's body carries.
function escape(value) {
  return String(value)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

// A part of the marker: identifiers only, every character outside letters, digits and . _ : / - written as %XX, so the
// marker reads the same in the body HubSpot stores whatever it does with markup.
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
// whether a contact missing in HubSpot may be created for it. Only a message Jason sent may create one, as in the Pipedrive
// plugin: a bounce, a reply, a verdict, an opt-out or a send read from the account's events about an address HubSpot does
// not hold is skipped, never made into a contact.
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
      escape(named(line.contact_name) ? line.contact_name : "The contact") + " wrote back by "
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

// One request to HubSpot. Every call is a POST with a JSON body; the token goes as a bearer header and nowhere else. Ten
// seconds a call, so the most calls one line takes (the lookup, the create, the lookup again, five pages of the check and
// the note: nine) fit within the invocation's two minutes.
function hubspot(token, path, body) {
  return host.http({
    method: "POST",
    url: API + path,
    headers: { Authorization: "Bearer " + token, "Content-Type": "application/json" },
    body: JSON.stringify(body),
    timeout_ms: 10000,
  });
}

function parsed(response) {
  try {
    return JSON.parse(response.body);
  } catch (unreadable) {
    return null;
  }
}

// A refusal in this plugin's own words. A message names the status and the step only: never the token, an address or
// HubSpot's own text.
function refusal(response, step) {
  const status = response.status;
  if (status === 429) {
    const answer = parsed(response);
    if (answer && answer.policyName === "DAILY") {
      return host.fail({ class: "transient", code: "hubspot_daily_limit", message: "HubSpot's daily limit of requests for the account is reached (" + step + ", 429)" });
    }
    return host.fail({ class: "transient", code: "hubspot_rate_limited", message: "HubSpot asked for fewer requests for now (" + step + ", 429)" });
  }
  if (status === 0 || status === 408 || status >= 500) {
    return host.fail({ class: "transient", code: "hubspot_unavailable", message: "HubSpot did not answer for now (" + step + ", " + status + ")" });
  }
  if (status === 401) {
    return host.fail({ class: "permanent", code: "hubspot_unauthorized", message: "HubSpot refused the token (" + step + ", 401): paste a current one" });
  }
  if (status === 403) {
    return host.fail({
      class: "permanent",
      code: "hubspot_forbidden",
      message: "HubSpot refused the token's scopes (" + step + ", 403): give it crm.objects.contacts.read and crm.objects.contacts.write",
      details: { scopes: ["crm.objects.contacts.read", "crm.objects.contacts.write"] },
    });
  }
  return host.fail({ class: "permanent", code: "hubspot_refused", message: "HubSpot refused the request (" + step + ", " + status + ")" });
}

function ok(response) {
  return response.status >= 200 && response.status < 300;
}

function unreadable(step, retryable) {
  return host.fail({ class: retryable ? "transient" : "permanent", code: "hubspot_answer_unreadable", message: "HubSpot's answer was not what its reference describes (" + step + ")" });
}

// The contact's id, or null where HubSpot holds none for the address. The address is the batch read's one input, in the
// body, so no path carries it. A contact is found where `results` holds one. HubSpot's reference does not say how a
// missing input is answered, so "none" is read exactly, in either of the two answers it documents: a 200 whose `results`
// is empty, or a 207 whose `results` is empty and one of whose `errors` has the category OBJECT_NOT_FOUND and names this
// input, by its `id` or among its `context.ids`. Any other answer is not read as "none": an error that names the input
// for another reason (an address refused as invalid, a permission) is not HubSpot saying it holds no contact.
function findContact(token, email) {
  const response = hubspot(token, "/objects/contacts/batch/read", {
    idProperty: "email",
    inputs: [{ id: email }],
    properties: ["email"],
    propertiesWithHistory: [],
  });
  if (response.status !== 200 && response.status !== 207) {
    throw refusal(response, "finding the contact");
  }
  const answer = parsed(response);
  if (!answer || !Array.isArray(answer.results)) {
    throw unreadable("finding the contact");
  }
  const found = answer.results.find((result) => result && result.id !== undefined && result.id !== null && String(result.id).length > 0);
  if (found) {
    return String(found.id);
  }
  if (answer.results.length === 0 && (response.status === 200 || notFound(answer.errors, email))) {
    return null;
  }
  throw unreadable("finding the contact");
}

// Whether an entry of a 207's `errors` says the one input was not found: its category OBJECT_NOT_FOUND, and the input named
// by its `id` or in its `context.ids`, compared without regard to case as HubSpot compares addresses.
function notFound(errors, email) {
  const wanted = email.toLowerCase();
  const same = (value) => typeof value === "string" && value.toLowerCase() === wanted;
  return Array.isArray(errors) && errors.some((error) => error && error.category === "OBJECT_NOT_FOUND" && (same(error.id)
    || (error.context && Array.isArray(error.context.ids) && error.context.ids.some(same))));
}

// A contact made for the address, with the names Jason holds for the person that are set. Where HubSpot refuses it for a
// reason that is not the token, the rate or HubSpot itself (someone made the contact meanwhile, say), the address is looked
// up once more and the contact found is used as it stands: nothing is ever updated.
function createContact(token, email, person) {
  const properties = { email };
  const names = { firstname: person && person.first_name, lastname: person && person.last_name, company: person && person.company, jobtitle: person && person.title };
  for (const name of Object.keys(names)) {
    if (named(names[name])) {
      properties[name] = names[name];
    }
  }
  const response = hubspot(token, "/objects/contacts", { properties, associations: [] });
  if (ok(response)) {
    const answer = parsed(response);
    if (!answer || answer.id === undefined || answer.id === null || String(answer.id).length === 0) {
      throw unreadable("creating the contact");
    }
    return String(answer.id);
  }
  const status = response.status;
  if (status === 0 || status === 401 || status === 403 || status === 408 || status === 429 || status >= 500) {
    throw refusal(response, "creating the contact");
  }
  const existing = findContact(token, email);
  if (existing === null) {
    throw refusal(response, "creating the contact");
  }
  return existing;
}

// Whether a note of the contact already carries the marker: the contact's notes within a day of the fact's moment. A check
// that cannot read every such note writes nothing.
function alreadyWritten(token, contactId, moment, marker) {
  const at = Date.parse(moment);
  const filters = [{ propertyName: "associations.contact", operator: "EQ", value: contactId }];
  if (!isNaN(at)) {
    filters.push({ propertyName: "hs_timestamp", operator: "BETWEEN", value: String(at - DAY_MS), highValue: String(at + DAY_MS) });
  }
  let after = null;
  for (let page = 0; page < PAGES; page++) {
    const body = { filterGroups: [{ filters }], properties: ["hs_note_body"], limit: PAGE };
    if (after !== null) {
      body.after = after;
    }
    const response = hubspot(token, "/objects/notes/search", body);
    if (!ok(response)) {
      throw refusal(response, "reading the contact's notes");
    }
    const answer = parsed(response);
    if (!answer || !Array.isArray(answer.results)) {
      throw unreadable("reading the contact's notes");
    }
    for (const note of answer.results) {
      const text = note && note.properties && note.properties.hs_note_body;
      if (typeof text === "string" && carries(text, marker)) {
        return true;
      }
    }
    const next = answer.paging && answer.paging.next ? answer.paging.next.after : undefined;
    if (next === undefined || next === null || String(next).length === 0) {
      return false;
    }
    after = String(next);
  }
  throw host.fail({ class: "permanent", code: "hubspot_check_incomplete", message: "the contact has more notes near the fact's moment than the check reads, so nothing was written" });
}

// Whether a note's text carries the marker as a whole token: an occurrence counts only where neither the character before
// it nor the one after it could be part of a marker, so jason:msg:reply:123 is not found inside jason:msg:reply:12345, nor
// jason:bounce:wi_X inside jason:bounce:wi_X/stop, whatever HubSpot does with the markup around it.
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

function writeNote(token, contactId, fact, marker) {
  const paragraphs = fact.paragraphs.concat([escape(marker)]);
  const response = hubspot(token, "/objects/notes", {
    properties: { hs_timestamp: fact.moment, hs_note_body: paragraphs.map((text) => "<p>" + text + "</p>").join("") },
    associations: [{ to: { id: contactId }, types: [{ associationCategory: "HUBSPOT_DEFINED", associationTypeId: NOTE_TO_CONTACT }] }],
  });
  // A note whose answer was lost is transient, not ambiguous: the retry comes after a wait and reads the notes first.
  if (!ok(response)) {
    throw refusal(response, "writing the note");
  }
  // Only HubSpot's documented create answer, a JSON object with an id, says a note was written: any other 2xx (a proxy's page,
  // an empty body, an object with no id) may mean none exists, so it ends unreadable, and transient because
  // the retry reads the notes first and writes a note only where none landed.
  const answer = parsed(response);
  if (!answer || typeof answer !== "object" || Array.isArray(answer) || answer.id === undefined || answer.id === null || String(answer.id).length === 0) {
    throw unreadable("writing the note", true);
  }
  return String(answer.id);
}

// The envelope handed on, with what became of the line under `hubspot`.
function answer(input, hubspot) {
  const envelope = {};
  const given = input.envelope && typeof input.envelope === "object" ? input.envelope : {};
  for (const key of Object.keys(given)) {
    envelope[key] = given[key];
  }
  envelope.hubspot = hubspot;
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

export function invoke(operation, input) {
  if (typeof operation !== "string" || !input || !input.line || input.line.kind !== operation || !Object.prototype.hasOwnProperty.call(KINDS, operation)) {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "the HubSpot plugin takes a journal line of a kind it declares, under the line's own kind" });
  }
  const token = setting("token", "HUBSPOT_TOKEN");
  if (!named(token)) {
    throw host.fail({ class: "permanent", code: "hubspot_token_missing", message: "neither the key token under Plugins:Config:hubspot nor HUBSPOT_TOKEN names a token" });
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

  let contactId = findContact(token, email);
  if (contactId === null) {
    const create = host.config("create_contacts");
    if (!fact.creates || typeof create !== "string" || create.toLowerCase() !== "true") {
      return skipped(input, "contact_not_in_hubspot");
    }
    contactId = createContact(token, email, held);
  }

  const marker = "jason:" + fact.key;
  if (alreadyWritten(token, contactId, fact.moment, marker)) {
    host.log("info", "the note was already written", { line: line.id });
    return answer(input, { outcome: "already_written", contact: contactId });
  }
  const note = writeNote(token, contactId, fact, marker);
  host.log("info", "wrote the note", { line: line.id, note });
  return answer(input, { outcome: "written", contact: contactId, note });
}
