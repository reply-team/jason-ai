// curl, the one program this package runs. Its command line is always the same words, because the plugin host logs it;
// everything else, the password among it, is curl's configuration on standard input.

const ARGS = ["-q", "-K", "-"];

const SMTP = "smtps://smtp.gmail.com:465";
const IMAP = "imaps://imap.gmail.com";

// A value inside double quotes by curl's own rule (https://curl.se/docs/manpage.html#-K): a backslash and a quote are escaped
// and a line break is written as one, so no value ends its line and adds an option. A NUL would end the value early.
export function quoted(value) {
  const text = String(value);
  if (text.includes("\u0000")) {
    throw host.fail({ class: "permanent", code: "provider_call_failed", message: "a value holds a NUL character, which curl cannot be given; nothing was sent" });
  }
  return '"' + text.replace(/[\\"\t\n\r\v]/g, (c) => ({ "\\": "\\\\", '"': '\\"', "\t": "\\t", "\n": "\\n", "\r": "\\r", "\v": "\\v" })[c]) + '"';
}

// One run of curl over `transfers`, each a list of options: [name, value] pairs, or [name] for a switch. Every option is said again
// for each transfer, because "next" forgets those before it. The transfers to one server go over one connection and one sign-in,
// one after another, and the first that fails ends the run. curl's own limit, for each transfer, is shorter than the host's for the
// run, so that a transfer cut short is said by curl, with how far it got.
function run(account, seconds, transfers) {
  const lines = [["fail-early"]];
  transfers.forEach((options, at) => lines.push(
    ...(at === 0 ? [] : [["next"]]),
    ["silent"],
    ["show-error"],
    ["connect-timeout", String(Math.min(seconds, 15))],
    ["max-time", String(seconds)],
    ["user", account.address + ":" + account.password],
    ...options));
  const stdin = lines.map(([name, value]) => (value === undefined ? name : name + " = " + quoted(value))).join("\n") + "\n";
  return host.exec({ executable: "curl", args: ARGS, stdin, timeout_ms: (seconds + 3) * 1000 });
}

// Hands one letter to Gmail. Answers { sent: true }, or { trouble, code } with a name in TROUBLES and the server's code or
// curl's. The server's own words may quote an address, so none of them leaves this function.
export function send(account, seconds, letter) {
  const ran = run(account, seconds, [[
    // The path is the name curl greets the server by; without it curl would give this computer's.
    ["url", SMTP + "/localhost"],
    ["mail-from", "<" + account.address + ">"],
    ["mail-rcpt", "<" + letter.to + ">"],
    ...letter.headers.map((header) => ["header", header]),
    ["form", "=" + letter.body + ';type=text/plain; charset=utf-8;headers="Content-Transfer-Encoding: base64"'],
    // Every line the server said, and then its last code.
    ["dump-header", "-"],
    ["write-out", "\n%{response_code}"],
  ]]);
  if (ran.exit_code === 0 && !ran.timed_out) {
    return { sent: true };
  }

  const last = /\n(\d{3})\s*$/.exec(ran.stdout);
  const code = last ? Number(last[1]) : 0;
  if (!ran.timed_out && code >= 400) {
    const line = new RegExp("^" + code + "[ -]([45]\\.\\d{1,3}\\.\\d{1,3})", "m").exec(ran.stdout);
    return { trouble: refusal(code, line ? line[1] : ""), code: String(code) + (line ? " " + line[1] : "") };
  }

  // No refusal was read. The letter may have gone where the server had asked for its text (354), or where how far it got is unknown.
  const greeted = /^220[ -]/m.test(ran.stdout);
  if (ran.timed_out || code === 354 || /^354/m.test(ran.stdout) || (code > 0 && !greeted)) {
    return { trouble: "lost", code: "curl " + ran.exit_code };
  }
  return local(ran);
}

// The server's code and its enhanced code, by https://support.google.com/a/answer/3726730.
function refusal(code, enhanced) {
  if (code === 534 || code === 535) {
    return "password_refused";
  }
  if (enhanced === "5.4.5") {
    return "limit";
  }
  return code < 500 ? "busy" : "refused";
}

// Several IMAP transfers in one run. Each is { folder, command }, "" for no folder, or { folder, uid, section, most }, a part of one letter or
// "" for the whole, to so many bytes. Answers { texts, opened }, one for each, and { trouble, code } beside
// them where the run is not whole. A command's text is every line the server said,
// some of them twice, and ends in its word that the command is done and in what it
// adds unasked; a letter's is its own bytes and nothing else. A line of random
// digits ends each text: nobody who wrote a letter can know it. `opened` says, of each transfer that was begun, how many connections it
// had to open: one for the first, and none for those after it unless the connection was lost in between, or curl gave it up because the server had
// said something unasked.
export function read(account, seconds, transfers) {
  const mark = [1, 2, 3].map(() => Math.floor(Math.random() * 0x100000000).toString(16).padStart(8, "0")).join("");
  const ran = run(account, seconds, transfers.map(({ folder, command, uid, section, most }) => [
    ["url", IMAP + "/" + encodeURIComponent(folder) + (command === undefined
      ? "/;UID=" + uid + (section === "" ? "" : "/;SECTION=" + encodeURIComponent(section)) + "/;PARTIAL=0." + most : "")],
    ...(command === undefined ? [] : [["request", command], ["dump-header", "-"]]),
    ["write-out", "\n" + mark + " %{num_connects}\n"],
  ]));
  // curl writes the line behind a transfer that failed too.
  const texts = [];
  const opened = [];
  let from = 0;
  for (const { 0: line, 1: count, index } of ran.stdout.matchAll(new RegExp("\\n" + mark + " (\\d+)\\r?\\n", "g"))) {
    texts.push(ran.stdout.slice(from, index));
    opened.push(Number(count));
    from = index + line.length;
  }
  return { ...judged(ran, transfers, texts), texts, opened };
}

// Whether a run is whole. The server's word that a command is done begins with curl's tag for it, a letter for the connection, "A" for the
// first, and a number.
function judged(ran, transfers, texts) {
  if (ran.timed_out) {
    return { trouble: "unavailable", code: "no answer in time" };
  }
  if (ran.exit_code === 0) {
    if (ran.truncated.stdout) {
      return { trouble: "too_large", code: "answer cut" };
    }
    const whole = texts.length === transfers.length
      && transfers.every(({ command }, at) => command === undefined || /(^|\n)[A-Z]\d+ OK[^\r\n]*\r?\n(\* [^\r\n]*\r?\n)*$/.test(texts[at]));
    return whole ? {} : { trouble: "unavailable", code: "answer not whole" };
  }
  if (ran.exit_code === 67) {
    // A refused password, a folder that cannot be opened and too many connections are all this one; the server's words tell them apart.
    const refused = /^[A-Z]\d+ NO [^\r\n]*(AUTHENTICATIONFAILED|invalid credentials|application-specific password|web login)/im.test(texts[0] || "");
    return { trouble: refused ? "password_refused" : "unavailable", code: "curl 67" };
  }
  // A line longer than curl reads: 100 from curl 8.6 on, and 27, out of memory, before.
  return ran.exit_code === 100 || ran.exit_code === 27 ? { trouble: "too_long", code: "curl " + ran.exit_code } : local(ran);
}

// What curl's exit code says where nothing was done (https://curl.se/libcurl/c/libcurl-errors.html).
function local(ran) {
  const code = "curl " + ran.exit_code;
  if (ran.exit_code === -1) {
    return { trouble: "not_started", code };
  }
  if (ran.exit_code === 1) {
    return { trouble: "no_mail", code };
  }
  if (ran.exit_code === 60) {
    return { trouble: "certificate", code };
  }
  return { trouble: [2, 3, 4, 26, 43, 48, 49].includes(ran.exit_code) ? "refused" : "unavailable", code };
}
