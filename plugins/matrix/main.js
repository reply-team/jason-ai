// The Matrix plugin: Jason's pointer - the counts the runtime composes, and where to look - posted to one room of one
// homeserver, as plain text that mentions nobody. It cannot encrypt, so before each message it asks the homeserver whether
// the room is encrypted, and posts nothing to one that is.
const DEFAULT_HOMESERVER = "https://matrix-client.matrix.org";

// A homeserver's address: a scheme and a host with an optional port. The plugin host takes http for loopback alone.
const HOMESERVER = /^https?:\/\/[A-Za-z0-9.-]+(:[0-9]{1,5})?\/?$/;

// A room's id, in the characters a URL's path carries as they are. The id stands in the path of every request and the host
// logs the path, masking a setting only where it is spelled as it was set and is at least eight characters long: so an id
// that would need escaping, or is shorter, is refused rather than written to a log.
const ROOM = /^![A-Za-z0-9._~!$&'()*+,;=:@-]{7,254}$/;

// How long the question about encryption may take, of the fifteen seconds the whole delivery has.
const QUESTION_TIMEOUT_MS = 5000;

function fail(kind, code, message) {
  return host.fail({ class: kind, code: code, message: message });
}

// The answer's body where it is a JSON object, else null.
function json(response) {
  let body;
  try { body = JSON.parse(response.body); } catch (e) { return null; }
  return body !== null && typeof body === "object" && !Array.isArray(body) ? body : null;
}

// Matrix's own code for a refusal, a fixed word such as M_FORBIDDEN, or nothing. The text beside it is never repeated: a
// homeserver writes the account's and the room's ids in it.
function errcode(response) {
  const body = json(response);
  return body !== null && typeof body.errcode === "string" && /^M_[A-Z_]{1,60}$/.test(body.errcode) ? body.errcode : "";
}

function said(response) {
  const code = errcode(response);
  return " (" + response.status + (code ? " " + code : "") + ")";
}

// The seconds a Retry-After gives, where it gives a number of them.
function retryAfter(response) {
  const value = response.headers && response.headers["retry-after"];
  return typeof value === "string" && /^[0-9]{1,6}$/.test(value) ? ", retry after " + value + " s" : "";
}

// The failures both requests share; what is left is the caller's to read.
function check(response) {
  if (response.status === 0) {
    // The system's own words for it name the host, so they are not repeated.
    throw fail("transient", "notification_unreachable", "the homeserver did not answer");
  }
  if (response.status === 401) {
    throw fail("permanent", "notification_unauthorized", "the homeserver did not accept the access token" + said(response) + ": it may be wrong, expired or signed out");
  }
  if (response.status === 403) {
    throw fail("permanent", "notification_refused", "the account may not post in the room" + said(response) + ": it may not have joined it, or may not send messages there");
  }
  if (response.status === 429 || response.status >= 500) {
    throw fail("transient", "notification_unreachable", "the homeserver cannot take messages for now" + said(response) + retryAfter(response));
  }
}

export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw fail("validation", "unknown_operation", "matrix delivers notification.send only");
  }
  const token = host.config("token") || host.env("MATRIX_ACCESS_TOKEN");
  if (!token) {
    throw fail("permanent", "notification_unauthorized", "no access token: set it under Plugins:Config:matrix:token or in MATRIX_ACCESS_TOKEN");
  }
  if (/[^\x21-\x7e]/.test(token)) {
    throw fail("permanent", "notification_unauthorized", "the access token has a space or a character no token has: paste it alone, as it was given");
  }
  const room = host.config("room");
  if (!room) {
    throw fail("permanent", "notification_refused", "no room: set its id under Plugins:Config:matrix:room");
  }
  if (!ROOM.test(room)) {
    throw fail("permanent", "notification_refused", "what Plugins:Config:matrix:room holds is not a room's id: it begins with an exclamation mark, and an address that begins with # is not one");
  }
  const homeserver = host.config("homeserver") || DEFAULT_HOMESERVER;
  if (!HOMESERVER.test(homeserver)) {
    throw fail("permanent", "notification_refused", "what Plugins:Config:matrix:homeserver holds is not a homeserver's address: it is https:// and a host, with nothing after");
  }
  const base = homeserver.replace(/\/$/, "") + "/_matrix/client/v3/rooms/" + room;
  const authorization = "Bearer " + token;

  // A room is encrypted when its state holds m.room.encryption. Only Matrix's own "there is none" lets the message go: any
  // other answer leaves the question open, and nothing is posted on it.
  const state = host.http({ method: "GET", url: base + "/state/m.room.encryption", headers: { Authorization: authorization },
    timeout_ms: QUESTION_TIMEOUT_MS });
  check(state);
  if (state.status === 200 && json(state) !== null) {
    throw fail("permanent", "notification_refused", "the room is encrypted, and this plugin cannot encrypt: nothing was posted, name an unencrypted room");
  }
  if (state.status !== 404 || errcode(state) !== "M_NOT_FOUND") {
    throw fail("permanent", "notification_refused", "the answer is not a Matrix homeserver's" + said(state) + ": nothing was posted, check the homeserver's address");
  }

  // A POST without a transaction id, since the plugin host sends GET and POST alone; the specification's own send is a PUT.
  // m.text, not m.notice, which clients by default do not notify of; an empty m.mentions says the message mentions nobody.
  const sent = host.http({ method: "POST", url: base + "/send/m.room.message",
    headers: { Authorization: authorization, "Content-Type": "application/json" },
    body: JSON.stringify({ msgtype: "m.text", body: input.message, "m.mentions": {} }) });
  check(sent);
  if (sent.status === 405 || (sent.status === 404 && errcode(sent) !== "M_NOT_FOUND")) {
    throw fail("permanent", "notification_refused", "the homeserver does not take a message sent with POST" + said(sent) + ": Synapse and Dendrite do, and this plugin works with those");
  }
  if (sent.status < 200 || sent.status >= 300) {
    throw fail("permanent", "notification_refused", "the homeserver refused the message" + said(sent));
  }
  const answer = json(sent);
  if (answer === null || typeof answer.event_id !== "string" || answer.event_id.length === 0) {
    throw fail("transient", "notification_unreachable", "the answer to the message was not the one Matrix documents (" + sent.status + ")");
  }
  return { result: { receipt: answer.event_id.slice(0, 256) } };
}
