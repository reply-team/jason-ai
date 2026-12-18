// One place for the vendor's HTTP API: the credential, the base address, and how its answers become failure classes.
// The codes are the ones sender.list declares; an operation you add declares its own in its contract.
export function call(method, path, body, context) {
  const key = host.env("MYPROVIDER_API_KEY");
  if (!key) {
    throw host.fail({ class: "permanent", code: "unauthorized", message: "MYPROVIDER_API_KEY is not set or not granted" });
  }
  const workspace = (context.binding || {}).workspace;
  const headers = { Authorization: "Bearer " + key, "Content-Type": "application/json" };
  if (workspace) {
    headers["X-Workspace"] = workspace;
  }
  const response = host.http({ method, url: "https://api.example.com/v1" + path, headers, body: body ? JSON.stringify(body) : undefined });
  if (response.status === 0) {
    // No answer arrived. A read changes nothing, so the next attempt simply asks again.
    throw host.fail({ class: "ambiguous", code: "provider_answer_lost", message: "the provider did not answer" });
  }
  if (response.status === 429) {
    throw host.fail({ class: "transient", code: "rate_limited", message: "the provider refused the read for now (429)" });
  }
  if (response.status >= 500) {
    throw host.fail({ class: "transient", code: "provider_unavailable", message: "the provider cannot answer for now (" + response.status + ")" });
  }
  if (response.status === 401 || response.status === 403) {
    throw host.fail({ class: "permanent", code: "unauthorized", message: "the provider refused the credential (" + response.status + ")" });
  }
  if (response.status < 200 || response.status >= 300) {
    throw host.fail({ class: "permanent", code: "provider_call_failed", message: "the provider refused the request (" + response.status + ")" });
  }
  return JSON.parse(response.body);
}
