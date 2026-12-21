// The ntfy reference plugin: Jason's pointer - the counts the runtime composes, and where to look - published
// to an ntfy topic. It is sent as JSON to the server's root, so the topic travels in the body and the host's log line
// about the call names the root and not the topic.

// The operating system's words for a request that never completed, without the address they name. They end by naming the
// host and the port tried, "(ntfy.example.com:443)", which is the binding's server, and a failure's message names no value
// of the binding, since the line that records it reaches every subscriber of its kind.
function reason(error, server) {
  let text = String(error || "");
  const authority = /^[a-z]+:\/\/(?:[^@/?#]*@)?(\[[^\]]*\]|[^:/?#]*)/i.exec(server);
  const name = authority ? authority[1] : "";
  if (name.length > 0) {
    const escaped = name.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
    text = text.replace(new RegExp("\\s*\\(" + escaped + "(:[0-9]+)?\\)", "gi"), "")
      .replace(new RegExp(escaped + "(:[0-9]+)?", "gi"), "the server");
  }
  return text;
}

export function invoke(operation, input, context) {
  if (operation !== "notification.send") {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "ntfy delivers notification.send only" });
  }
  const binding = context.binding || {};
  const server = binding.server || "https://ntfy.sh";
  const headers = { "Content-Type": "application/json" };
  const token = host.env("NTFY_TOKEN");
  if (token) {
    headers.Authorization = "Bearer " + token;
  }
  const response = host.http({ method: "POST", url: server + "/", headers,
    body: JSON.stringify({ topic: String(binding.topic), title: input.title, message: input.message }) });
  if (response.status === 0) {
    throw host.fail({ class: "transient", code: "notification_unreachable", message: "the server did not answer: " + reason(response.error, server) });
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
  let id;
  try { id = JSON.parse(response.body).id; } catch (e) { id = undefined; }
  return { result: typeof id === "string" && id.length > 0 ? { receipt: id.slice(0, 256) } : {} };
}
