// A notification plugin: Jason's pointer - the counts the runtime composes, and where to look - sent to one channel.
// The codes are the ones the delivery contract declares (docs/contracts/notifications/notification.send.md).
export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "this plugin delivers notification.send only" });
  }
  const binding = context.binding || {};
  const headers = { "Content-Type": "application/json" };
  const token = host.env("MYCHANNEL_TOKEN");
  if (token) {
    headers.Authorization = "Bearer " + token;
  }

  const response = host.http({
    method: "POST",
    url: "https://api.example.com/messages",
    headers,
    body: JSON.stringify({ channel: binding.channel, title: input.title, text: input.message }),
  });

  if (response.status === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "the server did not answer: " + response.error });
  }
  if (response.status === 401 || response.status === 403) {
    throw host.fail({ class: "permanent", code: "notification_unauthorized", message: "the server refused the credential (" + response.status + ")" });
  }
  if (response.status === 429 || response.status >= 500) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "the server cannot take messages for now (" + response.status + ")" });
  }
  if (response.status < 200 || response.status >= 300) {
    throw host.fail({ class: "permanent", code: "notification_refused", message: "the server refused the message (" + response.status + ")" });
  }
  return { result: {} };
}
