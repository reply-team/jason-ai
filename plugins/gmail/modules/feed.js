// Where a read of the mailbox's events stands. IMAP numbers the letters of a folder upwards (UID) and names the numbering by its
// UIDVALIDITY; when that changes, every number before it means nothing (RFC 3501, 2.3.1.1).
//
// The cursor is "1.<uidvalidity>.<last uid read>", and while a read by date still has pages to go, ".<since>.<until>" in
// milliseconds after it, with 0 for no until: IMAP finds letters by the day, so each page still leaves out the hours before.

const FORM = /^1\.([1-9][0-9]{0,9})\.(0|[1-9][0-9]{0,9})(?:\.([1-9][0-9]{0,14})\.(0|[1-9][0-9]{0,14}))?$/;
const MOST = 4294967295;
const MONTHS = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

// { validity, uid, since, until } of a cursor, the last two null where it holds none; or null for a text this package never wrote.
export function read(cursor) {
  const found = FORM.exec(cursor);
  if (found === null || Number(found[1]) > MOST || Number(found[2]) > MOST) {
    return null;
  }
  return {
    validity: Number(found[1]),
    uid: Number(found[2]),
    since: found[3] === undefined ? null : Number(found[3]),
    until: found[4] === undefined || found[4] === "0" ? null : Number(found[4]),
  };
}

export function write(place) {
  return "1." + place.validity + "." + place.uid + (place.since === null ? "" : "." + place.since + "." + (place.until === null ? 0 : place.until));
}

// The place a read goes on from, held to the folder as it is numbered now: null where the mailbox no longer knows the cursor, which
// is answered events_cursor_unknown, never a read from the top.
export function resume(cursor, validity) {
  const place = read(cursor);
  return place === null || place.validity !== validity ? null : place;
}

// Whether a letter that came at this moment is of the read: not before its since, and before its until.
export function within(place, moment) {
  return (place.since === null || moment >= place.since) && (place.until === null || moment < place.until);
}

// An INTERNALDATE, "27-Dec-2026 10:00:00 +0200", in milliseconds, or null. It is the moment the letter reached the mailbox, by
// Gmail's clock, where a letter's own Date is whatever its sender wrote.
export function moment(text) {
  const found = /^ ?([0-9]{1,2})-([A-Za-z]{3})-([0-9]{4}) ([0-9]{2}):([0-9]{2}):([0-9]{2}) ([+-])([0-9]{2})([0-9]{2})$/.exec(text);
  const month = found === null ? -1 : MONTHS.indexOf(found[2].toLowerCase());
  if (month < 0) {
    return null;
  }
  const [day, hour, minute] = [Number(found[1]), Number(found[4]), Number(found[5])];
  // A leap second's 60 is a moment the events contract refuses.
  const second = Math.min(Number(found[6]), 59);
  const local = Date.UTC(Number(found[3]), month, day, hour, minute, second);
  if (hour > 23 || minute > 59 || Number(found[6]) > 60 || Number(found[9]) > 59 || new Date(local).getUTCDate() !== day) {
    return null;
  }
  return local - (found[7] === "-" ? -1 : 1) * (Number(found[8]) * 60 + Number(found[9])) * 60000;
}
