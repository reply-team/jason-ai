// `feedback.send`: one item of a person's feedback on Jason, sent to the team that makes it as a request Reply makes under
// the account's own user, which Reply answers by email.
//
// No work command of reply-cli sends it, so it goes by the CLI's raw call, which `cli.js` builds. The item goes exactly as
// the runtime composed it, its kind, its title and its description, on stdin: nothing is added, nothing is left out, and
// none of it is logged or returned. One invocation makes at most one request, and a request whose end is unknown is
// answered as such, never made again here.
//
// The CLI is asked once what its raw call carries (`apiOptions`). The item's key goes as Reply's `Idempotency-Key` where
// it sends a header, so a repeat of the same item answers the first request; without one the item goes as it did before,
// without the key. Files go only where it sends a file: the request is made first, then each file is added to it, in
// order, one call a file, each answered by what became of it, and a request made is answered whatever became of its files.
// An item with files and a CLI that sends none is refused before anything goes, and so is one whose CLI did not answer
// what it sends, which is no sign of an older one.
import { apiOptions, attachFile, sendFeedback } from "./cli.js";
import { fail } from "./errors.js";

const OPERATION = "feedback.send";

// Where Reply says a request stands, in the contract's words. A word of Reply's not among these is `unknown`.
const STATUSES = { new: "new", inProgress: "in_progress", needsResponse: "needs_response", done: "done" };

// The longest identifier of a request the contract takes. The id and the moment are handed on as Reply gave them: the
// id's prefix is the key of wherever Reply keeps the requests, and the moment has any number of digits of a second, or
// none; the runtime holds both to the contract's schema.
const LONGEST_ID = 128;

export function feedbackSend(input, context) {
  const files = Array.isArray(input.files) ? input.files : [];
  const carries = apiOptions(context, OPERATION);
  if (files.length > 0 && !carries.read) {
    fail(OPERATION, { call: "api", row: "help_not_read" }, undefined);
  }

  if (files.length > 0 && !carries.file) {
    fail(OPERATION, { call: "api", row: "files_unsupported" }, undefined);
  }

  const made = sendFeedback(context, {
    operation: OPERATION,
    item: { kind: input.kind, title: input.title, description: input.description },
    key: carries.header ? input.idempotency_key : undefined,
  });

  const request = made !== null && typeof made === "object" && !Array.isArray(made) ? made : {};
  if (typeof request.id !== "string" || request.id.length === 0 || request.id.length > LONGEST_ID || typeof request.createdAt !== "string") {
    fail(OPERATION, { call: "api", row: "answer_not_read" }, undefined);
  }

  const result = {
    id: request.id,
    status: Object.prototype.hasOwnProperty.call(STATUSES, request.status) ? STATUSES[request.status] : "unknown",
    created_at: request.createdAt,
  };
  if (files.length > 0) {
    result.files = files.map(file => ({ path: file.path, outcome: attachFile(context, request.id, file.path) }));
  }

  return { result: result };
}
