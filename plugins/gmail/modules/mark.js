// The Message-ID of a letter this plugin sends, and the reading of one: <wi_*.cmp_*.cnt_*.mailbox@domain>. It holds Jason's own
// identifiers of the work item, the campaign and the contact, and a short digest of the mailbox's address, which tells a letter of
// this mailbox from one that somebody else's Jason sent from the same domain.

import { canonical } from "./mail.js";

const ULID = "[0-9A-HJKMNP-TV-Z]{26}";
const FORM = "<(wi_" + ULID + ")\\.(cmp_" + ULID + ")\\.(cnt_" + ULID + ")\\.([0-9a-f]{8})@([A-Za-z0-9.-]{1,160})>";
const WHOLE = new RegExp("^" + FORM + "$");

// FNV-1a over the address, however it is spelled. It keeps mailboxes apart and hides nothing: whoever receives the letter has the address
// too.
function digest(address) {
  const text = canonical(address);
  let hash = 0x811c9dc5;
  for (let at = 0; at < text.length; at += 1) {
    hash = Math.imul(hash ^ text.charCodeAt(at), 0x01000193) >>> 0;
  }
  return hash.toString(16).padStart(8, "0");
}

// How every Message-ID of this mailbox's own ends, but for its ">".
export function tail(address) {
  return digest(address) + "@" + canonical(address).split("@")[1];
}

export function make(workItem, campaign, contact, address) {
  return "<" + workItem + "." + campaign + "." + contact + "." + tail(address) + ">";
}

// What a Message-ID of this mailbox's own names, { id, contact, campaign }, or null for any other.
export function read(id, address) {
  const found = WHOLE.exec(id);
  return found === null || found[4] + "@" + found[5] !== tail(address) ? null : { id, campaign: found[2], contact: found[3] };
}

// Whether a text is Jason's identifier of a contact, or of a campaign: what this plugin gives for either.
export function isContact(text) {
  return new RegExp("^cnt_" + ULID + "$").test(text);
}

export function isCampaign(text) {
  return new RegExp("^cmp_" + ULID + "$").test(text);
}

// The last Message-ID of this mailbox's own in a header's text, or null. The last is the nearest letter above.
export function lastIn(text, address) {
  const all = text.match(new RegExp(FORM, "g")) || [];
  for (let at = all.length - 1; at >= 0; at -= 1) {
    const mark = read(all[at], address);
    if (mark !== null) {
      return mark;
    }
  }
  return null;
}
