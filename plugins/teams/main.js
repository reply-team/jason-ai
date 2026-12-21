// The Microsoft Teams plugin: Jason's pointer - the counts the runtime composes, and where to look - posted to a Teams
// channel or chat by a Workflows flow, as an Adaptive Card holding the pointer's text alone. The URL the flow gives is the
// credential, whole: it is read from the settings or a granted variable, sent as it was copied, and no part of it is ever
// put in a message this plugin returns. The plugin host masks the whole value wherever it would write it, and its line
// about the call names the path, never the query that carries the signature.
const SCHEME = "https://";

// The variable read for the destination a binding does not name, where the settings hold no url.
const VARIABLE = "TEAMS_WEBHOOK_URL";

// What is wrong with a value that should be the whole URL a flow gives, or null: the scheme, a host with an optional port
// and no user, a path, and a query with a sig parameter; no fragment and no space. The signature's place among the
// parameters is not the plugin's to know, so any order is taken.
function problem(url) {
  if (url.slice(0, SCHEME.length).toLowerCase() !== SCHEME) {
    return "is not an " + SCHEME.slice(0, -3) + " URL";
  }
  if (/[\s#]/.test(url)) {
    return "has a space or a #";
  }
  const rest = url.slice(SCHEME.length);
  const slash = rest.indexOf("/");
  const mark = rest.indexOf("?");
  if (slash < 0 || (mark >= 0 && mark < slash)) {
    return "has no path";
  }
  if (!/^[A-Za-z0-9.-]+(:[0-9]{1,5})?$/.test(rest.slice(0, slash))) {
    return "has no host, or names a user before it";
  }
  if (mark < 0 || !rest.slice(mark + 1).split("&").some(function (part) { return /^sig=./.test(part); })) {
    return "has no sig parameter";
  }
  return null;
}

// The seconds a Retry-After gives, where it gives a number of them.
function retryAfter(response) {
  const value = response.headers && response.headers["retry-after"];
  return typeof value === "string" && /^[0-9]{1,6}$/.test(value) ? ", retry after " + value + " s" : "";
}

export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "teams delivers notification.send only" });
  }
  const binding = context.binding || {};
  // The binding names a destination, a key of Plugins:Config:teams; without one the key is url, and where that says
  // nothing, the granted variable. The binding's schema holds it to a name, so it holds no part of a URL.
  const named = typeof binding.destination === "string";
  const key = named ? binding.destination : "url";
  // The place a failure's message names. The line that records the failure reaches every subscriber of its kind, so it
  // names no value of the binding and no key built from one, and a named destination's key is its name: for one, the
  // message names the setting the manifest declares, and jason plugin list names the key.
  const where = named ? "the url setting of the destination this channel is named with" : "Plugins:Config:teams:url or " + VARIABLE;
  const configured = host.config(key);
  const url = typeof configured === "string" && configured.length > 0 ? configured : (named ? null : host.env(VARIABLE));
  if (typeof url !== "string" || url.length === 0) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized",
      message: "no webhook URL: " + where + (named ? " is missing, and jason plugin list names it" : " holds none") });
  }
  const wrong = problem(url);
  if (wrong !== null) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized",
      message: "what " + where + " holds " + wrong + ": it is the whole URL the flow gave, pasted as it was copied" });
  }
  // The card envelope Teams documents for a Workflows webhook, one text block with the pointer.
  const card = { type: "message", attachments: [{ contentType: "application/vnd.microsoft.card.adaptive", contentUrl: null,
    content: { $schema: "http://adaptivecards.io/schemas/adaptive-card.json", type: "AdaptiveCard", version: "1.2",
      body: [{ type: "TextBlock", text: input.message, wrap: true }] } }] };
  const response = host.http({ method: "POST", url: url, headers: { "Content-Type": "application/json" }, body: JSON.stringify(card) });
  // No status, a refusal and a 5xx say only the status: the host's error text and the flow's body are never repeated, so
  // nothing of the address can reach the journal from here.
  if (response.status === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Teams' Workflows did not answer" });
  }
  if (response.status === 401 || response.status === 403 || response.status === 404) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "the flow did not accept the URL (" + response.status + "): the URL may be wrong, or the flow turned off or deleted" });
  }
  if (response.status === 408 || response.status === 429 || response.status >= 500) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "the flow cannot take requests for now (" + response.status + ")" + retryAfter(response) });
  }
  if (response.status < 200 || response.status >= 300) {
    throw host.fail({ class: "permanent", code: "notification_refused", message: "the flow refused the request (" + response.status + ")" });
  }
  // A 2xx is delivered. A 202 is the one answer Microsoft documents: a flow without a Response action "responds
  // immediately with the 202 Accepted status", which is the template the README says to keep. No page gives the status of
  // the Teams trigger itself, so any other 2xx from the flow's host is taken as accepted too: retrying it would post a
  // pointer the flow may already have taken a second time. A 2xx says only that the flow took the request and names no
  // message, so there is no receipt.
  return { result: {} };
}
