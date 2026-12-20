// A provider: the runtime hands it one canonical operation, its input and the route's binding; it answers with a
// result in the operation's own vocabulary or with a classified failure. Read each operation's contract before you
// write its handler: the vendor's calls below are placeholders, the contract is the rule, and the runtime holds every
// result to its output schema and every failure to the codes the contract declares.
import { call } from "./modules/api.js";

const handlers = {
  // sender.list: one page of the accounts a send can go from (docs/contracts/operations/sender.list.md).
  "sender.list": (input, context) => {
    const args = input.args;
    const page = call("GET", "/senders?limit=" + args.limit + "&offset=" + args.offset + "&owners=" + args.owners, null, context);
    const items = (page.senders || [])
      .filter((sender) => !args.sender_channel || sender.channel === args.sender_channel)
      .map((sender) => ({
        external_id: String(sender.id),
        channel: sender.channel === "linkedin" ? "linkedin" : "email",
        name: sender.name || null,
        address: sender.address || null,
        status: sender.active ? "active" : "inactive",
        owner: sender.own === true ? "own" : sender.own === false ? "teammate" : "unknown",
        vendor: { status: null },
      }));
    const asked = (channel) => (!args.sender_channel || args.sender_channel === channel ? "listed" : "not_asked");
    return {
      result: {
        items,
        has_more: page.has_more === true,
        channels: { email: asked("email"), linkedin: asked("linkedin") },
        vendor: { ordering: "email_then_linkedin" },
      },
    };
  },
};

export function invoke(operation, input, context) {
  const handler = handlers[operation];
  if (!handler) {
    // Unreachable by construction: the runtime invokes only the operations the manifest lists.
    throw host.fail({ class: "validation", code: "unknown_operation", message: operation + " is not implemented by this plugin" });
  }
  return handler(input, context);
}
