// A letter's own format (RFC 5322, RFC 2047): its headers and its text, all of it ASCII by the time curl is given it.

const BASE64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
const DAYS = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

// The characters of a text, by index: the plugin host's engine iterates a string by what a reader sees as one character, so
// `for of` hands over a CR LF, or a letter with its accent, as one.
function characters(text) {
  const all = [];
  for (let at = 0; at < text.length; at += all[all.length - 1].length) {
    all.push(String.fromCodePoint(text.codePointAt(at)));
  }
  return all;
}

function utf8(text) {
  const bytes = [];
  for (const character of characters(text)) {
    let point = character.codePointAt(0);
    if (point >= 0xd800 && point <= 0xdfff) {
      point = 0xfffd;
    }
    if (point < 0x80) {
      bytes.push(point);
    } else if (point < 0x800) {
      bytes.push(0xc0 | (point >> 6), 0x80 | (point & 63));
    } else if (point < 0x10000) {
      bytes.push(0xe0 | (point >> 12), 0x80 | ((point >> 6) & 63), 0x80 | (point & 63));
    } else {
      bytes.push(0xf0 | (point >> 18), 0x80 | ((point >> 12) & 63), 0x80 | ((point >> 6) & 63), 0x80 | (point & 63));
    }
  }
  return bytes;
}

function base64(bytes) {
  const out = [];
  for (let at = 0; at < bytes.length; at += 3) {
    const [a, b, c] = [bytes[at], bytes[at + 1], bytes[at + 2]];
    out.push(
      BASE64[a >> 2]
      + BASE64[((a & 3) << 4) | ((b || 0) >> 4)]
      + (b === undefined ? "=" : BASE64[((b & 15) << 2) | ((c || 0) >> 6)])
      + (c === undefined ? "=" : BASE64[c & 63]));
  }
  return out;
}

// A letter's text: its line breaks written as mail writes them, then base64 in lines of 76.
export function body(text) {
  const quads = base64(utf8(text.replace(/\r\n|\r|\n/g, "\r\n")));
  const lines = [];
  for (let at = 0; at < quads.length; at += 19) {
    lines.push(quads.slice(at, at + 19).join(""));
  }
  return lines.join("\r\n");
}

// Text in a header as encoded words, each on a line of its own and cut where a character ends.
export function encoded(text) {
  const words = [];
  let word = "";
  let size = 0;
  for (const character of characters(text)) {
    const length = utf8(character).length;
    if (size + length > 42) {
      words.push(word);
      word = "";
      size = 0;
    }
    word += character;
    size += length;
  }
  words.push(word);
  return words.map((each) => "=?UTF-8?B?" + base64(utf8(each)).join("") + "?=").join("\r\n ");
}

// A subject: as it is where it is short plain ASCII that nothing would read as an encoded word, else encoded.
export function subject(text) {
  return /^[\x21-\x7e]([\x20-\x7e]{0,68}[\x21-\x7e])?$/.test(text) && !text.includes("=?") ? text : encoded(text);
}

// The subject of a reply to a letter this package wrote, from that letter's Subject as the mailbox holds it: the same words
// under "Re:", or null where the header is not one this package writes.
export function replySubject(held) {
  const value = held.replace(/\r?\n(?=[ \t])/g, "").replace(/^\s*re:/i, "").trim();
  const words = value.split(/[ \t]+/);
  if (words.every((word) => /^=\?UTF-8\?B\?[A-Za-z0-9+/=]+\?=$/i.test(word))) {
    return "Re: " + words.join("\r\n ");
  }
  return /^[\x20-\x7e]{1,200}$/.test(value) ? "Re: " + value : null;
}

// The named field of a block of headers, its folded lines still in it, or null.
export function field(block, name) {
  const found = new RegExp("^" + name + ":[ \\t]*(.*(?:\\r?\\n[ \\t].*)*)", "im").exec(block);
  return found ? found[1].trim() : null;
}

export function date(moment) {
  const two = (number) => String(number).padStart(2, "0");
  return DAYS[moment.getUTCDay()] + ", " + two(moment.getUTCDate()) + " " + MONTHS[moment.getUTCMonth()] + " " + moment.getUTCFullYear()
    + " " + two(moment.getUTCHours()) + ":" + two(moment.getUTCMinutes()) + ":" + two(moment.getUTCSeconds()) + " +0000";
}

// An address a letter can be sent to or from: plain ASCII, one line, nothing that needs quoting.
export function isAddress(value) {
  return typeof value === "string" && value.length <= 254
    && /^[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+(\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+)*@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$/.test(value);
}

// An address as one spelling: lower case, and at Gmail without the dots and the "+..." that Gmail reads as nothing
// (https://support.google.com/mail/answer/7436150).
export function canonical(address) {
  const at = address.lastIndexOf("@");
  const [local, domain] = [address.slice(0, at).toLowerCase(), address.slice(at + 1).toLowerCase()];
  return domain === "gmail.com" || domain === "googlemail.com" ? local.replace(/\+.*$/, "").replace(/\./g, "") + "@gmail.com" : local + "@" + domain;
}
