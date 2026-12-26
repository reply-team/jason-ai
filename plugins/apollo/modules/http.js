// The HTTP side of a provider: one request, and the one table that says what each way it can go wrong means to Jason.
// Nothing here knows the vendor: the caller gives the host, the header the key goes in and what each status means there.
//
// A call answers `{ json, headers, status }` or `{ trouble, id, headers, status }`, a name in TROUBLES and the provider's own
// error code, and never throws, so an operation that has already spent something can decide before it fails. `raise` turns a
// trouble into the failure. A message names the vendor, the step and the status, never the key, a value of the request or the
// provider's text.

export const TROUBLES = {
  // No answer, or one that cannot be read: the provider may have acted. Whether it is repeated is the operation's contract's.
  lost: { class: "ambiguous", code: "provider_answer_lost", says: "gave no answer that can be read" },
  rate_limited: { class: "transient", code: "rate_limited", says: "asked for fewer requests" },
  unavailable: { class: "transient", code: "provider_unavailable", says: "did not answer for now" },
  key_refused: { class: "blocked", code: "provider_blocked", says: "refused the API key", reason: "credential" },
  not_permitted: { class: "blocked", code: "provider_blocked", says: "does not let this API key make the request", reason: "credential" },
  no_credits: { class: "blocked", code: "provider_blocked", says: "says the account's credits are used up", reason: "billing" },
  // The words of the request were refused, on an operation that takes a definition; elsewhere it is `refused`.
  rejected: { class: "validation", code: "definition_rejected", says: "refused the definition" },
  refused: { class: "permanent", code: "provider_call_failed", says: "refused the request" },
  too_large: { class: "permanent", code: "provider_answer_too_large", says: "gave an answer larger than a plugin may read" },
};

// One POST of a JSON body, its query, an array of [name, value], in the URL. `provider` is { base, headers, timeout_ms,
// idOf(json), troubleOf(status) }: idOf reads the provider's own error code, or null, and troubleOf names the trouble of a
// status that is not a 2xx, or null for one it has no word for.
export function post(provider, path, query, body) {
  const headers = Object.assign({ "Content-Type": "application/json" }, provider.headers);
  return send(provider, { method: "POST", url: urlOf(provider, path, query), headers, body: JSON.stringify(body) });
}

export function urlOf(provider, path, query) {
  const pairs = query.map(([name, value]) => encodeURIComponent(name) + "=" + encodeURIComponent(String(value)));
  return provider.base + path + (pairs.length > 0 ? "?" + pairs.join("&") : "");
}

function send(provider, request) {
  const response = host.http(Object.assign({ timeout_ms: provider.timeout_ms }, request));
  const status = response.status;
  const headers = response.headers || {};
  if (status === 0) {
    return { trouble: "lost", id: null, headers, status };
  }
  if (response.truncated) {
    return { trouble: "too_large", id: null, headers, status };
  }

  const json = parsed(response.body);
  if (status >= 200 && status < 300) {
    return json === null ? { trouble: "lost", id: null, headers, status } : { json, headers, status };
  }

  const id = json !== null ? provider.idOf(json) : null;
  const known = provider.troubleOf(status);
  return { trouble: known !== null ? known : status === 408 || status >= 500 ? "unavailable" : "refused", id, headers, status };
}

export function raise(vendor, step, answer, detail) {
  const trouble = TROUBLES[answer.trouble];
  const id = answer.id !== null && answer.id !== undefined && /^[A-Za-z0-9_.]{1,100}$/.test(answer.id) ? ", " + answer.id : "";
  const failure = {
    class: trouble.class,
    code: trouble.code,
    message: vendor + " " + trouble.says + " (" + step + ", " + answer.status + id + ")" + (detail ? ": " + detail : ""),
  };
  if (trouble.reason !== undefined) {
    failure.block = { scope: "account", reason: trouble.reason };
  }
  throw host.fail(failure);
}

function parsed(body) {
  try {
    const json = JSON.parse(body);
    return json !== null && typeof json === "object" && !Array.isArray(json) ? json : null;
  } catch (unreadable) {
    return null;
  }
}
