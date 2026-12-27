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

// One run of curl. `options` are [name, value] pairs, or [name] for a switch. curl's own time limit is the shorter one, so that
// it ends by itself and says how far it got.
function run(account, seconds, options) {
  const lines = [
    ["silent"],
    ["show-error"],
    ["connect-timeout", "15"],
    ["max-time", String(seconds)],
    ["user", account.address + ":" + account.password],
    ...options,
  ].map(([name, value]) => (value === undefined ? name : name + " = " + quoted(value)));
  return host.exec({ executable: "curl", args: ARGS, stdin: lines.join("\n") + "\n", timeout_ms: (seconds + 5) * 1000 });
}

// Hands one letter to Gmail. Answers { sent: true }, or { trouble, code } with a name in TROUBLES and the server's code or
// curl's. The server's own words may quote an address, so none of them leaves this function.
export function send(account, seconds, letter) {
  const ran = run(account, seconds, [
    // The path is the name curl greets the server by; without it curl would give this computer's.
    ["url", SMTP + "/localhost"],
    ["mail-from", "<" + account.address + ">"],
    ["mail-rcpt", "<" + letter.to + ">"],
    ...letter.headers.map((header) => ["header", header]),
    ["form", "=" + letter.body + ';type=text/plain; charset=utf-8;headers="Content-Transfer-Encoding: base64"'],
    // Every line the server said, and then its last code.
    ["dump-header", "-"],
    ["write-out", "\n%{response_code}"],
  ]);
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

// One IMAP command in one mailbox ("" for none). Answers { text } or { trouble, code }.
export function read(account, seconds, mailbox, command) {
  return imap(account, seconds, encodeURIComponent(mailbox), [["request", command]]);
}

// The named header fields of one letter, as the server holds them.
export function headers(account, seconds, mailbox, uid, fields) {
  return imap(account, seconds, encodeURIComponent(mailbox) + "/;UID=" + uid + "/;SECTION=HEADER.FIELDS%20(" + fields.join("%20") + ")", []);
}

function imap(account, seconds, path, options) {
  const ran = run(account, seconds, [["url", IMAP + "/" + path], ...options]);
  if (ran.exit_code === 0 && !ran.timed_out) {
    return ran.truncated.stdout ? { trouble: "refused", code: "answer too large" } : { text: ran.stdout };
  }
  return ran.exit_code === 67 ? { trouble: "password_refused", code: "curl 67" } : local(ran);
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
  return { trouble: [2, 3, 4, 26, 27, 43, 48, 49].includes(ran.exit_code) ? "refused" : "unavailable", code };
}
