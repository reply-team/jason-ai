// The Message-ID of a letter this plugin sends, and the reading of one: <wi_….cmp_….cnt_….mailbox@domain>. It holds Jason's own
// identifiers of the work item, the campaign and the contact, and a short digest of the mailbox's address, which tells a letter of
// this mailbox from one that somebody else's Jason sent from the same domain.

const ULID = "[0-9A-HJKMNP-TV-Z]{26}";
const FORM = "<(wi_" + ULID + ")\\.(cmp_" + ULID + ")\\.(cnt_" + ULID + ")\\.([0-9a-f]{8})@([A-Za-z0-9.-]{1,160})>";
const WHOLE = new RegExp("^" + FORM + "$");

// FNV-1a over the address, which is ASCII and compared without regard to case. It keeps mailboxes apart and hides nothing: whoever
// receives the letter has the address too.
function digest(address) {
  let hash = 0x811c9dc5;
  for (let at = 0; at < address.length; at += 1) {
    hash = Math.imul(hash ^ address.toLowerCase().charCodeAt(at), 0x01000193) >>> 0;
  }
  return hash.toString(16).padStart(8, "0");
}

export function make(workItem, campaign, contact, address) {
  return "<" + workItem + "." + campaign + "." + contact + "." + digest(address) + "@" + address.slice(address.lastIndexOf("@") + 1) + ">";
}

// What a Message-ID of this mailbox's own names, { id, contact, campaign }, or null for any other.
export function read(id, address) {
  const found = WHOLE.exec(id);
  if (found === null || found[4] !== digest(address) || found[5].toLowerCase() !== address.slice(address.lastIndexOf("@") + 1).toLowerCase()) {
    return null;
  }
  return { id, campaign: found[2], contact: found[3] };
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
