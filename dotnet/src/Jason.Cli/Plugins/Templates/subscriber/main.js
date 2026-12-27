// A subscriber: the runtime hands it each journal line of a kind the person granted, after it wrote the line, under the
// line's own kind (docs/contracts/subscriptions/subscription.handle.md). A line is handed at least once, so the receiver
// has to tolerate a repeat. The envelope it was handed goes on unchanged to the next handler of the chain.
export function invoke(operation, input, context) {
  if (!input || !input.line || input.line.kind !== operation) {
    throw host.fail({ class: "validation", code: "unknown_operation", message: "this plugin takes a journal line under the line's own kind" });
  }
  const headers = { "Content-Type": "application/json", "Jason-Line-Id": String(input.line.id) };
  const token = host.env("MYSERVICE_TOKEN");
  if (token) {
    headers.Authorization = "Bearer " + token;
  }

  const response = host.http({ method: "POST", url: "https://api.example.com/events", headers, body: JSON.stringify({ line: input.line }) });

  if (response.status === 0 || response.status === 429 || response.status >= 500) {
    // Only a transient failure is tried again; any other is final for this line, which goes on to the next subscriber.
    throw host.fail({ class: "transient", code: "receiver_unreachable", message: "the receiver cannot take the line for now (" + response.status + ")" });
  }
  if (response.status < 200 || response.status >= 300) {
    throw host.fail({ class: "permanent", code: "receiver_refused", message: "the receiver refused the line (" + response.status + ")" });
  }
  return { result: { envelope: input.envelope } };
}
