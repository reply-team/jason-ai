// The Resend email plugin: Jason's pointer - the counts the runtime composes, and where to look - sent as one plain-text
// email with Resend's Send Email. The pointer's title is the subject and its text the body: nothing else is sent, no
// HTML, no attachment, no copy to anybody.
const API = "https://api.resend.com/emails";

// What Resend's reference asks every client to send: a User-Agent, without which a request is answered with a 403. The
// version is the one plugin.yaml names, which the host hands the package as context.plugin.version, so a bump of the
// manifest is the whole bump.
const PRODUCT = "jason-resend-email";

// What may stand in an Idempotency-Key as this package writes it: the package's id, the destination's name and the
// notification's id, joined by '/'. Resend states a length of 1 to 256 characters and no character set.
const IDEMPOTENCY_KEY = /^[A-Za-z0-9_\/-]{1,256}$/;

// An API key as Resend makes them: re_ and letters, digits, '_' and '-'. The prefix is not required; the alphabet is, so
// that nothing but a key can reach the Authorization header, and at least eight, since the host masks no shorter value.
const KEY = /^[A-Za-z0-9_-]{8,200}$/;

// One address: no space, no angle bracket, comma, semicolon, quote, bracket or backslash, an @ and a domain with a dot.
const ADDRESS = /^[^\s@<>,;"()\[\]\\]+@[^\s@<>,;"()\[\]\\]+\.[^\s@<>,;"()\[\]\\]+$/;

// A sender is an address, or a name and an address as Resend writes it: Name <email@example.com>. The name has no angle
// bracket, quote, comma, semicolon or @, and no control character, so no second header or second address can ride in it.
const NAMED = /^([^<>"@,;\u0000-\u001f\u007f]{1,100})<([^<>]+)>$/;

// A name Resend gives an error, as the table of its errors page writes them: lower-case words joined by '_'. Anything else
// is not repeated, since a message of Resend's may carry an address.
const ERROR_NAME = /^[a-z][a-z_]{0,63}$/;

// What the settings say for a key, and where they say nothing what the environment says.
function setting(key, variable) {
  const configured = host.config(key);
  return typeof configured === "string" && configured.length > 0 ? configured : (variable ? host.env(variable) : null);
}

function isAddress(value) {
  return typeof value === "string" && value.length <= 254 && ADDRESS.test(value);
}

function isSender(value) {
  if (typeof value !== "string" || value.length > 400) {
    return false;
  }
  const named = NAMED.exec(value);
  return named ? named[1].trim().length > 0 && isAddress(named[2]) : isAddress(value);
}

// Resend's own name for a refusal, from the body its error table documents, and on a wait the seconds its retry-after
// header says; never the message, which is Resend's words about the person's own address.
function describe(response, withRetry) {
  let said = "";
  try {
    const name = JSON.parse(response.body).name;
    if (typeof name === "string" && ERROR_NAME.test(name)) {
      said = ": " + name;
    }
  } catch (e) { /* not JSON: the status alone */ }
  const retry = response.headers ? response.headers["retry-after"] : null;
  if (withRetry && said && typeof retry === "string" && /^[0-9]{1,5}$/.test(retry)) {
    said += "; retry after " + retry + " s";
  }
  return said;
}

function nameOf(response) {
  try {
    const name = JSON.parse(response.body).name;
    return typeof name === "string" ? name : "";
  } catch (e) { return ""; }
}

// The one message of Resend's that is read, and never repeated: its errors page lists a 400 and a 401 validation_error
// "API key is invalid" and says every endpoint returns it when the Authorization header is not a valid key.
function isInvalidKey(response) {
  try {
    const body = JSON.parse(response.body);
    return body.name === "validation_error" && body.message === "API key is invalid";
  } catch (e) { return false; }
}

export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "resend-email delivers notification.send only" });
  }
  const binding = context.binding || {};
  // Everything a person gives this plugin is a value of Plugins:Config:resend-email, never of the binding: a settings file
  // is read as text and a number-shaped string of it is read back as a number. The binding may name a destination, whose own
  // address is read under its name, <name>_to; the key and the sender are the account's and the same for every destination.
  // With no name the recipient is to, and where the settings say nothing, the granted variable.
  const named = typeof binding.destination === "string";
  const toKey = named ? binding.destination + "_to" : "to";
  const key = setting("api_key", "RESEND_API_KEY");
  const from = setting("from", "RESEND_FROM");
  const to = setting(toKey, named ? null : "RESEND_TO");
  if (!key) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "no API key: set it under Plugins:Config:resend-email:api_key or in RESEND_API_KEY" });
  }
  if (!KEY.test(key)) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "the API key is not one: it is letters, digits, - and _ alone, as Resend shows it, with no space and no \"Bearer\" before it" });
  }
  if (!from) {
    throw host.fail({ class: "permanent", code: "notification_refused", message: "no sender: set it under Plugins:Config:resend-email:from or in RESEND_FROM" });
  }
  if (!isSender(from)) {
    throw host.fail({ class: "permanent", code: "notification_refused", message: "the sender is not an address: it is one address, or a name and an address as Name <email@example.com>" });
  }
  if (!to) {
    // The line that records the failure reaches every subscriber of its kind, so the message names no value of the binding
    // and no key built from one: for a named destination it names the setting the manifest declares, and jason plugin list
    // names the key with the name in place.
    throw host.fail({ class: "permanent", code: "notification_refused", message: "no recipient: " + (named
      ? "the to setting of the destination this channel is named with is missing, and jason plugin list names it"
      : "set it under Plugins:Config:resend-email:to or in RESEND_TO") });
  }
  if (!isAddress(to)) {
    throw host.fail({ class: "permanent", code: "notification_refused", message: "the recipient is not one address: it is a single email address, with no name and no list" });
  }
  const plugin = context.plugin || {};
  const headers = { "Content-Type": "application/json", Authorization: "Bearer " + key, "User-Agent": PRODUCT + "/" + plugin.version };
  // The runtime tries a pointer once more after a transient failure, and an idempotency key is what Resend's reference
  // gives to prevent duplicated emails; it keeps one for 24 hours and answers a key it has seen with a different body 409.
  // Every channel is handed the same notification id for one pointer, and a second package, or a second destination, sends
  // to the same Resend account with another recipient, so the key names the package and the destination as well: it is the
  // same across a pointer's two tries and no other package's or destination's, and holds no address.
  const correlation = context.correlation_id;
  const idempotencyKey = plugin.id + "/" + (named ? binding.destination : "default") + "/" + correlation;
  if (typeof correlation === "string" && IDEMPOTENCY_KEY.test(idempotencyKey)) {
    headers["Idempotency-Key"] = idempotencyKey;
  }
  const subject = typeof input.title === "string" && input.title.length > 0 ? input.title.slice(0, 200) : "Jason";
  const response = host.http({ method: "POST", url: API, headers: headers,
    body: JSON.stringify({ from: from, to: to, subject: subject, text: input.message }) });
  if (response.status === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Resend did not answer: " + response.error });
  }
  if (response.status === 401 || (response.status === 403 && nameOf(response) !== "validation_error") || (response.status === 400 && isInvalidKey(response))) {
    const said = describe(response, false);
    // A 403 whose type cannot be read may be the key, the sender or the recipient, or a gateway in front of Resend; the
    // code stays the key's, since that is where a person looks first, and the words say the rest.
    const message = response.status === 403 && !said
      ? "Resend, or something in front of it, refused the request (403): the key, or the sender or recipient the account may use"
      : "Resend did not accept the API key (" + response.status + ")" + said;
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: message });
  }
  if (response.status === 429 || response.status >= 500 || (response.status === 409 && nameOf(response) === "concurrent_idempotent_requests")) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Resend cannot take messages for now (" + response.status + ")" + describe(response, true) });
  }
  if (response.status < 200 || response.status >= 300) {
    // A 403 validation_error is what Resend answers an email it will not send as it stands: a sender whose domain is not
    // verified, or the test sender writing to an address that is not the account's own.
    const hint = response.status === 403 ? "; usually a sender whose domain is not verified, or the test sender writing to an address that is not the account's own" : "";
    throw host.fail({ class: "permanent", code: "notification_refused", message: "Resend refused the message (" + response.status + ")" + describe(response, false) + (describe(response, false) ? hint : "") });
  }
  // 200 is Resend's one success, and its body is the id of the email. A 2xx with any other body (a proxy's or a gateway's
  // page) is not Resend's answer, and nothing may have been sent, so it is unreachable and tried once more, as Slack's,
  // Telegram's and Discord's are.
  let id;
  try { id = JSON.parse(response.body).id; } catch (e) { id = undefined; }
  if (typeof id !== "string" || id.length === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Resend's answer was not the id it documents" });
  }
  return { result: { receipt: id.slice(0, 256) } };
}
