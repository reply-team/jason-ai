// Reading the mailbox: every IMAP command this package gives and every reading of what curl prints for one is here, and nowhere
// else. Nothing here changes the mailbox: letters are fetched with PEEK, which leaves them unread.
//
// Every run of curl is a sign-in, and Gmail counts those, so what can be asked together is. `open` answers an object of the
// functions below over one mailbox, each of them one run but for `letters`; `left` says how many seconds the invocation still has,
// and a failure is handed to `raise`, which throws.

import * as curl from "./curl.js";
import * as feed from "./feed.js";

const SECONDS = 25;
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const DAY = 86400000;

// How much of one letter is read: its text stands at its start, before what is attached to it.
const LETTER = 262144;

// How much of one letter's head is read: a head is a few hundred bytes as a rule, and whoever writes a letter can make it half a
// megabyte, which must not end the read of the others. Two hundred heads of this size fit in what a plugin may read at once, 4 MiB.
const HEAD = 16384;
export const HEADS = 200;

// How much of several letters is read in one run, inside the same 4 MiB.
const TOGETHER = 3145728;

export function open(account, left, raise) {
  let folders = null;
  let signedIn = false;

  function ask(...commands) {
    const answer = curl.read(account, Math.max(Math.min(SECONDS, left() - 8), 1), commands);
    if (answer.trouble) {
      // curl says a folder it cannot open as it says a refused sign-in, and this mailbox has taken one already.
      raise(answer.trouble === "password_refused" && signedIn ? { ...answer, trouble: "unavailable" } : answer);
    }
    signedIn = true;
    return answer.texts;
  }

  // The folder for one use, "all" or "sent", or null where IMAP does not show it. Its name is in the account's language, so it is
  // found by what LIST says it is for (https://developers.google.com/workspace/gmail/imap/imap-extensions).
  function folder(use) {
    if (folders === null) {
      folders = {};
      for (const line of ask({ folder: "", command: 'LIST "" "*"' })[0].split(/\r?\n/)) {
        const found = /^\* LIST \(([^)]*)\) (?:"[^"]*"|NIL) (?:"((?:[^"\\]|\\.)*)"|([^\s"{]+))$/.exec(line);
        const named = found && /\\(All|Sent)(?= |$)/i.exec(found[1]);
        if (named) {
          folders[named[1].toLowerCase()] = found[2] === undefined ? found[3] : found[2].replace(/\\(.)/g, "$1");
        }
      }
    }
    return folders[use] || null;
  }

  // The UIDs a search found, rising.
  function uids(said) {
    const found = /^\* SEARCH((?: \d+)*)\s*$/m.exec(said);
    if (found === null) {
      raise({ trouble: "unavailable", code: "no search result" });
    }
    return found[1].trim().split(" ").filter((uid) => uid !== "").map(Number).sort((a, b) => a - b);
  }

  // How the folder is numbered now: { validity, next }, the UID the next letter will have.
  function status(where) {
    return { folder: "", command: 'STATUS "' + where.replace(/[\\"]/g, "\\$&") + '" (UIDVALIDITY UIDNEXT)' };
  }

  function numbering(said) {
    const validity = /\bUIDVALIDITY (\d+)/.exec(said);
    const next = /\bUIDNEXT (\d+)/.exec(said);
    if (validity === null || next === null) {
      raise({ trouble: "unavailable", code: "no folder status" });
    }
    return { validity: Number(validity[1]), next: Number(next[1]) };
  }

  function heads(where, range, fields) {
    return {
      folder: where,
      command: "UID FETCH " + range + " (UID FLAGS INTERNALDATE RFC822.SIZE X-GM-THRID BODY.PEEK[HEADER.FIELDS (" + fields + ")]<0." + HEAD + ">)",
      whole: true,
    };
  }

  return {
    folder,

    // The UID of the letter with this Message-ID, or null.
    find(where, id) {
      const found = uids(ask({ folder: where, command: 'UID SEARCH HEADER Message-ID "' + id + '"' })[0]);
      return found.length === 0 ? null : found[0];
    },

    // Where the letters that came since one moment and before another begin and end: { validity, next, uids }. By the day and with a
    // day to spare: IMAP reads no hours, and does not say whose midnight it means.
    span(where, since, until) {
      const [said, found] = ask(status(where), {
        folder: where,
        command: "UID SEARCH SINCE " + day(since - DAY) + (until === null ? "" : " BEFORE " + day(until + 2 * DAY)),
      });
      return { ...numbering(said), uids: uids(found) };
    },

    // The heads of the letters numbered from one UID to another, HEADS numbers at most: { validity, next, heads }.
    range(where, from, to, fields) {
      const [said, found] = ask(status(where), heads(where, from + ":" + to, fields));
      return { ...numbering(said), heads: fetched(found) };
    },

    // The UIDs of one of Gmail's conversations, by its X-GM-THRID.
    conversation(where, thread) {
      return uids(ask({ folder: where, command: "UID SEARCH X-GM-THRID " + thread })[0]);
    },

    // The heads of these letters, HEADS at most, rising by UID: { uid, thread, moment, seen, size, head }, `head` the named fields
    // alone, to a bound. A letter whose answer cannot be read is left out.
    heads(where, some, fields) {
      return some.length === 0 ? [] : fetched(ask(heads(where, some.join(","), fields))[0]);
    },

    // Letters as they stand, each to a bound, in as few runs as their sizes let them: [letter, source] pairs, the source null for a
    // letter that is no longer there. `take` is handed each pair and answers whether it wants the next, so nothing is read in vain.
    letters(where, some, take) {
      for (let at = 0; at < some.length;) {
        const run = [];
        let size = 0;
        while (at + run.length < some.length && (run.length === 0 || size + Math.min(some[at + run.length].size, LETTER) <= TOGETHER)) {
          size += Math.min(some[at + run.length].size, LETTER);
          run.push(some[at + run.length]);
        }
        const said = ask(...run.map(({ uid }) => ({ folder: where, command: "UID FETCH " + uid + " (UID BODY.PEEK[]<0." + LETTER + ">)", whole: true })));
        for (let one = 0; one < run.length; one += 1) {
          if (!take(run[one], source(said[one]))) {
            return;
          }
        }
        at += run.length;
      }
    },
  };
}

// The letter in the answer to a FETCH of one: what stands between the answer's line, which curl prints twice, and its end.
function source(said) {
  const begun = /^(\* \d+ FETCH \([^\r\n]*\{\d+\}\r\n)\1?/m.exec(said);
  const ended = said.search(/\)\r\nA\d+ OK[^\r\n]*\r\n$/);
  return begun === null || ended < begun.index + begun[0].length ? null : said.slice(begun.index + begun[0].length, ended);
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
    const size = /\bRFC822\.SIZE (\d+)/.exec(facts);
    const came = /\bINTERNALDATE "([^"]*)"/.exec(facts);
    const moment = came === null ? null : feed.moment(came[1]);
    if (uid !== null && thread !== null && moment !== null) {
      read.push({
        uid: Number(uid[1]),
        thread: thread[1],
        moment,
        seen: /\bFLAGS \([^)]*\\Seen\b/i.test(facts),
        size: size === null ? LETTER : Number(size[1]),
        head: whole ? block.slice(0, blank) : block,
      });
    }
    begins.lastIndex = from + block.length;
  }
  return read.sort((a, b) => a.uid - b.uid);
}
