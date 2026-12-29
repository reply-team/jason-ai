# The Gmail plugin

Jason's letters, sent from your own Gmail mailbox, and the answers to them. Each letter waits for your approval, unless you gave a
standing one, and goes to one person; a follow-up goes into the thread of the letter it follows. Jason notices the answers by itself.

## What it does

| Operation | What it does in Gmail |
|---|---|
| [`message.send`](../../docs/contracts/operations/message.send.md) | sends one letter by SMTP, a plain text with your subject; a follow-up goes under the subject of the letter it follows |
| [`events.read`](../../docs/contracts/events/events.read.md) | notices each answer to one of these letters, every ten minutes unless you set it otherwise |
| [`conversation.get`](../../docs/contracts/operations/conversation.get.md) | reads the conversation of one of these letters, once somebody answered it or a follow-up went |
| [`conversation.list`](../../docs/contracts/operations/conversation.list.md) | lists the conversations in which one of these letters was answered: a person's, or a campaign's |
| [`conversation.reply`](../../docs/contracts/operations/conversation.reply.md) | answers the person in that conversation, and nobody else on it |
| [`sender.list`](../../docs/contracts/operations/sender.list.md) | the one mailbox you set, and whether Gmail takes its sign-in |

It sends at once: a moment to send at (`send_after`) and a template are refused before anything goes.

**Which letters it reads.** Only those in the conversations its own letters were answered in. It asks Gmail which letters say that they answer
one of the plugin's, and which came in a conversation that was answered in the last thirty days, a hundred conversations at most, and
looks at the headers of those alone. Any other letter leaves nothing in Jason: no text, no address, no count. A letter is an answer where it
says it answers one of the plugin's, whoever wrote it, or where it names one among the letters above it and comes from the address that one
went to. What a colleague answers you, after you passed a letter on, is none. The plugin opens a whole conversation only where one of its own
letters was answered or followed up, and then reads every letter there, those you or others wrote by hand too, but no unsent draft. It
opens the mailbox read-only, so nothing is marked as read. Where the connection is opened anew in the middle of a read, the letters read
just then are marked as read, and the plugin marks those that were unread so again. That can fail: letters of these conversations may
then stay marked as read, and a line in Jason's log says how many.

**What it does not notice.** An answer that Gmail put into Spam: look there now and then. An answer that names none of the letters above
it, as a new letter to you does. An answer that does not say which letter it answers, in a conversation nobody answered before, or one last
answered more than thirty days ago. An answer from somebody the person passed the letter to, where it is a letter of their own in the
thread and not an answer to the plugin's. An answer from another address of the person's, where it answers a letter you wrote in the thread
by hand. A letter that could not be delivered: Gmail's notice stays in your mailbox. An automatic answer is noticed as any answer is, and
Jason judges what it is.

**An answer under another subject.** Gmail begins a new conversation where the subject changes. Such an answer is noticed, read and answered as
any other, in its own conversation, which does not show the letter it answers.

**What a list holds.** The hundred conversations answered last, at most, each with the moment of its last answer. A campaign is linked by the
first list that names it by its own identifier in Jason, `cmp_...`.

**Two campaigns that wrote to one person.** An answer is given to a campaign's responder only where that campaign alone had written to the
person through this plugin. Where two had, each campaign that holds the person hears of the answer, and neither answers it by itself: its
manager looks at it.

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
- **All Mail shown in IMAP**, in Gmail's settings under Labels, as Gmail has it at first. The answers are looked for there, and so is
  the earlier letter a follow-up goes under.

An app password opens the whole mailbox, not sending alone. Google limits how many letters a mailbox may send in a day, and
may close an account that sends unwanted mail.

## Setting it up

Keep to this order, so that Jason's first look for answers, when step 4 is done, finds the settings and `curl`.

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

**4. Send a campaign's letters through it**, and read and answer what comes back:

```sh
jason route set --campaign <cmp_id> --operation message.send --plugin gmail --actor human:<Your name>
jason route set --campaign <cmp_id> --operation sender.list --plugin gmail --actor human:<Your name>
jason route set --campaign <cmp_id> --operation conversation.get --plugin gmail --actor human:<Your name>
jason route set --campaign <cmp_id> --operation conversation.list --plugin gmail --actor human:<Your name>
jason route set --campaign <cmp_id> --operation conversation.reply --plugin gmail --actor human:<Your name>
```

**To see that it works**, run `jason events sources --human`: the line of `gmail` says `yes` under HEALTHY once Jason has looked for answers.

**After you set or replace the address or the app password later, or grant `curl`**, Jason looks for answers by itself within about a minute,
also where the last look had failed.

**After you mend something outside Jason**, such as showing All Mail in IMAP or installing another `curl`, have Jason look at once.
Otherwise the next look comes a day after the one that failed. The first command shows the mailbox's id, `evs_...`, on the line of `gmail`; the
second asks for the look, which comes within about a minute:

```sh
jason events sources --human
jason events signal --source <evs_id>
```

Starting the runtime anew, with `jason runtime stop` and `jason runtime start`, does the same.

Letters held since Gmail refused the password wait on a block: Jason tries one of them every 15 minutes, unless you set it otherwise, and lets the
others go once it goes through, or you clear the block yourself, by the `blk_...` id the first command shows:

```sh
jason block list --plugin gmail --human
jason block clear <blk_id> --actor human:<Your name>
```

## When it fails

| Code | What it means |
|---|---|
| `unauthorized` | `address` or `app_password` is not set |
| `capability_not_granted`, `executable_not_allowed` | step 3 was not done |
| `provider_blocked`, credential | Gmail does not accept the address and the app password: make a new app password and set it as in step 2 |
| `provider_blocked`, limit | the mailbox has sent as much as Gmail lets it for now; it renews by itself |
| `rate_limited`, `provider_unavailable` | passing; Jason tries again by itself |
| `provider_answer_lost` | the answer was lost, so the letter may have gone; the next attempt looks for it first |
| `send_not_settled` | the mailbox shows no folder to look in, so nothing was sent; look in Sent yourself |
| `follows_not_found`, `follows_not_placed` | the letter to follow is not in the mailbox, went to another address, or has a subject that cannot be read; nothing was sent |
| `conversation_not_found` | no letter this plugin sent from this mailbox was answered or followed up in that conversation yet, or it is not there |
| `contact_not_linked` | the plugin has written nothing to that person |
| `thread_contact_mismatch` | the plugin wrote to somebody else, or to another address, in that conversation; nothing was sent |
| `events_unsupported` | All Mail is not shown in IMAP, or `curl` has no mail protocols; the message says which. Mend it, and have Jason look at once, as above |
| `result_invalid`, in `jason events sources` | Jason could not take what its look for answers gave. Without step 3 it is this code: grant `curl`, and Jason looks again by itself |
| `events_unauthorized` | the settings are not complete, or Gmail does not accept the address and the app password: set them as in step 2, and Jason looks for answers again by itself |
| `sender_mismatch` | the approved letter names another address than the mailbox set now |
| `invalid_channel_value` | the person's address is not one plain ASCII address |
| `provider_call_failed` | Gmail refused the letter, or curl could not be used; the message says which, with the server's code |
| `provider_call_failed`, "built without SMTP or IMAP" | your `curl` has no mail protocols: install the full `curl` package, then run `jason plugin reload` |

**A lost answer is not a second letter.** Every attempt of a letter carries the same Message-ID, and a repeat searches the mailbox
for it before it sends. A letter you deleted for good in between is not found, and goes again.

## What leaves the machine, and what is kept

The letter goes to Gmail's servers, and the sign-in with it. The letter's Message-ID, which the person receives, holds Jason's
identifiers for the work item, the campaign and the contact, a short digest of your address, and its domain. Jason keeps that Message-ID as the
letter's reference. The plugin writes no address, name, subject, text or password to a log. What Jason keeps of an answer it noticed is Gmail's
identifier of the conversation, whose answer it is and when it came; its text is kept only in the result of a read of the conversation.
