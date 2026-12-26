// The Notion subscriber: it keeps one Notion database of positive replies and booked conversations, one page per person.
// For each verdict on a reply and each opt-out it was granted, it finds the person's page by email, makes the page where the
// verdict is a positive one and the database holds none, and adds the fact as one comment on that page. It reads Jason
// through contact.get alone, writes nothing into Jason, and never edits or deletes anything in Notion. The envelope it was
// handed goes on with one key of its own, `notion`, which says what became of the line.
//
// An address travels in a request's body and nowhere else, and a name too: a URL here carries Notion's ids and the one
// property name `Email`, and no log line, failure or envelope carries a person's data.

// Notion's API, and the one version of it this package speaks (https://developers.notion.com/reference/versioning).
const API = "https://api.notion.com/v1";
const VERSION = "2026-12-01";

// The one property the database needs besides its title, which every Notion database has: its name and its type.
const EMAIL = "Email";

// The look before a create reads the newest hundred pages of the database; the replay check reads a page's comments, a
// hundred at a time (Notion's maximum), five times at most.
const PAGE = 100;
const PAGES = 5;

// Notion takes at most 2000 characters in one text (https://developers.notion.com/reference/request-limits).
const TEXT = 2000;

// The verdicts that make a page, by the category words Jason's responder role writes, and how the comment opens for each.
const POSITIVE = {
  interested: "Positive reply.",
  meeting_requested: "Positive reply: asks for a meeting.",
  meeting_booked: "Meeting booked.",
};

// Below this confidence the responder role records a guess and asks a person; the person's answer is a verdict of its own.
const SURE = 0.7;

const REACTIONS = { act: "act on it", draft: "a draft to review", escalate: "a person to look", none: "nothing" };
const NATURES = { person: "a person's answer", automatic: "an automatic reply", bounce: "a failed delivery", opt_out: "asks not to be written to" };

function has(table, key) {
  return typeof key === "string" && Object.prototype.hasOwnProperty.call(table, key);
}

function word(table, value) {
  return has(table, value) ? table[value] : String(value);
}

function named(value) {
  return typeof value === "string" && value.length > 0;
}

function object(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

// What the settings say for a key, and where they say nothing what the environment says.
function setting(key, variable) {
  const configured = host.config(key);
  return named(configured) ? configured : host.env(variable);
}

// The database's id: the 32 characters before the question mark of its link, or the id itself, with dashes or without.
function databaseId(value) {
  const found = /([0-9a-f]{32})\/?$/i.exec(value.trim().split(/[?#]/)[0].replace(/-/g, ""));
  return found ? found[1].toLowerCase() : null;
}

function campaign(line) {
  return named(line.campaign_name) ? line.campaign_name : named(line.campaign_id) ? line.campaign_id : "a campaign";
}

// A moment as a comment says it, in UTC to the minute: a comment's own time is when it was written, not when the fact was.
function when(preposition, moment) {
  const at = Date.parse(moment);
  return isNaN(at) ? "" : " " + preposition + " " + new Date(at).toISOString().slice(0, 16).replace("T", " ") + " UTC";
}

// Each kind's fact: who it is about, the comment's lines, and whether the person's page may be made for it.
const KINDS = {
  reply_classified(line, n) {
    const confined = n.confined === true;
    const byPerson = !confined && line.actor && line.actor.type === "human";
    const natural = n.nature === null || n.nature === undefined || n.nature === "person";
    const positive = has(POSITIVE, n.category) && natural && Number(n.confidence) >= SURE;
    const lines = positive ? [POSITIVE[n.category]] : [];
    lines.push(
      (byPerson ? "A verdict recorded by a person" : "Jason's verdict") + " on the reply" + when("of", n.message_at) + " in the campaign " + campaign(line) + ": "
        + n.category + (named(n.nature) ? ", " + word(NATURES, n.nature) : "") + ", confidence " + Math.round(Number(n.confidence) * 100)
        + "%, to do: " + word(REACTIONS, n.reaction) + ".");
    if (confined) {
      lines.push("Recorded under Jason's chat marker, not as a person's own verdict.");
    }
    return { contact: line.contact_id || n.contact_id, creates: positive, lines };
  },
  suppression_added(line, n) {
    return n.channel === "email"
      ? { email: n.value, creates: false, lines: ["Put on Jason's do-not-contact list for email" + when("on", line.ts) + ": Jason will not write to this address."] }
      : { skip: "channel_not_email" };
  },
};

// One request to Notion: a GET, or a POST where there is a body. The token goes as a bearer header and nowhere else.
function notion(token, path, body) {
  const headers = { Authorization: "Bearer " + token, "Notion-Version": VERSION };
  const request = { method: "GET", url: API + path, headers, timeout_ms: 15000 };
  if (body !== undefined) {
    request.method = "POST";
    headers["Content-Type"] = "application/json";
    request.body = JSON.stringify(body);
  }
  return host.http(request);
}

function parsed(response) {
  try {
    const answer = JSON.parse(response.body);
    return object(answer) ? answer : null;
  } catch (unreadable) {
    return null;
  }
}

function permanent(code, message) {
  return host.fail({ class: "permanent", code, message });
}

function transient(code, message) {
  return host.fail({ class: "transient", code, message });
}

// A refusal in this plugin's own words, by the status (https://developers.notion.com/reference/status-codes). A message
// names the step and the status only: never the token, an address or Notion's own text.
function refusal(response, step, forbidden) {
  const status = response.status;
  const at = " (" + step + ", " + status + ")";
  if (status === 429) {
    const extra = (parsed(response) || {}).additional_data;
    return object(extra) && extra.rate_limit_reason === "public_api_request_blocked"
      ? permanent("notion_blocked", "Notion has restricted this connection's access to its API" + at + ": ask Notion's support")
      : transient("notion_rate_limited", "Notion asked for fewer requests for now" + at);
  }
  if (status === 0 || status === 408 || status === 409 || status >= 500) {
    return transient("notion_unavailable", "Notion did not answer or could not finish for now" + at);
  }
  if (status === 401) {
    return permanent("notion_unauthorized", "Notion refused the token" + at + ": paste a current one");
  }
  if (status === 403) {
    return forbidden || permanent("notion_forbidden", "Notion did not allow this" + at + ": give the connection the capabilities Read content and Insert content, and see that the workspace is not at its block limit");
  }
  if (status === 404) {
    return permanent("notion_not_found", "Notion shows this connection no such database or page" + at + ": check the setting database, and share the database with the connection");
  }
  return permanent("notion_refused", "Notion refused the request" + at);
}

// An answer that worked by its status and is not the one Notion documents. Nothing is taken as found or written, and it is
// transient because every attempt looks before it writes. Making a page is the one step this does not cover (createPage).
function unreadable(step) {
  return transient("notion_answer_unreadable", "Notion's answer was not what its reference describes (" + step + ")");
}

// The answer to a read, or to a comment, as the step expects it.
function answered(response, step, accepts, forbidden) {
  if (response.status !== 200) {
    throw refusal(response, step, forbidden);
  }
  const answer = parsed(response);
  if (!answer || !accepts(answer)) {
    throw unreadable(step);
  }
  return answer;
}

// The data source that holds the database's pages. Since version 2025-09-03 a database is a container of data sources, and
// a query, a schema and a new page's parent name the data source
// (https://developers.notion.com/reference/retrieve-database, https://developers.notion.com/reference/retrieve-a-data-source).
function dataSource(token, database) {
  let step = "reading the database";
  const sources = answered(notion(token, "/databases/" + database), step, (answer) => Array.isArray(answer.data_sources)
    && answer.data_sources.every((source) => object(source) && named(source.id))).data_sources;
  if (sources.length !== 1) {
    throw permanent("notion_database_unsupported", "the database holds " + sources.length + " data sources, and the plugin writes to a database of exactly one: name another database");
  }
  step = "reading the database's properties";
  const id = encodeURIComponent(sources[0].id);
  const properties = answered(notion(token, "/data_sources/" + id), step, (answer) => object(answer.properties)).properties;
  const email = has(properties, EMAIL) ? properties[EMAIL] : null;
  if (!object(email) || email.type !== "email") {
    throw permanent("notion_property_missing", "the database has no property named " + EMAIL + " of the type Email" + (email ? " (the one of that name is of another type)" : "") + ": add it");
  }
  return sources[0].id;
}

// Pages of the data source, with the one property the plugin reads (https://developers.notion.com/reference/query-a-data-source).
// Archived pages are asked for too, so a person whose page was archived gets no second one; pages in the trash never come.
function query(token, source, step, body) {
  body.page_size = PAGE;
  body.result_type = "page";
  body.archive_status = "all";
  return answered(notion(token, "/data_sources/" + encodeURIComponent(source) + "/query?filter_properties=" + EMAIL, body), step, (answer) => Array.isArray(answer.results)
    && answer.results.every((page) => object(page) && named(page.id) && object(page.properties) && object(page.properties[EMAIL])
      && (page.properties[EMAIL].email === null || typeof page.properties[EMAIL].email === "string"))).results;
}

// The first of the pages, in the order Notion gave them, that holds the address, compared without regard to case; or null.
function holding(pages, email) {
  const wanted = email.toLowerCase();
  const page = pages.find((page) => page.properties[EMAIL].email !== null && page.properties[EMAIL].email.trim().toLowerCase() === wanted);
  return page ? page.id : null;
}

// The person's page, or null where the database holds none: the oldest where a person made several. The address is in the
// filter, in the body. Notion does not say whether `equals` minds case, so the address is asked for as Jason holds it and in
// lower case. An answer whose pages are not the ones asked for is not read as "none".
function findPage(token, source, email) {
  const step = "finding the person's page";
  const forms = [email, email.toLowerCase()].map((form) => ({ property: EMAIL, email: { equals: form } }));
  const pages = query(token, source, step, { filter: { or: forms }, sorts: [{ timestamp: "created_time", direction: "ascending" }] });
  const found = holding(pages, email);
  if (found === null && pages.length > 0) {
    throw unreadable(step);
  }
  return found;
}

// The person's page among the newest of the database, read only before a page is made. Notion does not say how soon a filter
// shows a page made a moment ago, and a page made by an earlier run of this very line must be used, not doubled.
function findNewest(token, source, email) {
  return holding(query(token, source, "reading the newest pages", { sorts: [{ timestamp: "created_time", direction: "descending" }] }), email);
}

function text(content) {
  return [{ type: "text", text: { content: content.slice(0, TEXT) } }];
}

// The person's page (https://developers.notion.com/reference/post-page): the title, by its fixed id `title`, whatever the
// database calls it, the address, and who they are as Jason holds them now. Nothing of it is ever changed afterwards.
//
// A create whose answer was lost, or is not the documented one, may have made the page, and whether a query shows it at once
// is not documented, so a retry could make a second. It ends permanent, and the person's rewind to the line finds the page or
// makes it. Notion's 503 may name the page it saved, which is then used. A 429, a 409 and a 529 say nothing was done.
function createPage(token, source, email, held, line) {
  const step = "making the person's page";
  const name = [held.first_name, held.last_name].filter(named).join(" ");
  const about = ["Added by Jason after a reply in the campaign " + campaign(line) + ". What Jason noted is in this page's comments."];
  if (named(held.company)) {
    about.push("Company: " + held.company);
  }
  if (named(held.title)) {
    about.push("Title: " + held.title);
  }
  const response = notion(token, "/pages", {
    parent: { type: "data_source_id", data_source_id: source },
    properties: { title: { title: text(name.length > 0 ? name : email) }, [EMAIL]: { email } },
    children: about.map((content) => ({ object: "block", type: "paragraph", paragraph: { rich_text: text(content) } })),
  });
  const status = response.status;
  const answer = parsed(response);
  if (status === 200 && answer && answer.object === "page" && named(answer.id)) {
    return answer.id;
  }
  if (status === 503 && answer && object(answer.additional_data) && named(answer.additional_data.committed_resource_id)) {
    return answer.additional_data.committed_resource_id;
  }
  if (status === 0 || status === 408 || (status >= 200 && status < 300) || (status >= 500 && status !== 529)) {
    throw permanent("notion_create_unconfirmed", "Notion may have made the person's page and did not confirm it (" + step + ", " + status + "): look for the page in the database, then rewind the kind to this line");
  }
  throw refusal(response, step);
}

function commentsForbidden(step) {
  return permanent("notion_comments_forbidden", "Notion did not let the connection use comments (" + step + ", 403): give it the capabilities Read comments and Insert comments");
}

// Whether a comment of the page already carries the marker (https://developers.notion.com/reference/list-comments). Notion
// lists open comments only. A check that cannot read every one writes nothing.
function alreadyWritten(token, page, marker) {
  const step = "reading the page's comments";
  let cursor = null;
  for (let read = 0; read < PAGES; read++) {
    const path = "/comments?block_id=" + encodeURIComponent(page) + "&page_size=" + PAGE + (cursor === null ? "" : "&start_cursor=" + encodeURIComponent(cursor));
    const answer = answered(notion(token, path), step, (list) => typeof list.has_more === "boolean" && (!list.has_more || named(list.next_cursor))
      && Array.isArray(list.results) && list.results.every((comment) => object(comment) && Array.isArray(comment.rich_text)), commentsForbidden(step));
    if (answer.results.some((comment) => carries(comment.rich_text, marker))) {
      return true;
    }
    if (!answer.has_more) {
      return false;
    }
    cursor = answer.next_cursor;
  }
  throw permanent("notion_check_incomplete", "the person's page has more open comments than the check reads, so nothing was written");
}

// Whether a comment's text has the marker as a line of its own, so a marker that begins another is not taken for it.
function carries(parts, marker) {
  const whole = parts.map((part) => (object(part) && typeof part.plain_text === "string" ? part.plain_text : "")).join("");
  return whole.split(/\r?\n/).some((line) => line.trim() === marker);
}

// One comment on the page (https://developers.notion.com/reference/create-a-comment). One whose answer was lost is
// transient: the retry comes after a wait and reads the comments first.
function writeComment(token, page, lines, marker) {
  const step = "adding the comment";
  const content = lines.join("\n").slice(0, TEXT - marker.length - 1) + "\n" + marker;
  const response = notion(token, "/comments", { parent: { page_id: page }, rich_text: text(content) });
  return answered(response, step, (answer) => answer.object === "comment" && named(answer.id), commentsForbidden(step)).id;
}

// The envelope handed on, with what became of the line under `notion`.
function answer(input, notion) {
  return { result: { envelope: Object.assign({}, object(input.envelope) ? input.envelope : {}, { notion }) } };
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
      throw transient(refused.code, "Jason's answer to contact.get was lost or late; the read is safe to repeat");
    }
    throw refused;
  }
}

function emailOf(contact) {
  const channels = Array.isArray(contact.channels) ? contact.channels : [];
  const emails = channels.filter((channel) => channel && channel.channel === "email" && named(channel.value));
  const primary = emails.find((channel) => channel.primary === true) || emails[0];
  return primary ? primary.value : null;
}

export function invoke(operation, input) {
  if (!input || !object(input.line) || input.line.kind !== operation || !has(KINDS, operation)) {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "the Notion plugin takes a journal line of a kind it declares, under the line's own kind" });
  }
  const token = setting("token", "NOTION_TOKEN");
  if (!named(token)) {
    throw permanent("notion_token_missing", "neither the key token under Plugins:Config:notion nor NOTION_TOKEN names a token");
  }
  const configured = host.config("database");
  if (!named(configured)) {
    throw permanent("notion_database_missing", "the key database under Plugins:Config:notion names no database");
  }
  const database = databaseId(configured);
  if (database === null) {
    throw permanent("notion_database_invalid", "the key database under Plugins:Config:notion is not a database's link or its 32-character id");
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

  const source = dataSource(token, database);
  let page = findPage(token, source, email);
  if (page === null) {
    if (!fact.creates) {
      return skipped(input, "person_not_in_notion");
    }
    page = findNewest(token, source, email);
  }

  // A page made by this very run has no comment yet, so there is none to look for.
  const marker = "jason:line:" + line.id;
  if (page === null) {
    page = createPage(token, source, email, held, line);
    host.log("info", "made the person's page", { line: line.id, page });
  } else if (alreadyWritten(token, page, marker)) {
    host.log("info", "the comment was already written", { line: line.id });
    return answer(input, { outcome: "already_written", page });
  }
  const comment = writeComment(token, page, fact.lines, marker);
  host.log("info", "added the comment", { line: line.id, comment });
  return answer(input, { outcome: "written", page, comment });
}
