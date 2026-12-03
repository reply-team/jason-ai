// `feedback.send`: one item of a person's feedback on Jason, sent to the team that makes it as a request Reply makes under
// the account's own user, which Reply answers by email.
//
// No work command of reply-cli sends it, so it goes by the CLI's raw call, which `cli.js` builds. The item goes exactly as
// the runtime composed it, its kind, its title and its description, on stdin: nothing is added, nothing is left out, and
// none of it is logged or returned. One invocation makes at most one request, and a request whose end is unknown is
// answered as such, never made again here.
import { sendFeedback } from "./cli.js";
import { fail } from "./errors.js";

const OPERATION = "feedback.send";

// Where Reply says a request stands, in the contract's words. A word of Reply's not among these is `unknown`.
const STATUSES = { new: "new", inProgress: "in_progress", needsResponse: "needs_response", done: "done" };

// The longest identifier of a request the contract takes. The id and the moment are handed on as Reply gave them: the
// id's prefix is the key of wherever Reply keeps the requests, and the moment has any number of digits of a second, or
// none; the runtime holds both to the contract's schema.
const LONGEST_ID = 128;

export function feedbackSend(input, context) {
  const made = sendFeedback(context, {
    operation: OPERATION,
    item: { kind: input.kind, title: input.title, description: input.description },
    key: input.idempotency_key,
  });

  const request = made !== null && typeof made === "object" && !Array.isArray(made) ? made : {};
  if (typeof request.id !== "string" || request.id.length === 0 || request.id.length > LONGEST_ID || typeof request.createdAt !== "string") {
    fail(OPERATION, { call: "api", row: "answer_not_read" }, undefined);
  }

  return {
    result: {
      id: request.id,
      status: Object.prototype.hasOwnProperty.call(STATUSES, request.status) ? STATUSES[request.status] : "unknown",
      created_at: request.createdAt,
    },
  };
}
