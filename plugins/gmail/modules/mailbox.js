// Reading the mailbox: every IMAP command this package gives and every reading of what curl prints for one is here, and nowhere else.
//
// Every run of curl is a sign-in, and Gmail counts those, so what can be asked together is. A letter's own words, its headers and its
// text, are asked for by a URL and never by a command of ours: curl hands those over byte for byte, where a command's answer it reads
// line by line, letters and all, and some versions stop after the first. Which letters are asked for is known
// before, from an answer of numbers alone, and nothing marks one as read: the folder is opened read-only first, and where curl opened a
// new connection on the way, and the folder anew by itself, what was unread is marked unread again. And every answer is whole or it is a failure: by curl's exit, and by the server's own word that a command is done.

import * as curl from "./curl.js";
import * as feed from "./feed.js";

const SECONDS = 45;
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const DAY = 86400000;

// How much of one letter's head and of one letter is read. A head is a few hundred bytes as a rule, and whoever writes a letter can make
// it half a megabyte; a letter's text stands at its start, before what is attached to it. A hundred heads fit in what a plugin may
// read at once, 4 MiB, and letters are put together up to three quarters of it.
const HEAD = 16384;
const LETTER = 262144;
const TOGETHER = 3145728;

// How long an answered conversation is watched for a further answer, how many of them, and how many letters say which they are.
const WATCHED = 30 * DAY;
const THREADS = 100;
const NAMED = 300;

// A draft lies among all letters, and only its label says what it is. Labels are words people write, so the server is asked to leave it out.
const SENT = ' X-GM-RAW "-in:drafts"';

// After how many letters of a run the folder is opened read-only again.
const AGAIN = 10;
export const HEADS = 100;

// curl reads no line over 64 kB, and a search answers in one. So many numbers of ten digits always fit.
const WINDOW = 5000;

// `open` answers an object of the functions below over one mailbox. `left` says how many seconds the invocation still has, and a
// failure is handed to `raise`, which throws.
export function open(account, left, raise) {
  let folders = null;

  function run(transfers) {
    return curl.read(account, Math.max(Math.min(SECONDS, left() - 8), 1), transfers);
  }

  function ask(...transfers) {
    const answer = run(transfers);
    if (answer.trouble) {
      raise(answer);
    }
    return answer.texts;
  }

  // The folder for one use, "all" or "sent", or null where IMAP does not show it. Its name is in the account's language, so it is
  // found by what LIST says it is for (https://developers.google.com/workspace/gmail/imap/imap-extensions).
  function folder(use) {
    if (folders === null) {
      folders = {};
      for (const line of ask({ folder: "", command: 'LIST "" "*"' })[0].split(/\r?\n/)) {
        const found = /^\* LIST \(([^)]*)\) (?:"[^"]*"|NIL) (?:"((?:[^"\\]|\\.)*)"|([^\s"{]+))$/.exec(line);
        const purpose = found && /\\(All|Sent)(?= |$)/i.exec(found[1]);
        if (purpose) {
          folders[purpose[1].toLowerCase()] = found[2] === undefined ? found[3] : found[2].replace(/\\(.)/g, "$1");
        }
      }
    }
    return folders[use] || null;
  }

  function named(where) {
    return '"' + where.replace(/[\\"]/g, "\\$&") + '"';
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
  function numbering(said) {
    const validity = /\bUIDVALIDITY (\d+)/.exec(said);
    const next = /\bUIDNEXT (\d+)/.exec(said);
    if (validity === null || next === null) {
      raise({ trouble: "unavailable", code: "no folder status" });
    }
    return { validity: Number(validity[1]), next: Number(next[1]) };
  }

  // Letters by their URLs, behind the commands in `before`, in one run: { before, wanted }, the text of each. curl opens a folder so that
  // reading a letter in it marks it as read, so the run opens it again, read-only, and curl goes on there. Where the connection is lost on
  // the way, or curl gives it up because the server said something unasked, curl opens a new one, and the folder as at first. So the folder is
  // opened read-only again after every few letters, and the letters read in between are marked unread again, but for those that `seen` says
  // were read before.
  function parts(where, before, wanted, seen) {
    const readOnly = { folder: where, command: "EXAMINE " + named(where) };
    const transfers = [readOnly, ...before];
    const places = wanted.map((each, index) => {
      if (index > 0 && index % AGAIN === 0) {
        transfers.push(readOnly);
      }
      return transfers.push({ folder: where, ...each }) - 1;
    });
    const answer = run(transfers);
    const said = { before: answer.texts.slice(1, 1 + before.length), wanted: places.map((place) => answer.texts[place]) };

    // Every transfer that was begun, the one that failed among them: it may have reached its letter.
    const marked = [];
    let safe = false;
    answer.opened.forEach((count, at) => {
      const { command, uid } = transfers[at];
      safe = command === readOnly.command || (safe && count === 0);
      if (uid !== undefined && !safe && !seen(said.before, uid)) {
        marked.push(uid);
      }
    });
    if (marked.length > 0) {
      const back = run([{ folder: where, command: "UID STORE " + marked.join(",") + " -FLAGS.SILENT (\\Seen)" }]);
      if (back.trouble) {
        host.log("warn", "letters that were unread may stay marked as read", { letters: marked.length });
      }
    }
    if (answer.trouble) {
      raise(answer);
    }
    return said;
  }

  // A letter names what it answers in In-Reply-To, the one header of the three in which Gmail finds a part of a value. In Message-ID it finds
  // a whole one, and in References nothing.
  const answering = (part) => 'HEADER In-Reply-To "' + part + '"';
  const either = (keys) => keys.slice(0, -1).map((key) => "OR " + key + " ").join("") + keys[keys.length - 1];
  const inThread = (thread) => "X-GM-THRID " + thread;

  // What the server says of these letters, by their UIDs: numbers and marks alone.
  function facts(where, some) {
    return some.length === 0 ? new Map() : letters(ask({ folder: where, command: factsOf(some) })[0]);
  }

  // The conversations of these letters, the one with the newest of them first.
  function threads(where, some) {
    const found = facts(where, some.slice(-NAMED));
    return [...new Set([...found.values()].sort((a, b) => b.uid - a.uid).map((each) => each.thread))].slice(0, THREADS);
  }

  return {
    folder,

    // The UID of the letter with this Message-ID, or null.
    find(where, id) {
      const found = uids(ask({ folder: where, command: 'UID SEARCH HEADER Message-ID "' + id + '"' })[0]);
      return found.length === 0 ? null : found[0];
    },

    // The UIDs of the letters with these Message-IDs, of those that are there.
    findAll(where, ids) {
      return ids.length === 0 ? [] : ask(...ids.map((id) => ({ folder: where, command: 'UID SEARCH HEADER Message-ID "' + id + '"' }))).flatMap((said) => uids(said).slice(0, 1));
    },

    // Of each pair, a Message-ID and an address, whether that letter went to that address.
    went(where, pairs) {
      return pairs.length === 0 ? [] : ask(...pairs.map(({ id, to }) => (
        { folder: where, command: 'UID SEARCH HEADER Message-ID "' + id + '" TO "' + to + '"' }))).map((said) => uids(said).length > 0);
    },

    // The letters above a UID that may be answers to letters whose Message-IDs end so: { validity, next, to, uids }, all there are up to the UID
    // `to`. They say so themselves, or they are in a conversation that was answered in the last thirty days, or since the span's beginning
    // where that is earlier. All of it is asked in numbers, so nothing of any other letter is read. A span is searched by the day and with
    // a day to spare: IMAP reads no hours, and does not say whose midnight it means.
    news(where, tail, { uid, since, until }) {
      const status = { folder: "", command: "STATUS " + named(where) + " (UIDVALIDITY UIDNEXT)" };
      const from = Math.min(Date.now() - WATCHED, since === null ? Infinity : since);
      const answered = (range) => ({ folder: where, command: "UID SEARCH " + range + "SINCE " + day(from - DAY) + " " + answering(tail) + SENT });
      let first = run([status, answered("")]);
      if (first.trouble === "too_long") {
        first = run([status, answered("UID " + Math.max(numbering(first.texts[0]).next - WINDOW, 1) + ":* ")]);
      }
      if (first.trouble) {
        raise(first);
      }
      const now = { ...numbering(first.texts[0]), uids: [] };
      now.to = now.next - 1;
      const known = uids(first.texts[1]);
      if (uid >= now.to || known.length === 0) {
        return now;
      }

      const keys = either([answering(tail), ...threads(where, known).map(inThread)]);
      const search = (to) => [{
        folder: where,
        command: "UID SEARCH UID " + (uid + 1) + ":" + to
          + (since === null ? "" : " SINCE " + day(since - DAY)) + (until === null ? "" : " BEFORE " + day(until + 2 * DAY)) + SENT + " " + keys,
      }];
      let found = run(search(now.to));
      if (found.trouble === "too_long") {
        now.to = Math.min(uid + WINDOW, now.to);
        found = run(search(now.to));
      }
      if (found.trouble) {
        raise(found);
      }
      return { ...now, uids: uids(found.texts[0]) };
    },

    // The conversations with a letter that names, as what it answers, a Message-ID with all of these parts, the newest hundred, newest first.
    answered(where, parts, since) {
      const command = "UID SEARCH " + (since === null ? "" : "SINCE " + day(since - DAY) + " ") + parts.map(answering).join(" ") + SENT;
      return threads(where, uids(ask({ folder: where, command })[0]));
    },

    // What the server says of every letter of these conversations, the newest where they are more than it is asked about at once.
    members(where, some) {
      return some.length === 0 ? [] : [...facts(where, uids(ask({ folder: where, command: "UID SEARCH" + SENT + " " + either(some.map(inThread)) })[0]).slice(-NAMED)).values()];
    },

    // The UIDs of one of Gmail's conversations, by its X-GM-THRID, and of the letters in it that answer one whose Message-ID ends so.
    conversation(where, thread, tail) {
      const command = "UID SEARCH " + inThread(thread) + SENT;
      const [all, answers] = ask({ folder: where, command }, { folder: where, command: command + " " + answering(tail) });
      return { all: uids(all), answers: uids(answers) };
    },

    // The heads of these letters, HEADS at most, in their order: { uid, thread, moment, seen, draft, size, head }, `head` the named
    // fields alone, to a bound.
    heads(where, some, fields) {
      if (some.length === 0) {
        return [];
      }
      const said = parts(
        where,
        [{ folder: where, command: factsOf(some) }],
        some.map((uid) => ({ uid, section: "HEADER.FIELDS (" + fields + ")", most: HEAD })),
        ([told], uid) => (letters(told || "").get(uid) || { seen: true }).seen);
      const told = letters(said.before[0]);
      if (!some.every((uid) => told.has(uid))) {
        raise({ trouble: "unavailable", code: "not every letter asked for came" });
      }
      return some.map((uid, at) => ({ ...told.get(uid), head: said.wanted[at] }));
    },

    // Letters as they stand, each to a bound, in as few runs as their sizes let them. `take` is handed each letter and its source, and
    // answers whether it wants the next, so nothing is read in vain.
    letters(where, some, take) {
      for (let at = 0; at < some.length;) {
        const together = [];
        let size = 0;
        while (at + together.length < some.length
          && (together.length === 0 || size + Math.min(some[at + together.length].size, LETTER) <= TOGETHER)) {
          size += Math.min(some[at + together.length].size, LETTER);
          together.push(some[at + together.length]);
        }
        const said = parts(where, [], together.map(({ uid }) => ({ uid, section: "", most: LETTER })), (none, uid) => together.find((each) => each.uid === uid).seen);
        for (let one = 0; one < together.length; one += 1) {
          if (!take(together[one], said.wanted[one])) {
            return;
          }
        }
        at += together.length;
      }
    },
  };
}

function factsOf(some) {
  return "UID FETCH " + some.join(",") + " (UID FLAGS INTERNALDATE RFC822.SIZE X-GM-THRID)";
}

function day(moment) {
  const date = new Date(Math.max(moment, 0));
  return date.getUTCDate() + "-" + MONTHS[date.getUTCMonth()] + "-" + date.getUTCFullYear();
}

// What the server says of each letter, by its UID, a line each: nothing anybody wrote is in it. A line that cannot be read is left out,
// and then missed.
function letters(said) {
  const read = new Map();
  for (const line of said.split(/\r?\n/)) {
    const facts = /^\* \d+ FETCH \(([^{}]*)\)$/.exec(line);
    if (facts === null) {
      continue;
    }
    const uid = /\bUID (\d+)/.exec(facts[1]);
    const thread = /\bX-GM-THRID (\d+)/.exec(facts[1]);
    const size = /\bRFC822\.SIZE (\d+)/.exec(facts[1]);
    const flags = /\bFLAGS \(([^)]*)\)/.exec(facts[1]);
    const came = /\bINTERNALDATE "([^"]*)"/.exec(facts[1]);
    const moment = came === null ? null : feed.moment(came[1]);
    if (uid !== null && thread !== null && size !== null && flags !== null && moment !== null) {
      read.set(Number(uid[1]), {
        uid: Number(uid[1]),
        thread: thread[1],
        moment,
        seen: /\\Seen\b/i.test(flags[1]),
        draft: /\\Draft\b/i.test(flags[1]),
        size: Number(size[1]),
      });
    }
  }
  return read;
}
