// The Pushover plugin: Jason's pointer - the counts the runtime composes, and where to look - sent to one Pushover user or
// group with the messages API. Only the pointer's title and text are sent: no priority, no sound, no link, no device.
// The application's token and the user's key travel in the request's body, never in its URL, which the plugin host writes
// in its line about the call.
const API = "https://api.pushover.net/1/messages.json";

// An application token and a user or group key are each "30 characters long, and may contain the character set [A-Za-z0-9]"
// (pushover.net/api, Application Registration). A value that is not one, such as a pasted URL, is refused before a request.
const KEY = /^[A-Za-z0-9]{30}$/;

// What the settings say for a key, and where they say nothing what the environment says.
function setting(key, variable) {
  const configured = host.config(key);
  return typeof configured === "string" && configured.length > 0 ? configured : host.env(variable);
}

// A secret the person gave, or the refusal that says which setting is wrong, never its value.
function secret(key, variable, what) {
  const value = setting(key, variable);
  if (typeof value !== "string" || value.length === 0) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "neither Plugins:Config:pushover:" + key + " nor " + variable + " holds " + what });
  }
  if (!KEY.test(value)) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "the " + what.replace(/^an? /, "") + " is not one: it is 30 letters and digits, as Pushover shows it" });
  }
  return value;
}

// The answer's JSON when it is an object, else nothing.
function parse(response) {
  let answer;
  try { answer = JSON.parse(response.body); } catch (e) { return undefined; }
  return answer !== null && typeof answer === "object" && !Array.isArray(answer) ? answer : undefined;
}

// Pushover's own words for a refusal, from the errors array it documents, never more than a line.
function describe(answer) {
  if (!answer || !Array.isArray(answer.errors)) {
    return "";
  }
  const words = answer.errors.filter((error) => typeof error === "string" && error.length > 0).join("; ");
  return words.length > 0 ? ": " + words.slice(0, 200) : "";
}

// What the rate-limit headers say, the ones Pushover documents on each call to the messages endpoint: the monthly limit, what
// remains, and the Unix time the count resets. A header that is not a plain number is left out.
function limits(response) {
  const headers = response.headers || {};
  const number = (name) => {
    const value = headers[name];
    return typeof value === "string" && /^[0-9]{1,11}$/.test(value) ? Number(value) : undefined;
  };
  const limit = number("x-limit-app-limit");
  const remaining = number("x-limit-app-remaining");
  const reset = number("x-limit-app-reset");
  const parts = [];
  if (limit !== undefined && remaining !== undefined) {
    parts.push(remaining + " of " + limit + " messages left");
  }
  if (reset !== undefined) {
    parts.push("the count resets at " + new Date(reset * 1000).toISOString().replace(".000Z", "Z"));
  }
  return parts.join(", ");
}

// The words after a failure's status: Pushover's errors, then the limits where it said any.
function more(answer, response, withLimits) {
  const said = describe(answer);
  const limited = withLimits ? limits(response) : "";
  return said ? said + (limited ? "; " + limited : "") : (limited ? ": " + limited : "");
}

// A refusal of the request as Pushover words it: the parameter it names invalid as the token or the user key is a credential
// that does not work, anything else is an input it did not accept, and so is a 429, the account's monthly limit: Pushover
// says that repeating a request it answered with a 4xx "will not work, no matter how many times you retry it", so it is
// never tried again, and its limit headers say how much and until when.
function refusal(response, answer) {
  const status = response.status;
  if (status === 401 || status === 403 || (answer && (answer.token === "invalid" || answer.user === "invalid"))) {
    return host.fail({ class: "permanent", code: "notification_unauthorized", message: "Pushover did not accept the credential (" + status + ")" + more(answer, response, false) });
  }
  return host.fail({ class: "permanent", code: "notification_refused", message: "Pushover refused the message (" + status + ")" + more(answer, response, status === 429) });
}

export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "pushover delivers notification.send only" });
  }
  const token = secret("token", "PUSHOVER_TOKEN", "an application token");
  const user = secret("user", "PUSHOVER_USER", "a user key");
  const response = host.http({ method: "POST", url: API,
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ token, user, title: input.title, message: input.message }) });
  if (response.status === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Pushover did not answer: " + response.error });
  }
  const answer = parse(response);
  // 5xx, and a gateway's page, are "temporary problems" in Pushover's words; a 429 is a 4xx and falls to the refusal below.
  if (response.status >= 500) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Pushover cannot take messages for now (" + response.status + ")" + more(answer, response, true) });
  }
  if (response.status < 200 || response.status >= 300) {
    throw refusal(response, answer);
  }
  // A 200 whose status is 1 is received and queued, and its request token is the receipt. A status of another number is
  // "your input was invalid" even under a 200. Any other 2xx body (a proxy's or a gateway's page) is not Pushover's answer,
  // and nothing may have been queued, so it is unreachable and tried once more, as Slack's and Telegram's are.
  if (answer && answer.status === 1 && typeof answer.request === "string" && answer.request.length > 0) {
    return { result: { receipt: answer.request.slice(0, 256) } };
  }
  if (answer && typeof answer.status === "number" && answer.status !== 1) {
    throw refusal(response, answer);
  }
  throw host.fail({ class: "transient", code: "notification_unreachable", message: "Pushover's answer was not the JSON it documents" });
}
