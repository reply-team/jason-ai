// The Salesforce subscriber: for each journal line about a person that it was granted, it finds the Salesforce contact, or
// where there is none the open lead, by email, looks whether it already logged this fact there, and if not logs one task on
// that record. It reads Jason through contact.get alone, writes nothing into Jason, never changes or deletes a Salesforce
// record, and creates a lead only for a message Jason sent and only where the setting create_leads is true. The envelope it
// was handed goes on with one key of its own, `salesforce`, which says what became of the line.
//
// The access token comes from the Salesforce CLI, which holds the person's sign-in, or, where the settings hold a consumer key
// and secret, from the org itself. It goes into a bearer header and nowhere else. The plugin host logs a program's arguments and a request's path, so neither
// carries an address, a name or a token: a query travels inside the body of a POST to the composite resource.

// The version of Salesforce's REST API. One constant, so a later version is a one-line change.
const API = "/services/data/v62.0";

// The first release of the Salesforce CLI with the command below; the manifest names the same.
const LEAST_SF = [2, 136, 8];

// The CLI's start and its renewal of the sign-in, and the second start that only a failure costs.
const SF_MS = 30000;
const SF_VERSION_MS = 10000;

// The replay check reads the tasks this plugin logged on the person, 200 at a time, five pages at most.
const PAGE = 200;
const PAGES = 5;

// Every task's subject begins so, and the check asks for no other task.
const SUBJECT = "Jason: ";

const REACTIONS = { act: "act on it", draft: "a draft to review", escalate: "a person to look", none: "nothing" };
const NATURES = { person: "a person's answer", automatic: "an automatic reply", bounce: "a failed delivery", opt_out: "asks not to be written to" };

// A value inside a task's plain text: on one line, so no value can begin a line of its own.
function plain(value) {
  return String(value).replace(/\s+/g, " ").trim();
}

// A closed word in plain words, or, for a word this version does not know, the word itself.
function word(table, value) {
  return Object.prototype.hasOwnProperty.call(table, value) ? table[value] : plain(value);
}

function named(value) {
  return typeof value === "string" && value.length > 0;
}

function object(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

// A part of the marker: identifiers only, every character outside letters, digits and . _ : / - written as %XX.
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
// send read from the account's events are one task; the line itself where it gives none.
function sendKey(plugin, message, line) {
  return named(message) ? "msg:" + part(plugin) + ":" + part(message) : "line:" + part(line.id);
}

// Each kind's fact: who it is about, the task's subject and its lines, its key and its moment, and whether a lead may be
// created for a person missing in Salesforce. Only a message Jason sent may create one.
const KINDS = {
  message_sent_observed(line, n) {
    return {
      contact: line.contact_id,
      key: sendKey(n.plugin, n.message_id, line),
      moment: n.sent_at || line.ts,
      creates: true,
      subject: "message sent by " + plain(n.channel),
      lines: [
        "Jason sent a message by " + plain(n.channel) + " in the campaign " + plain(campaign(line)) + ".",
        "Sent through " + plain(n.plugin) + ".",
      ],
    };
  },
  provider_send_observed(line, n) {
    return {
      contact: line.contact_id || n.contact_id,
      key: sendKey(n.plugin, n.message, line),
      moment: n.occurred_at || line.ts,
      creates: false,
      subject: "message sent by " + plain(n.channel),
      lines: [
        "A message went by " + plain(n.channel) + " in the provider's campaign behind " + plain(campaign(line)) + ", read from the account.",
        "Read through " + plain(n.plugin) + ".",
      ],
    };
  },
  message_bounce_observed(line, n) {
    const lines = [
      "A message Jason sent by " + plain(n.channel) + " in " + plain(campaign(line)) + " bounced: "
        + plain(n.bounce || "kind not given") + (named(n.bounce_code) ? " (" + plain(n.bounce_code) + ")" : "") + ".",
    ];
    if (typeof line.key === "string" && line.key.endsWith("/stop")) {
      lines.push("Jason stopped writing to this address.");
    }
    return { contact: line.contact_id, key: "bounce:" + part(line.key), moment: n.bounced_at || line.ts, creates: false, subject: "message bounced", lines };
  },
  inbound_reply_observed(line, n) {
    const lines = [
      plain(named(line.contact_name) ? line.contact_name : "The person") + " wrote back by "
        + plain(n.channel || "a channel the provider did not name") + " in " + plain(campaign(line)) + ".",
    ];
    if (n.has_meeting_intent === true) {
      lines.push("The provider marks it as asking for a meeting.");
    }
    return { contact: line.contact_id || n.contact_id, key: "reply:" + part(line.key), moment: n.last_activity_at || line.ts, creates: false, subject: "wrote back", lines };
  },
  reply_classified(line, n) {
    const nature = n.nature === null || n.nature === undefined ? "" : ", " + word(NATURES, n.nature);
    // Whose verdict it is, in the contract's terms: one recorded under the chat marker is never a person's own word,
    // whoever the line's actor is; otherwise a person's where the actor is one, and Jason's where it is not.
    const confined = n.confined === true;
    const byPerson = !confined && line.actor && line.actor.type === "human";
    const lines = [
      (byPerson ? "A verdict recorded by a person on a reply in " : "Jason's verdict on a reply in ") + plain(campaign(line)) + ": "
        + plain(n.category) + nature + ", confidence " + Math.round(Number(n.confidence) * 100) + "%, to do: " + word(REACTIONS, n.reaction) + ".",
    ];
    if (confined) {
      lines.push("Recorded under Jason's chat marker, not as a person's own verdict.");
    }
    return { contact: line.contact_id || n.contact_id, key: "line:" + part(line.id), moment: n.message_at || line.ts, creates: false, subject: "verdict on a reply", lines };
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
      subject: "on the do-not-contact list",
      lines: ["Put on Jason's do-not-contact list for " + plain(n.channel) + ": Jason will not write to this address."],
    };
  },
};

// Where the org is and what opens it: {instance, token}, the one place either is obtained; everything after works with the two
// alone. The token is the CLI's, unless the settings hold a consumer key or secret: then it is the org's own answer to them,
// and the CLI is never started, not even where one of the two is missing. The token and the secret live in this invocation's
// memory: they go into no log line, no failure and nothing the plugin answers.
function signIn() {
  const client = { instance_url: host.config("instance_url"), client_id: host.config("client_id"), client_secret: host.config("client_secret") };
  if (!named(client.client_id) && !named(client.client_secret)) {
    return { instance: instance(), token: cliToken() };
  }
  const missing = Object.keys(client).filter((key) => !named(client[key]));
  if (missing.length > 0) {
    throw host.fail({ class: "permanent", code: "salesforce_credentials_incomplete", message: "signing in with a consumer key needs instance_url, client_id and client_secret under Plugins:Config:salesforce; missing: " + missing.join(", ") });
  }
  const address = instance();
  return { instance: address, token: clientToken(address, client.client_id, client.client_secret) };
}

// A text that can stand in the Authorization header as a token: one run of visible characters. "[REDACTED] ..." is what the
// CLI writes where it hides one.
function isToken(value) {
  return named(value) && /^[\x21-\x7e]+$/.test(value) && !value.startsWith("[REDACTED]");
}

// The access token for the org's client credentials flow: one form POST to the org's own host, answered {access_token, ...},
// or {error, error_description}. Of a refusal only `error` is read, where it is a closed word such as invalid_client, never
// the description.
function clientToken(address, key, secret) {
  const step = "asking for a token";
  const form = { grant_type: "client_credentials", client_id: key, client_secret: secret };
  const response = post(address + "/services/oauth2/token", { "Content-Type": "application/x-www-form-urlencoded" },
    Object.keys(form).map((name) => name + "=" + encodeURIComponent(form[name])).join("&"));
  const answer = json(response.body);
  const status = response.status;
  if (status >= 200 && status < 300) {
    if (!object(answer) || !isToken(answer.access_token)) {
      throw unreadable(step);
    }
    return answer.access_token;
  }
  if (status === 0 || status === 408 || status === 429 || status >= 500) {
    throw refusal(status, null, step);
  }
  const error = object(answer) && typeof answer.error === "string" && /^[a-z]+(?:_[a-z]+){0,6}$/.test(answer.error) ? " " + answer.error : "";
  throw host.fail({
    class: "permanent",
    code: "salesforce_credentials_refused",
    message: "Salesforce gave no token for the consumer key (" + step + ", " + status + error + "): check client_id, client_secret and instance_url, and in the app that the client credentials flow is on and has a Run As user",
  });
}

// The org's address, from the setting: https and a host, nothing after it. Plain http is taken for this computer alone, as
// the plugin host takes it. The address a browser shows, on lightning.force.com, is not the one the API is served on.
function instance() {
  const configured = host.config("instance_url");
  if (!named(configured)) {
    throw host.fail({ class: "permanent", code: "salesforce_instance_url_missing", message: "the key instance_url under Plugins:Config:salesforce names no org" });
  }
  const read = /^(https:\/\/[A-Za-z0-9.-]+(?::[0-9]+)?|http:\/\/(?:localhost|127\.0\.0\.1)(?::[0-9]+)?)\/?$/.exec(configured.trim());
  if (!read || /\.lightning\.force\.com(?::[0-9]+)?$/i.test(read[1])) {
    throw host.fail({ class: "permanent", code: "salesforce_instance_url_invalid", message: "instance_url is not an org's own address: write https://<your domain>.my.salesforce.com, as `sf org display` shows it" });
  }
  return read[1];
}

// The org's alias, or null for the CLI's default org. A username has the form of an address and would stand on a logged
// command line, so it is refused before the CLI starts, and so is anything the CLI could read as an option.
function targetOrg() {
  const configured = host.config("target_org");
  if (!named(configured)) {
    return null;
  }
  if (configured.startsWith("-") || configured.includes("@") || /[\u0000-\u001f]/.test(configured)) {
    throw host.fail({ class: "permanent", code: "salesforce_target_org_invalid", message: "target_org takes the org's alias, never a username: give the org one with `sf alias set`" });
  }
  return configured;
}

function json(text) {
  try {
    return JSON.parse(text);
  } catch (unreadable) {
    return null;
  }
}

// The access token of the person's sign-in, from `sf org auth show-access-token --json`: with --json it asks nothing, renews
// the sign-in first, and answers {status: 0, result: {accessToken}}. Nothing the CLI printed goes into a failure: of an
// error only its `name` is read, and only to tell which failure it is.
function cliToken() {
  const org = targetOrg();
  const args = ["org", "auth", "show-access-token", "--json"];
  if (org !== null) {
    args.push("--target-org", org);
  }
  const ran = host.exec({ executable: "sf", args, timeout_ms: SF_MS });
  if (ran.timed_out) {
    throw host.fail({ class: "transient", code: "salesforce_cli_timed_out", message: "the Salesforce CLI did not answer in time" });
  }
  const said = json(ran.stdout);
  if (ran.exit_code === 0) {
    const token = object(said) && object(said.result) ? said.result.accessToken : null;
    if (!isToken(token)) {
      throw noToken();
    }
    return token;
  }
  const name = object(said) ? said.name : null;
  if (name === "NoDefaultEnvError" || name === "NamedOrgNotFoundError") {
    throw host.fail({ class: "permanent", code: "salesforce_not_signed_in", message: "the Salesforce CLI is not signed in to the org: run `sf org login web --set-default`, or name a signed-in org's alias in target_org" });
  }
  if (name === "NoAccessTokenError") {
    throw noToken();
  }
  if (tooOld()) {
    throw host.fail({ class: "permanent", code: "salesforce_cli_too_old", message: "the Salesforce CLI is older than " + LEAST_SF.join(".") + ", the first release with `sf org auth show-access-token`: update it" });
  }
  throw host.fail({ class: "permanent", code: "salesforce_cli_failed", message: "the Salesforce CLI gave no token and ended with exit code " + ran.exit_code + ": run `sf org display` to see what is wrong" });
}

function noToken() {
  return host.fail({ class: "permanent", code: "salesforce_cli_no_token", message: "the Salesforce CLI answered without an access token: sign in again with `sf org login web`" });
}

// Whether the CLI is older than the command it was asked for. What a CLI without the command answers is not documented, so
// its version is asked, and only after a failure.
function tooOld() {
  const ran = host.exec({ executable: "sf", args: ["--version"], timeout_ms: SF_VERSION_MS });
  const read = ran.exit_code === 0 && !ran.timed_out ? /(\d+)\.(\d+)\.(\d+)/.exec(ran.stdout) : null;
  if (!read) {
    return false;
  }
  for (let i = 0; i < 3; i++) {
    const difference = Number(read[i + 1]) - LEAST_SF[i];
    if (difference !== 0) {
      return difference < 0;
    }
  }
  return false;
}

// One request: a POST. Nine seconds a call, so the CLI's 30, or the one request for a token, and the most calls one line takes
// (the lookup, the lookup again, which may find a person made meanwhile with tasks of its own, five pages of the check and
// the task: eight, 72 seconds) end within the invocation's two minutes with time to spare.
function post(url, headers, body) {
  return host.http({ method: "POST", url, headers, body, timeout_ms: 9000 });
}

// One request to the org's API, with a JSON body.
function salesforce(session, path, body) {
  return post(session.instance + API + path, { Authorization: "Bearer " + session.token, "Content-Type": "application/json" }, JSON.stringify(body));
}

// Salesforce's own word for an error, such as INVALID_FIELD: a closed word in capitals, never its message, which may repeat
// what was sent.
function errorCode(body) {
  const code = Array.isArray(body) && object(body[0]) ? body[0].errorCode : null;
  return typeof code === "string" && /^[A-Z][A-Z0-9_]{2,60}$/.test(code) ? code : null;
}

// A refusal in this plugin's own words: the step, the status and Salesforce's error code.
function refusal(status, body, step) {
  const code = errorCode(body);
  const where = " (" + step + ", " + status + (code === null ? "" : " " + code) + ")";
  if (status === 429 || code === "REQUEST_LIMIT_EXCEEDED") {
    return host.fail({ class: "transient", code: "salesforce_rate_limited", message: "the org's limit of API requests is reached" + where });
  }
  if (status === 0 || status === 408 || status >= 500 || code === "UNABLE_TO_LOCK_ROW") {
    return host.fail({ class: "transient", code: "salesforce_unavailable", message: "Salesforce did not take the request for now" + where });
  }
  if (status === 401) {
    return host.fail({ class: "permanent", code: "salesforce_unauthorized", message: "Salesforce refused the token" + where + ": sign in again with `sf org login web`, or check the app of the consumer key" });
  }
  if (status === 403) {
    return host.fail({ class: "permanent", code: "salesforce_forbidden", message: "Salesforce did not allow the signed-in user this request" + where });
  }
  return host.fail({ class: "permanent", code: "salesforce_refused", message: "Salesforce refused the request" + where });
}

// An answer that worked by its status and is not the one Salesforce documents: nothing is taken as found or written. It is
// transient because every attempt looks the person up and reads the tasks before it writes. A create is the one step this
// does not cover (createLead).
function unreadable(step) {
  return host.fail({ class: "transient", code: "salesforce_answer_unreadable", message: "Salesforce's answer was not what its reference describes (" + step + ")" });
}

// A text inside a SOQL string, by the reference's table of escape sequences; a control character it has no letter for goes
// as \uXXXX, which the same table gives.
const ESCAPES = { "\\": "\\\\", "'": "\\'", "\"": "\\\"", "\n": "\\n", "\r": "\\r", "\t": "\\t", "\b": "\\b", "\f": "\\f" };
function soql(value) {
  return "'" + String(value).replace(/[\\'"\u0000-\u001f\u007f]/g, (c) =>
    Object.prototype.hasOwnProperty.call(ESCAPES, c) ? ESCAPES[c] : "\\u" + c.charCodeAt(0).toString(16).padStart(4, "0")) + "'";
}

// Queries run by one POST to the composite resource, each a GET named in its body, so the path the plugin host logs carries
// no query. The query is URL-encoded as the reference asks, which also leaves no "@{" for the resource to expand. The answer
// is 200 whatever became of each query: the results come back by name, each {status, body}, for the step to judge.
function query(session, resource, queries, step) {
  const names = Object.keys(queries);
  const response = salesforce(session, "/composite", {
    allOrNone: false,
    compositeRequest: names.map((name) => ({ method: "GET", url: API + "/" + resource + "?q=" + encodeURIComponent(queries[name]), referenceId: name })),
  });
  const answer = json(response.body);
  if (response.status !== 200) {
    throw refusal(response.status, answer, step);
  }
  const results = {};
  for (const entry of object(answer) && Array.isArray(answer.compositeResponse) ? answer.compositeResponse : []) {
    if (object(entry) && names.includes(entry.referenceId) && Number.isInteger(entry.httpStatusCode)) {
      results[entry.referenceId] = { status: entry.httpStatusCode, body: entry.body };
    }
  }
  if (Object.keys(results).length !== names.length) {
    throw unreadable(step);
  }
  return results;
}

// The records of one query's result, or the failure it is.
function records(result, step) {
  if (result.status !== 200) {
    throw refusal(result.status, result.body, step);
  }
  const body = result.body;
  if (!object(body) || typeof body.done !== "boolean" || !Array.isArray(body.records) || !body.records.every((record) => object(record) && id(record.Id))) {
    throw unreadable(step);
  }
  return body.records;
}

// A record's id: 15 letters and digits, or 18.
function id(value) {
  return typeof value === "string" && /^[A-Za-z0-9]{15}(?:[A-Za-z0-9]{3})?$/.test(value);
}

// The person's record: the contact that holds the address, else the lead that does and is not converted, else null. Where
// several do, the first by id, every time while the records holding the address do not change. SOQL compares an email
// without regard to case.
function findPerson(session, email) {
  const step = "finding the person";
  const results = query(session, "query", {
    contact: "SELECT Id FROM Contact WHERE Email = " + soql(email) + " ORDER BY Id LIMIT 1",
    lead: "SELECT Id FROM Lead WHERE Email = " + soql(email) + " AND IsConverted = false ORDER BY Id LIMIT 1",
  }, step);
  for (const kind of ["contact", "lead"]) {
    const found = records(results[kind], step);
    if (found.length > 0) {
      return { id: found[0].Id, kind };
    }
  }
  return null;
}

// A lead made for the address, with the names Jason holds, cut to Salesforce's lengths. Salesforce asks a last name and a
// company of every lead: where Jason holds none, the first name or else the address stands for the one, and "[not provided]"
// for the other. A create whose answer was lost, came back as a 2xx that is not the documented one, or as a 5xx other than
// 503, may have made the lead, so it ends permanent and nothing is tried again.
function createLead(session, email, held) {
  const step = "creating the lead";
  const of = (key, most) => (held && named(held[key]) ? held[key].slice(0, most) : null);
  const first = of("first_name", 40);
  const last = of("last_name", 80);
  const title = of("title", 128);
  const body = { LastName: last || first || email.slice(0, 80), Company: of("company", 255) || "[not provided]", Email: email };
  if (last !== null && first !== null) {
    body.FirstName = first;
  }
  if (title !== null) {
    body.Title = title;
  }
  const response = salesforce(session, "/sobjects/Lead", body);
  const answer = json(response.body);
  const status = response.status;
  const made = status >= 200 && status < 300;
  if (status === 0 || status === 408 || (status >= 500 && status !== 503) || (made && !created(answer))) {
    throw host.fail({ class: "permanent", code: "salesforce_create_unconfirmed", message: "Salesforce may have made the lead and did not confirm it (creating the lead): look for it in Salesforce, then rewind the kind to this line" });
  }
  if (!made) {
    throw refusal(status, answer, step);
  }
  return { id: answer.id, kind: "lead" };
}

function created(answer) {
  return object(answer) && answer.success === true && id(answer.id);
}

// Whether a task this plugin logged on the person already carries the marker. Salesforce cannot filter by a task's
// description, so the tasks whose subject is this plugin's are read and compared here, in the order of their ids, each page
// from the last id of the one before. queryAll also gives tasks Salesforce has archived; deleted ones are left out. A check
// that cannot read every such task writes nothing.
function alreadyLogged(session, found, marker) {
  const step = "reading the person's tasks";
  let after = null;
  for (let page = 0; page < PAGES; page++) {
    const result = query(session, "queryAll", {
      tasks: "SELECT Id, Description FROM Task WHERE WhoId = " + soql(found.id) + " AND Subject LIKE " + soql(SUBJECT + "%") + " AND IsDeleted = false"
        + (after === null ? "" : " AND Id > " + soql(after)) + " ORDER BY Id LIMIT " + PAGE,
    }, step).tasks;
    const tasks = records(result, step);
    for (const task of tasks) {
      if (typeof task.Description === "string" && carries(task.Description, marker)) {
        return true;
      }
    }
    if (result.body.done && tasks.length < PAGE) {
      return false;
    }
    if (tasks.length === 0) {
      throw unreadable(step);
    }
    after = tasks[tasks.length - 1].Id;
  }
  throw host.fail({ class: "permanent", code: "salesforce_check_incomplete", message: "the person has more of this plugin's tasks than the check reads, so nothing was written" });
}

// Whether a task's description carries the marker as a whole token: an occurrence counts only where neither the character
// before it nor the one after it could be part of a marker, so jason:msg:reply:123 is not found inside jason:msg:reply:12345.
const MARKER_CHARACTER = /[A-Za-z0-9._:\/%-]/;
function carries(text, marker) {
  for (let at = text.indexOf(marker); at >= 0; at = text.indexOf(marker, at + 1)) {
    if (!MARKER_CHARACTER.test(text.charAt(at - 1)) && !MARKER_CHARACTER.test(text.charAt(at + marker.length))) {
      return true;
    }
  }
  return false;
}

// One task on the person, closed, dated the UTC day of the fact. A task whose answer was lost is transient, not ambiguous:
// the retry comes after a wait and reads the tasks first.
function logTask(session, found, fact, marker) {
  const step = "logging the task";
  const configured = host.config("task_status");
  const body = {
    WhoId: found.id,
    Subject: (SUBJECT + fact.subject).slice(0, 255),
    Description: fact.lines.concat([marker]).join("\n"),
    Status: named(configured) ? configured : "Completed",
  };
  const at = Date.parse(fact.moment);
  if (!isNaN(at)) {
    body.ActivityDate = new Date(at).toISOString().slice(0, 10);
  }
  const response = salesforce(session, "/sobjects/Task", body);
  const answer = json(response.body);
  if (response.status < 200 || response.status >= 300) {
    throw refusal(response.status, answer, step);
  }
  if (!created(answer)) {
    throw unreadable(step);
  }
  return answer.id;
}

// The envelope handed on, with what became of the line under `salesforce`.
function answer(input, outcome) {
  const envelope = {};
  const given = object(input.envelope) ? input.envelope : {};
  for (const key of Object.keys(given)) {
    envelope[key] = given[key];
  }
  envelope.salesforce = outcome;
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
  const create = host.config("create_leads");
  return typeof create === "string" && create.toLowerCase() === "true";
}

export function invoke(operation, input) {
  if (typeof operation !== "string" || !input || !input.line || input.line.kind !== operation || !Object.prototype.hasOwnProperty.call(KINDS, operation)) {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "the Salesforce plugin takes a journal line of a kind it declares, under the line's own kind" });
  }
  const line = input.line;
  const fact = KINDS[operation](line, object(line.new) ? line.new : {});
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

  // Asked only for a line that needs Salesforce.
  const session = signIn();
  let found = findPerson(session, email);
  if (found === null) {
    if (!fact.creates || !creating()) {
      return skipped(input, "person_not_in_salesforce");
    }
    // Looked up again at once before the create, so a record made since the first lookup is used rather than doubled.
    found = findPerson(session, email) || createLead(session, email, held);
  }

  const marker = "jason:" + fact.key;
  if (alreadyLogged(session, found, marker)) {
    host.log("info", "the task was already logged", { line: line.id });
    return answer(input, { outcome: "already_written", person: found.id, object: found.kind });
  }
  const task = logTask(session, found, fact, marker);
  host.log("info", "logged the task", { line: line.id, task });
  return answer(input, { outcome: "written", person: found.id, object: found.kind, task });
}
