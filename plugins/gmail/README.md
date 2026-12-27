# The Gmail plugin

Jason's letters, sent from your own Gmail mailbox. Each one waits for your approval, unless you gave a standing one, and goes
to one person; a follow-up goes into the thread of the letter it follows.

## What it does

| Operation | What it does in Gmail |
|---|---|
| [`message.send`](../../docs/contracts/operations/message.send.md) | sends one letter by SMTP, a plain text with your subject; a follow-up goes under the subject of the letter it follows |
| [`sender.list`](../../docs/contracts/operations/sender.list.md) | the one mailbox you set, and whether Gmail takes its sign-in |

It sends at once: a moment to send at (`send_after`) and a template are refused before anything goes. It reads no answers, so Jason
does not notice a reply or a bounce by itself; read those in Gmail.

## It runs curl, and what that means

The plugin speaks to Gmail through [`curl`](https://curl.se), a program of your computer. Read this before you grant it:

- **curl can reach any server.** Jason's list of allowed hosts limits a plugin's own requests, not a program it runs. The
  plugin's code gives curl two addresses, `smtp.gmail.com` and `imap.gmail.com`, and no other.
- **The app password stands as plain text** in Jason's settings file, under `Plugins:Config:gmail`. Whoever can read that file
  can use the mailbox.
- The password, the addresses and the letter go to curl on its standard input, never on its command line, which is
  always `curl -q -K -`.

## What you need

- **A Gmail or Google Workspace mailbox with 2-Step Verification, and an app password for it**, made at
  <https://myaccount.google.com/apppasswords>. [Google's page](https://support.google.com/accounts/answer/185833) says that
  app passwords are not recommended. There is none for an account whose 2-Step Verification uses security keys alone, or
  one with Advanced Protection, and a Workspace admin can forbid them. Changing the account's password revokes them all.
- **A curl that speaks SMTP and IMAP**, 7.56.0 or later. `curl --version` must list `smtps` and `imaps`. Windows' own does.
  Fedora's `curl-minimal` does not: install `curl` in its place.
- **All Mail or Sent shown in IMAP**, in Gmail's settings under Labels, as Gmail has them at first. A follow-up and a repeat look
  for the earlier letter there.

An app password opens the whole mailbox, not sending alone. Google limits how many letters a mailbox may send in a day, and
may close an account that sends unwanted mail.

## Setting it up

**1. Install the package.**

```sh
jason plugin install gmail
```

**2. Give it the mailbox.** Each command asks for its value and never takes it as an argument; the app password is not shown:

```sh
jason plugin set-config gmail address --actor human:<Your name>
jason plugin set-config gmail app_password --actor human:<Your name>
jason plugin set-config gmail name --actor human:<Your name>
```

`name` is what people see beside the address, and may be left out.

**3. Grant it curl**, the one thing it asks for:

```sh
jason plugin grant gmail --exec curl --actor human:<Your name>
```

**4. Send a campaign's letters through it:**

```sh
jason route set --campaign <cmp_id> --operation message.send --plugin gmail --actor human:<Your name>
jason route set --campaign <cmp_id> --operation sender.list --plugin gmail --actor human:<Your name>
```

## When it fails

| Code | What it means |
|---|---|
| `unauthorized` | `address` or `app_password` is not set |
| `capability_not_granted`, `executable_not_allowed` | step 3 was not done |
| `provider_blocked`, credential | Gmail does not accept the address and the app password: make a new one |
| `provider_blocked`, limit | the mailbox has sent as much as Gmail lets it for now; it renews by itself |
| `rate_limited`, `provider_unavailable` | passing; Jason tries again by itself |
| `provider_answer_lost` | the answer was lost, so the letter may have gone; the next attempt looks for it first |
| `send_not_settled` | the mailbox shows no folder to look in, so nothing was sent; look in Sent yourself |
| `follows_not_found`, `follows_not_placed` | the letter to follow is not in the mailbox, went to another address, or has a subject that cannot be read; nothing was sent |
| `sender_mismatch` | the approved letter names another address than the mailbox set now |
| `invalid_channel_value` | the person's address is not one plain ASCII address |
| `provider_call_failed` | Gmail refused the letter, or curl could not be used; the message says which, with the server's code |
| `provider_call_failed`, "built without SMTP or IMAP" | your `curl` has no mail protocols: install the full `curl` package, then run `jason plugin reload` |

**A lost answer is not a second letter.** Every attempt of a letter carries the same Message-ID, and a repeat searches the mailbox
for it before it sends. A letter you deleted for good in between is not found, and goes again.

## What leaves the machine, and what is kept

The letter goes to Gmail's servers, and the sign-in with it. The letter's Message-ID, which the person receives, holds Jason's
identifiers for the work item, the campaign and the contact, a short digest of your address, and its domain. Jason keeps that Message-ID as the
letter's reference. The plugin writes no address, name, subject, text or password to a log.
