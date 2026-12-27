// Reading the mailbox: every IMAP command this package gives and every reading of what curl prints for one is here, and nowhere
// else. Nothing here changes the mailbox: letters are fetched with PEEK, which leaves them unread.
//
// `open` answers an object of the functions below over one mailbox. Each of them hands a failure to `raise`, which throws.

import * as curl from "./curl.js";
import * as feed from "./feed.js";

const SECONDS = 15;
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const DAY = 86400000;

// How much of one letter is read: its text stands at its start, before what is attached to it.
const LETTER = 262144;

// How much of one letter's head is read, and how many are asked for at once: a head is a few hundred bytes as a rule, and
// whoever writes a letter can make it half a megabyte, which must not end the read of the others.
const HEAD = 16384;
const HEADS = 50;

export function open(account, raise) {
  let folders = null;

  function ask(folder, command, whole) {
    const answer = curl.read(account, SECONDS, folder, command, whole);
    if (answer.trouble) {
      raise(answer);
    }
    return answer.text;
  }

  // The folder for one use, "all" or "sent", or null where IMAP does not show it. Its name is in the account's language, so it is
  // found by what LIST says it is for (https://developers.google.com/workspace/gmail/imap/imap-extensions).
  function folder(use) {
    if (folders === null) {
      folders = {};
      for (const line of ask("", 'LIST "" "*"').split(/\r?\n/)) {
        const found = /^\* LIST \(([^)]*)\) (?:"[^"]*"|NIL) (?:"((?:[^"\\]|\\.)*)"|([^\s"{]+))$/.exec(line);
        const named = found && /\\(All|Sent)(?= |$)/i.exec(found[1]);
        if (named) {
          folders[named[1].toLowerCase()] = found[2] === undefined ? found[3] : found[2].replace(/\\(.)/g, "$1");
        }
      }
    }
    return folders[use] || null;
  }

  // The UIDs a search finds, rising.
  function search(where, terms) {
    const found = /^\* SEARCH((?: \d+)*)\s*$/m.exec(ask(where, "UID SEARCH " + terms));
    if (found === null) {
      raise({ trouble: "unavailable", code: "no search result" });
    }
    return found[1].trim().split(" ").filter((uid) => uid !== "").map(Number).sort((a, b) => a - b);
  }

  return {
    folder,

    // How the folder is numbered now: { validity, next }, the UID the next letter will have.
    numbering(where) {
      const said = ask("", 'STATUS "' + where.replace(/[\\"]/g, "\\$&") + '" (UIDVALIDITY UIDNEXT)');
      const validity = /\bUIDVALIDITY (\d+)/.exec(said);
      const next = /\bUIDNEXT (\d+)/.exec(said);
      if (validity === null || next === null) {
        raise({ trouble: "unavailable", code: "no folder status" });
      }
      return { validity: Number(validity[1]), next: Number(next[1]) };
    },

    // The UID of the letter with this Message-ID, or null.
    find(where, id) {
      const found = search(where, 'HEADER Message-ID "' + id + '"');
      return found.length === 0 ? null : found[0];
    },

    // The UIDs above `uid`, of letters that came since and before these moments, by the day and a day to spare: IMAP reads no hours,
    // and does not say whose midnight it means. A range that ends in "*" always holds the last letter, so what is not above is dropped.
    after(where, { uid, since, until }) {
      const found = search(where, "UID " + (uid + 1) + ":*"
        + (since === null ? "" : " SINCE " + day(since - DAY)) + (until === null ? "" : " BEFORE " + day(until + 2 * DAY)));
      return found.filter((each) => each > uid);
    },

    // The UIDs of one of Gmail's conversations, by its X-GM-THRID.
    conversation(where, thread) {
      return search(where, "X-GM-THRID " + thread);
    },

    // The heads of these letters, rising by UID: { uid, thread, moment, seen, head }, `head` the named fields alone, to a bound. A
    // letter whose answer cannot be read is left out.
    heads(where, uids, fields) {
      const read = [];
      for (let at = 0; at < uids.length; at += HEADS) {
        read.push(...fetched(ask(where, "UID FETCH " + uids.slice(at, at + HEADS).join(",")
          + " (UID FLAGS INTERNALDATE X-GM-THRID BODY.PEEK[HEADER.FIELDS (" + fields + ")]<0." + HEAD + ">)", true)));
      }
      return read.sort((a, b) => a.uid - b.uid);
    },

    // One letter as it stands, to a bound, or null where it is no longer there.
    letter(where, uid) {
      const said = ask(where, "UID FETCH " + uid + " (UID BODY.PEEK[]<0." + LETTER + ">)", true);
      const begun = /^(\* \d+ FETCH \([^\r\n]*\{\d+\}\r\n)\1?/m.exec(said);
      const ended = said.search(/\)\r\nA\d+ OK[^\r\n]*\r\n$/);
      return begun === null || ended < begun.index + begun[0].length ? null : said.slice(begun.index + begun[0].length, ended);
    },
  };
}

function day(moment) {
  const date = new Date(Math.max(moment, 0));
  return date.getUTCDate() + "-" + MONTHS[date.getUTCMonth()] + "-" + date.getUTCFullYear();
}

// Each FETCH answer with a block of headers. curl prints an answer's line twice when it is asked for every line, and what the server
// sent by its length once. That length counts bytes and curl's output is text by now, so the block is read to where the next answer,
// or the command's end, begins a line: no line of headers begins so. What the server says of the letter is read before the block, and
// behind it only where the block came whole, to its empty line, so that nothing a letter holds is taken for the server's.
function fetched(said) {
  const read = [];
  const begins = /^\* \d+ FETCH \([^\r\n]*\{\d+\}\r\n/gm;
  const next = /\r\n(?=\* \d+ [A-Z]|A\d+ (?:OK|NO|BAD) )/g;
  for (let begun = begins.exec(said); begun !== null; begun = begins.exec(said)) {
    const line = begun[0];
    const from = begun.index + line.length * (said.startsWith(line, begun.index + line.length) ? 2 : 1);
    next.lastIndex = Math.max(from - 2, 0);
    let end = next.exec(said);
    if (end !== null && end.index < from) {
      end = next.exec(said);
    }
    const block = said.slice(from, end === null ? said.length : end.index);
    const blank = block.startsWith("\r\n") ? 0 : block.indexOf("\r\n\r\n") + 2;
    const whole = block.startsWith("\r\n") || blank > 1;
    const facts = line + (whole ? block.slice(blank + 2) : "");
    const uid = /\bUID (\d+)/.exec(facts);
    const thread = /\bX-GM-THRID (\d+)/.exec(facts);
    const came = /\bINTERNALDATE "([^"]*)"/.exec(facts);
    const moment = came === null ? null : feed.moment(came[1]);
    if (uid !== null && thread !== null && moment !== null) {
      read.push({ uid: Number(uid[1]), thread: thread[1], moment, seen: /\bFLAGS \([^)]*\\Seen\b/i.test(facts), head: whole ? block.slice(0, blank) : block });
    }
    begins.lastIndex = from + block.length;
  }
  return read;
}
