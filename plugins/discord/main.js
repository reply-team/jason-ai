// The Discord plugin: Jason's pointer - the counts the runtime composes, and where to look - posted to one channel by an
// incoming webhook, with Execute Webhook. The webhook's token travels in the path of the request, which is Discord's
// design; the plugin host masks it in every line it writes.
const BASE = "https://discord.com/api/v10/webhooks/";

// A webhook's id, a snowflake: digits alone, seventeen to twenty of them. Too long for a JavaScript number to hold exactly,
// so it is only ever text.
const ID = /^[0-9]{17,20}$/;

// A webhook token as Discord makes it: letters, digits, '-' and '_'. At least eight, since the host masks no shorter value,
// so a token in the path is never written as it is. A whole URL pasted where the token belongs is refused here.
const TOKEN = /^[A-Za-z0-9_-]{8,200}$/;

// What Discord's reference asks every HTTP client to send: DiscordBot ($url, $versionNumber). The version is this package's,
// the one plugin.yaml names; a bump of one is a bump of the other. Without it Discord's edge may answer a 403, which would
// read as a token that does not work.
const USER_AGENT = "DiscordBot (https://github.com/reply-team/jason-ai, 1.1.0)";

// Discord's own words for a refusal, from the error body it documents (a message and a code), never more than a line;
// a 429 adds the seconds its retry_after says to wait.
function describe(response) {
  let answer;
  try { answer = JSON.parse(response.body); } catch (e) { return ""; }
  if (answer === null || typeof answer !== "object") {
    return "";
  }
  let said = typeof answer.message === "string" && answer.message.length > 0 ? ": " + answer.message.slice(0, 200).replace(/\.$/, "") : "";
  if (said && Number.isInteger(answer.code) && answer.code > 0) {
    said += " (" + answer.code + ")";
  }
  if (said && typeof answer.retry_after === "number" && isFinite(answer.retry_after) && answer.retry_after >= 0) {
    said += "; retry after " + answer.retry_after + " s";
  }
  return said;
}

// Where a setting that says nothing is set, in words a failure's message may carry. The line that records the failure
// reaches every subscriber of its kind, so the message names no value of the binding and no key built from one: for a
// named destination it names the setting the manifest declares, and jason plugin list names the key with the name in place.
function unset(entry, variable, named) {
  return named
    ? "the " + entry + " setting of the destination this channel is named with is missing, and jason plugin list names it"
    : "set it under Plugins:Config:discord:" + entry + " or in " + variable;
}

export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "discord delivers notification.send only" });
  }
  const binding = context.binding || {};
  // The webhook's id and token are two values of Plugins:Config:discord, never of the binding: a settings file is read as
  // text and a number-shaped string of it is read back as a number, which an id, digits alone, always is. The binding may
  // name a destination, and the destination's own pair is read under its name: <name>_webhook_id and <name>_token. With no
  // name the pair is webhook_id and token, and where those say nothing, the granted variables.
  const named = typeof binding.destination === "string";
  const prefix = named ? binding.destination + "_" : "";
  const idKey = prefix + "webhook_id";
  const tokenKey = prefix + "token";
  const webhookId = host.config(idKey) || (named ? null : host.env("DISCORD_WEBHOOK_ID"));
  const token = host.config(tokenKey) || (named ? null : host.env("DISCORD_WEBHOOK_TOKEN"));
  if (!webhookId) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "no webhook id: " + unset("webhook_id", "DISCORD_WEBHOOK_ID", named) });
  }
  if (!ID.test(webhookId)) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "the webhook id is not one: it is the digits between /webhooks/ and the token in the webhook's URL, 17 to 20 of them" });
  }
  if (!token) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "no webhook token: " + unset("token", "DISCORD_WEBHOOK_TOKEN", named) });
  }
  if (!TOKEN.test(token)) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "the webhook token is not one: it is the last part of the webhook's URL alone, after the id and its slash, of letters, digits, - and _" });
  }
  // wait=true asks Discord to confirm the message and return it, so the receipt is its id. No mention is parsed from the
  // text, so nothing in a pointer can ever notify a member of the channel by name or role.
  const response = host.http({ method: "POST", url: BASE + webhookId + "/" + token + "?wait=true",
    headers: { "Content-Type": "application/json", "User-Agent": USER_AGENT },
    body: JSON.stringify({ content: input.message, allowed_mentions: { parse: [] } }) });
  if (response.status === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Discord did not answer: " + response.error });
  }
  if (response.status === 401 || response.status === 403 || response.status === 404) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "Discord did not accept the webhook (" + response.status + ")" + describe(response) });
  }
  if (response.status === 429 || response.status >= 500) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Discord cannot take messages for now (" + response.status + ")" + describe(response) });
  }
  if (response.status < 200 || response.status >= 300) {
    throw host.fail({ class: "permanent", code: "notification_refused", message: "Discord refused the message (" + response.status + ")" + describe(response) });
  }
  // 204 is what Execute Webhook answers without wait=true, so it is a delivery with no receipt. With wait=true a 200 carries
  // the created message, whose id is the receipt; a 2xx with any other body (a proxy's or a gateway's page) is not Discord's
  // answer, and nothing may have reached the channel, so it is unreachable and tried once more, as Slack's and Telegram's are.
  if (response.status === 204) {
    return { result: {} };
  }
  let id;
  try { id = JSON.parse(response.body).id; } catch (e) { id = undefined; }
  if (typeof id !== "string" || id.length === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "Discord's answer was not the message it documents" });
  }
  return { result: { receipt: id.slice(0, 256) } };
}
