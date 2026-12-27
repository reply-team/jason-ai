// Reading a letter somebody else wrote. Its text is theirs, so everything here is bounded, and nothing in it throws: a part that
// cannot be read is read as nothing, and what is over a bound is left out.
//
// The plugin host hands a program's output over as UTF-8 text, so a letter arrives as text: its headers, and its base64 or
// quoted-printable parts, whole; bytes sent as they are, in another charset than UTF-8, already lost.

import { canonical } from "./mail.js";
import * as mark from "./mark.js";

const HEADERS = 65536;
const FIELDS = 200;
const VALUE = 32768;
const DEPTH = 8;
const PARTS = 50;
const TEXT_BYTES = 65536;

// 0x80 to 0xFF of the single-byte charsets letters in Latin and Cyrillic still come in; a byte with no character is U+FFFD.
const WINDOWS_1252 = "\u20ac\ufffd\u201a\u0192\u201e\u2026\u2020\u2021\u02c6\u2030\u0160\u2039\u0152\ufffd\u017d\ufffd\ufffd\u2018\u2019\u201c\u201d\u2022\u2013\u2014\u02dc\u2122\u0161\u203a\u0153\ufffd\u017e\u0178";
const WINDOWS_1251 = "\u0402\u0403\u201a\u0453\u201e\u2026\u2020\u2021\u20ac\u2030\u0409\u2039\u040a\u040c\u040b\u040f\u0452\u2018\u2019\u201c\u201d\u2022\u2013\u2014\ufffd\u2122\u0459\u203a\u045a\u045c\u045b\u045f"
  + "\u00a0\u040e\u045e\u0408\u00a4\u0490\u00a6\u00a7\u0401\u00a9\u0404\u00ab\u00ac\u00ad\u00ae\u0407\u00b0\u00b1\u0406\u0456\u0491\u00b5\u00b6\u00b7\u0451\u2116\u0454\u00bb\u0458\u0405\u0455\u0457";
const KOI8_U = "\u2500\u2502\u250c\u2510\u2514\u2518\u251c\u2524\u252c\u2534\u253c\u2580\u2584\u2588\u258c\u2590\u2591\u2592\u2593\u2320\u25a0\u2219\u221a\u2248\u2264\u2265\u00a0\u2321\u00b0\u00b2\u00b7\u00f7"
  + "\u2550\u2551\u2552\u0451\u0454\u2554\u0456\u0457\u2557\u2558\u2559\u255a\u255b\u0491\u255d\u255e\u255f\u2560\u2561\u0401\u0404\u2563\u0406\u0407\u2566\u2567\u2568\u2569\u256a\u0490\u256c\u00a9"
  + "\u044e\u0430\u0431\u0446\u0434\u0435\u0444\u0433\u0445\u0438\u0439\u043a\u043b\u043c\u043d\u043e\u043f\u044f\u0440\u0441\u0442\u0443\u0436\u0432\u044c\u044b\u0437\u0448\u044d\u0449\u0447\u044a"
  + "\u042e\u0410\u0411\u0426\u0414\u0415\u0424\u0413\u0425\u0418\u0419\u041a\u041b\u041c\u041d\u041e\u041f\u042f\u0420\u0421\u0422\u0423\u0416\u0412\u042c\u042b\u0417\u0428\u042d\u0429\u0427\u042a";

// The fields of a block of headers: a list of [name in lower case, value], folded lines joined, in their order. Lines past the
// bounds, and lines that are no header, are left out; a value longer than its bound keeps its start and its end, where the first
// and the nearest letters of a thread stand.
export function fields(block) {
  const end = block.search(/\r?\n\r?\n/);
  const text = block.slice(0, Math.min(end < 0 ? block.length : end, HEADERS)).replace(/\r?\n(?=[ \t])/g, "");
  const found = [];
  for (const line of text.split(/\r?\n/)) {
    const colon = line.indexOf(":");
    if (colon > 0 && colon <= 76 && /^[!-9;-~]+[ \t]*$/.test(line.slice(0, colon))) {
      const value = line.slice(colon + 1).trim();
      found.push([line.slice(0, colon).trim().toLowerCase(),
        value.length <= VALUE ? value : value.slice(0, VALUE / 2) + " " + value.slice(value.length - VALUE / 2)]);
      if (found.length === FIELDS) {
        break;
      }
    }
  }
  return found;
}

// The first field of this name, or null; and all of them, one after another.
export function first(all, name) {
  const found = all.find(([each]) => each === name);
  return found === undefined ? null : found[1];
}

function every(all, name) {
  return all.filter(([each]) => each === name).map(([, value]) => value).join(" ");
}

// The one address of a From:, in lower case, or null.
export function address(value) {
  return value === null ? null : one(bare(value));
}

// The addresses of a To: or a Cc:, at most so many, each once; a name with no address beside it is passed over.
export function addresses(value, most) {
  const found = [];
  for (const each of value === null ? [] : bare(value).split(/[,;]/)) {
    const read = one(each);
    if (read !== null && !found.includes(read)) {
      found.push(read);
      if (found.length === most) {
        break;
      }
    }
  }
  return found;
}

// What stands outside quotes and comments, to a bound.
function bare(value) {
  let outside = "";
  let depth = 0;
  let inQuotes = false;
  for (let at = 0; at < Math.min(value.length, 4096); at += 1) {
    const c = value.charAt(at);
    if ((inQuotes || depth > 0) && c === "\\") {
      at += 1;
    } else if (depth === 0 && c === '"') {
      inQuotes = !inQuotes;
    } else if (!inQuotes && c === "(") {
      depth += 1;
    } else if (!inQuotes && c === ")" && depth > 0) {
      depth -= 1;
    } else if (!inQuotes && depth === 0) {
      outside += c;
    }
  }
  return outside;
}

// The address in the last <...>, or the whole; lower case, or null where it is none.
function one(text) {
  const open = text.lastIndexOf("<");
  const close = text.indexOf(">", open + 1);
  const inside = (open >= 0 && close > open ? text.slice(open + 1, close) : text).trim().toLowerCase();
  return /^[^\s@<>,;:]{1,64}@[^\s@<>,;:]{1,255}$/.test(inside) ? inside : null;
}

// Whether these fields are of a mail server's notice that a letter could not be delivered.
export function notice(all) {
  return first(all, "x-failed-recipients") !== null || /^(mailer-daemon|postmaster)@/.test(address(first(all, "from")) || "");
}

// Whether a letter answers one this mailbox sent through this plugin, by its headers alone: { mark, sure, from }, or null. It does for sure
// where it says it answers one, whoever wrote it. Where one only stands above it, as above a colleague's answer to a letter the owner
// passed on, it does if it comes from the address that one went to, which the caller has to look up. A letter the mailbox itself sent is
// no answer, nor is a mail server's notice that one could not be delivered. An automatic answer is one: whether a person wrote it is
// judged by whoever reads it.
export function answers(block, mailbox) {
  const all = fields(block);
  const from = address(first(all, "from"));
  if (notice(all) || (from !== null && canonical(from) === canonical(mailbox))) {
    return null;
  }
  const answered = mark.lastIn(every(all, "in-reply-to"), mailbox);
  if (answered !== null) {
    return { mark: answered, sure: true, from };
  }
  const above = from === null ? null : mark.lastIn(every(all, "references"), mailbox);
  return above === null ? null : { mark: above, sure: false, from };
}

// Encoded words in a header's value as a reader shows them; one that cannot be read stays as it stands.
export function words(value) {
  return value.slice(0, 8192)
    .replace(/(=\?[^?\s]{1,64}\?[BbQq]\?[^?\s]*\?=)\s+(?==\?[^?\s]{1,64}\?[BbQq]\?[^?\s]*\?=)/g, "$1")
    .replace(/=\?([^?*\s]{1,64})(?:\*[^?\s]*)?\?([BbQq])\?([^?\s]*)\?=/g, (whole, charset, how, text) => {
      const decode = decoder(charset);
      if (decode === null) {
        return whole;
      }
      return decode(/b/i.test(how) ? fromBase64(text, VALUE) : fromQuoted(text.replace(/_/g, " "), VALUE));
    });
}

// The text of a letter, { text, html }: its first plain part, or where it has none its first HTML one, or null for a letter with no
// text. Attachments are passed over.
export function text(source) {
  const seen = { parts: 0, plain: null, html: null };
  walk(source, 0, seen);
  if (seen.plain !== null) {
    return { text: seen.plain, html: false };
  }
  return seen.html === null ? null : { text: seen.html, html: true };
}

function walk(source, depth, seen) {
  seen.parts += 1;
  if (seen.parts > PARTS || depth > DEPTH || seen.plain !== null) {
    return;
  }
  const all = fields(source.startsWith("\n") || source.startsWith("\r\n") ? "" : source.slice(0, HEADERS));
  const blank = /^\r?\n/.test(source) ? { index: 0, 0: /^\r?\n/.exec(source)[0] } : /\r?\n\r?\n/.exec(source);
  const body = blank === null ? "" : source.slice(blank.index + blank[0].length);
  const type = first(all, "content-type") || "text/plain";
  const kind = type.split(";")[0].trim().toLowerCase();
  if (kind.startsWith("multipart/")) {
    const boundary = parameter(type, "boundary");
    if (boundary !== null) {
      pieces(body, boundary, (piece) => walk(piece, depth + 1, seen));
    }
    return;
  }
  if ((kind !== "text/plain" && kind !== "text/html") || /^\s*attachment\b/i.test(first(all, "content-disposition") || "")) {
    return;
  }
  const slot = kind === "text/plain" ? "plain" : "html";
  if (seen[slot] === null) {
    seen[slot] = content(body, (first(all, "content-transfer-encoding") || "").trim().toLowerCase(), parameter(type, "charset") || "us-ascii");
  }
}

// The value of one parameter of a header such as Content-Type, or null.
function parameter(value, name) {
  const found = new RegExp(";\\s*" + name + "\\s*=\\s*(?:\"([^\"]{1,200})\"|([^\\s;\"]{1,200}))", "i").exec(value.slice(0, 4096));
  return found === null ? null : found[1] === undefined ? found[2] : found[1];
}

// Each part between the lines that are the boundary, to the closing one or to the end of what was read.
function pieces(body, boundary, take) {
  const line = "--" + boundary;
  let at = delimiter(body, line, 0);
  for (let count = 0; at >= 0 && count < PARTS; count += 1) {
    const from = body.indexOf("\n", at) + 1;
    if (from === 0 || body.startsWith("--", at + line.length)) {
      return;
    }
    at = delimiter(body, line, from);
    take(at < 0 ? body.slice(from) : body.slice(from, at).replace(/\r?\n$/, ""));
  }
}

// Where the next line begins that is this boundary alone, closing or not, or -1. A boundary may begin with another one's text.
function delimiter(body, line, from) {
  let at = from;
  while (at >= 0) {
    if (!body.startsWith(line, at)) {
      at = body.indexOf("\n" + line, at) + 1;
      if (at === 0) {
        return -1;
      }
    }
    if (/^(--)?[ \t]*(\r?\n|$)/.test(body.substr(at + line.length, 80))) {
      return at;
    }
    at += 1;
  }
  return -1;
}

function content(body, encoding, charset) {
  if (encoding !== "base64" && encoding !== "quoted-printable") {
    return body.slice(0, TEXT_BYTES);
  }
  const bytes = encoding === "base64" ? fromBase64(body, TEXT_BYTES) : fromQuoted(body, TEXT_BYTES);
  return (decoder(charset) || ascii)(bytes);
}

const VALUES = new Map(Array.from({ length: 64 }, (_, at) =>
  ["ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/".charCodeAt(at), at]));

// Bytes of base64, at most so many; what is no base64 is passed over, and the first "=" ends it.
function fromBase64(value, most) {
  const bytes = [];
  let held = 0;
  let bits = 0;
  for (let at = 0; at < value.length && bytes.length < most; at += 1) {
    const code = value.charCodeAt(at);
    if (code === 61) {
      break;
    }
    const six = VALUES.get(code);
    if (six !== undefined) {
      held = ((held << 6) | six) & 0xffff;
      bits += 6;
      if (bits >= 8) {
        bits -= 8;
        bytes.push((held >> bits) & 255);
      }
    }
  }
  return bytes;
}

// Bytes of quoted-printable, at most so many. A "=" that begins no escape stays, and a character that is no byte is "?".
function fromQuoted(value, most) {
  const bytes = [];
  for (let at = 0; at < value.length && bytes.length < most; at += 1) {
    const code = value.charCodeAt(at);
    if (code === 61) {
      const rest = value.substr(at + 1, 2);
      if (/^[0-9A-Fa-f]{2}$/.test(rest)) {
        bytes.push(parseInt(rest, 16));
        at += 2;
        continue;
      }
      if (rest.startsWith("\n") || rest === "\r\n") {
        at += rest === "\r\n" ? 2 : 1;
        continue;
      }
    }
    bytes.push(code < 128 ? code : 63);
  }
  return bytes;
}

// How bytes of this charset are read, or null for one this package does not know.
function decoder(charset) {
  switch (charset.trim().toLowerCase()) {
    case "utf-8":
    case "utf8":
      return utf8;
    case "us-ascii":
    case "ascii":
    case "iso-8859-1":
    case "latin1":
    case "windows-1252":
    case "cp1252":
      return (bytes) => single(bytes, WINDOWS_1252, (byte) => byte);
    case "windows-1251":
    case "cp1251":
      return (bytes) => single(bytes, WINDOWS_1251, (byte) => byte + 0x350);
    case "koi8-r":
    case "koi8-u":
      return (bytes) => single(bytes, KOI8_U, () => 0xfffd);
    default:
      return null;
  }
}

function ascii(bytes) {
  return joined(bytes.map((byte) => (byte < 128 ? byte : 0xfffd)));
}

// `table` holds the characters from 0x80 on, and `above` gives the code of a byte past the table's end.
function single(bytes, table, above) {
  return joined(bytes.map((byte) => (byte < 128 ? byte : byte - 128 < table.length ? table.charCodeAt(byte - 128) : above(byte))));
}

function utf8(bytes) {
  const points = [];
  for (let at = 0; at < bytes.length;) {
    const lead = bytes[at];
    const more = lead < 0x80 ? 0 : lead >= 0xc2 && lead < 0xe0 ? 1 : lead >= 0xe0 && lead < 0xf0 ? 2 : lead >= 0xf0 && lead < 0xf5 ? 3 : -1;
    let point = more < 0 ? 0xfffd : more === 0 ? lead : lead & (0x3f >> more);
    let taken = 0;
    while (taken < more && at + 1 + taken < bytes.length && (bytes[at + 1 + taken] & 0xc0) === 0x80) {
      point = (point << 6) | (bytes[at + 1 + taken] & 0x3f);
      taken += 1;
    }
    const bad = taken < more || (more === 2 && (point < 0x800 || (point >= 0xd800 && point < 0xe000))) || (more === 3 && (point < 0x10000 || point > 0x10ffff));
    points.push(more > 0 && bad ? 0xfffd : point);
    at += 1 + taken;
  }
  return joined(points);
}

function joined(points) {
  const parts = [];
  for (let at = 0; at < points.length; at += 1024) {
    parts.push(String.fromCodePoint(...points.slice(at, at + 1024)));
  }
  return parts.join("");
}
