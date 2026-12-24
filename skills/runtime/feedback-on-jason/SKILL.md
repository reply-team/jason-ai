---
name: feedback-on-jason
description: Use when a person wants the team that makes Jason to hear about Jason itself - something in Jason that went wrong, work one of its roles did badly, something they wish it did, or a question about how it works - in any words, such as send this to the team, tell Jason's makers, or report this bug to them; and when the person says to stop offering them feedback, or that it may be offered again. Not for a change the person wants in a message or a draft: making it is campaign work.
metadata:
  status: draft
---

# Feedback on Jason

A person tells the team that makes Jason what they think of it: one item, written with them, shown to them masked, and
sent only on their word, under their own account. **Status: draft.** Its commands parse against this build.

<!-- desktop-chat:begin -->
## In the chat of Jason Desktop

Everything in this skill that is different in the chat of Jason Desktop is here, and in that chat it wins over the
sections below.

- Where the chat's mode only reads and proposes, as Jason's first paragraph says of this turn, you run no
  `jason feedback` command and no `jason doctor` for an item, and you set no level. When the person asks for an item or
  says yes to your offer, say in one sentence that this mode does not; you may tell them what you would write. Say
  where it is done, on their word: in another mode, chosen in the menu beside the message box, on Claude Code Ask
  first, Auto-edit or Full access, and on Codex Full access. When they tell you to stop offering, offer no more in this
  conversation, whatever the level says, and say that they set the level, which holds in every session, with the
  switch "Suggest feedback" in Settings, under "Feedback"; when they say you may offer again, say that too.
- In any other mode the preview runs as it does anywhere, and the item reaches it as rule 8 of the chat's instructions
  hands a request's content, which the chat runs at any length, each `--attach` before the item's redirection. The send
  is the person's word: run `jason feedback send` only when they tell you to send the item you showed, as the send
  below, adding `--actor human:<account>` as Jason's first paragraph names them at the end of the command. The level is
  set on their word as below, its value handed by `--value-file -` as rule 8 hands content, with
  `--actor human:<account>` as Jason's first paragraph names them, before its redirection.
- In those modes the file `jason doctor` writes goes into the chat's own folder, the one you work in: plain
  `jason doctor` writes it in Jason's data directory, and the chat reads nothing of that directory outside its own
  folder. So both steps "Files" gives take the same `--output`: run the dry run as
  `jason doctor --dry-run --output <the chat's folder>/jason-doctor.json`, with that folder's absolute path in place of
  `<the chat's folder>`, so that what it lists is the file to be written; where it says a file of that name is there
  already, use a name of its own, such as `jason-doctor-2.json`. On the person's yes, run the same line without
  `--dry-run`, then read the file and attach it from there.
<!-- desktop-chat:end -->

## Two ways in, and the level

An item starts in one of two ways, and both go through the same preview:

- **The person asks**: "send this to the team", "tell them it's broken", "I have an idea for Jason". That is their
  word to compose, whatever the level. Go to "Composing the item".
- **You offer, and they say yes.** You offer only as "The offer" says.

The level, `feedback.level`, is a named preference of the installation, so it holds in every later session and in
every agent host on this machine; "The offer" reads it. When the person says to stop offering ("stop suggesting
feedback", "don't ask me about that again"), set `off` at once; when they say you may offer again, set `suggest`. Ask
no confirming question, and say in one line what you set. The level is the person's own word, set under the person of
this login, the name Jason writes this person's other acts under. Read the login's name first, then set the level with
the name it printed in place of `<login>`. On Linux and macOS, read it with `whoami`:

```
whoami
printf '%s\n' '{"level":"off"}' | jason preference set feedback.level --actor human:<login> --value-file -
printf '%s\n' '{"level":"suggest"}' | jason preference set feedback.level --actor human:<login> --value-file -
```

On Windows, read it as Jason does, with `[Environment]::UserName`, since `whoami` there prints the machine's or the
domain's name too. From Git Bash that is `powershell -NoProfile -Command "[Environment]::UserName"`; in PowerShell:

```
[Environment]::UserName
'{"level":"off"}' | jason preference set feedback.level --actor human:<login> --value-file -
```

A name with a space goes in single quotes on the line, as `--actor 'human:Ada Lovelace'`; where the read prints nothing,
say in one sentence that the level was not set and why.

## The offer

Offer after any confusion the person had about Jason, not only after a defect: a command that failed or answered
something they did not expect, a state or a word of Jason's they could not read, a page or a skill that sent them the
wrong way, a thing they expected Jason to do that it does not. Work one of Jason's roles did is Jason's too: a draft or
a research result that was wrong or poor in a way the person had to catch, a role that did not do what its work asked,
or the same correction needed again and again. A change they want in a message or a draft, such as "make it shorter" or
"wrong tone", is campaign work: making it is their task, and on its own it is no matter for an offer. Confusion about
their own business, their prospects or what a campaign brought back is not about Jason.

1. **Finish their task first.** The offer never comes before the answer, the repair or the work they asked for.
2. **Before you write the message that settles it, read the level**; what the command answers decides how that
   message ends:

   ```
   jason preference list
   ```

   | What `jason preference list` answers | The message that settles it ends with |
   |---|---|
   | `feedback.level` at `suggest`, or its `value` null, never set | one closing line, said as a fact they may take up or leave, never as a question that waits for an answer. For example: "If you want the team that makes Jason to hear about this, say so and I'll write it up for you to read first." While the quick start runs, none: each of its messages ends with its next step. |
   | `feedback.level` at `off`, or an error | the last sentence of your answer to what they asked |
3. **Once per matter.** A matter they ignored the offer on is closed: do not offer for it again, in this message or a
   later one, however the conversation goes on. A new matter may get its own line.
4. **Nothing before their yes.** Until they say yes, write no item and run no `jason feedback` command.

## Composing the item

One item, as a JSON object:

| Field | What it holds |
|---|---|
| `kind` | `problem` (something went wrong or did not do what they expected), `idea` (something they wish it did), or `question` (something they want to know about Jason that nothing answered) |
| `title` | one line saying what the item is about |
| `text` | what happened or what they want, what they expected, and what was tried, in your words, with Jason's own ids, error codes, commands and versions exactly as printed |
| `words` | the person's own words about the matter, quoted exactly as they said them |
| `host` | the agent host you are: `claude_code`, `codex`, `gemini_cli`, `copilot_cli`, `cursor_cli` or `antigravity_cli`; left out if you are none of these |

There is no priority and no severity: the team reads each item for what it says. Never reword `words`, not to fix
spelling, grammar or tone; quote the sentences that are about the matter, and leave out a sentence rather than change
it.

**Your own care comes first; the runtime's masking comes after it.** Before the item leaves your hands:

- **Leave out or generalise what is sensitive and has no shape of its own**: what a message or a reply said, the
  details of a deal, a price or a customer, people who are not contacts in Jason, and anything that looks like a
  password, a key or a token. "A reply about pricing" carries the point; the reply does not.
- **Write contacts as they are**: Jason knows its contacts and replaces each one's name, company and ways to be reached
  itself, the same mark throughout the item. Rewriting them yourself only hides from the masking what it would have
  found. A nickname or a misspelling of a contact's name is not recognised: you find it when you read the preview.
- **Keep everything of Jason's**: ids such as `wi_…` or `cmp_…`, error codes, the commands that were typed, versions.
  They are what lets the team find the problem, and the masking keeps them.

## Files

A file goes with the item exactly as it is: **nothing in a file is masked**, not by you and not by Jason, which reads
only its name and its size. Up to ten files go with one item, each from 1 byte to 25 MB, each by its absolute path in
an `--attach` of its own on the preview's line, after `--file -`.

- **The person names a file** ("add this screenshot", "attach the log in my Downloads"): add `--attach` and its
  absolute path to the preview's line, a path with a space in it quoted as any argument is. A path they give from the
  folder you work in, make absolute first.

  ```
  printf '%s' '{"kind":"problem","title":"the campaign page shows no replies","text":"...","host":"claude_code"}' | jason feedback preview --file - --attach /home/ada/Pictures/campaign-page.png
  ```
- **You may propose a file** that bears on the matter: a screenshot or a log the person mentioned, or the file
  `jason doctor` writes. Propose it in one line, by its name, and say that it goes as it is, unmasked. It goes only on
  their yes; on a no, the item goes without it.
- **The file `jason doctor` writes** is made by `jason doctor`, never by feedback. For a problem with Jason itself (a
  runtime that does not start or answer, an install or an update that failed, work that keeps failing), it is made in
  two steps, `jason doctor --dry-run` and then `jason doctor`. **Run the dry run first and show the person what it
  lists**, because the file is theirs to share or not. **Then ask the person one question — may I write the file? — and
  stop.** On their yes, run plain `jason doctor`, read the file at the `path` it prints, and propose it when what it
  holds bears on the matter.
- **A doctor file made with `--include-journal` never goes with feedback.** Never run `jason doctor --include-journal`
  for an item. For a doctor file the person gives you, read `bundle.include_journal` in it, or ask them how they made
  it: a file where it is `true`, or one you cannot tell about, stays out. Say why, and that such a file goes only to
  the support address the README gives under Getting help.
- **A preview refused for a file** answers `validation_failed`, naming `files[N]` by its base name and the rule it
  broke (`not_found`, `not_a_file`, `empty`, `too_large`, `duplicate`): tell the person which file and why, and preview
  again without it, or with its right path, on their word.

## Preview, then send

The item goes to the preview on standard input, so what the person wrote stays out of `jason`'s own arguments, which
carry only identifiers and settings. Pipe it in from `printf`, the whole object as one single-quoted argument, an
apostrophe in it written `'\''`, so the person's words arrive as they said them:

```
printf '%s' '{"kind":"problem","title":"campaign list waits and never answers after the update","text":"After updating to 0.53.0, jason campaign list waits and never answers, while other commands answer at once. Expected the list of campaigns.","words":"it'\''s just sitting there, nothing happens","host":"claude_code"}' | jason feedback preview --file -
```

In PowerShell, pipe a here-string in, and set the encoding first, or every character outside ASCII reaches Jason as
`?`:

```
$OutputEncoding = [Text.UTF8Encoding]::new($false)
@'
{"kind":"question","title":"what a pending work item waits for","text":"jason workitem get wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD says the item is pending and nothing else. Wanted to know what it waits for.","words":"why is it just sitting there?","host":"codex"}
'@ | jason feedback preview --file -
```

A preview that answers `feedback_unmasked` gives no mark. Its message names only kinds and counts, such as `contact: 1`.
What the check found stands beside a contact's or a company's name: once masking took the name out, the words on either
side of it read as another contact's name, or as the name of a key and its value. Keep the names, which masking
replaces, and change the words beside them: in `title` and `text`, write each contact's and company's name between
ordinary words, apart from other names and from the name of a key, a token or a password; leave out of `words` each
sentence that holds such a name. Then preview again. There is nothing to send until a preview answers with a mark.

**A second `feedback_unmasked` for the item is the person's to settle**: what is left out changes what the team reads,
so the choice is theirs. Tell them in one sentence that Jason's masking could not clear the item, ask them what to leave
out, and stop. Preview again with what they answer.

The preview sends nothing and records nothing. **Read its masked `title` and `description` before you show them.**
Where a person's name, a contact's company, a phone number, an address or a key you wrote is still there as you wrote
it, the masking did not recognise it: word it otherwise in `title` and `text`, leave out of `words` the sentence that
holds it, and preview again.

Where the preview's `hand_over` is set, no account here sends feedback, and a send of its mark only hands it over again:
give the item to the person at once, as "When Jason cannot send it" says; there is no send to ask about and none to
run. Where it is null, show the person, from the preview where none is left:

1. the `title` and the `description` **whole**, exactly as the answer gives them: they are what would be sent;
2. what was masked, from `masked`, in words: each number counts places in the item, and a contact's own address,
   number or LinkedIn address counts as a contact ("contacts were replaced in three places, and an email address in
   one");
3. each file, from `files`, by its name and size, and that **the files go as they are: nothing in them is masked**;
4. where it goes: to the team that makes Jason, as a request the account's provider makes, answered by email;
5. under which account, from `account`; where `accounts` lists more than one, name the others too.

**Show the description whole, however long it is.** The person's yes sends exactly that text, and only their own
reading of it shows them what the masking changed in their words and what it left there; your own reading of the
preview does not stand in for theirs. Write it out as the answer gives it, every line from the first to Jason's facts
at the end, even the lines that repeat what they told you: a long item makes a long message.

Then ask whether to send it, and stop. **Send only on their word**, by the `mark` of the preview they read; the command
writes the person of this login as the one who sent it:

```
jason feedback send fbk_01K9ZZZZZZZZZZZZZZZZZZZZZZ --reason 'the person said to send the item shown'
```

The reason is these words on every send, as they stand.

- **A no** sends nothing, and you do nothing more with the item.
- **A change** to an item not yet sent ("leave out the second paragraph", "call it a question") is a new preview:
  preview again with the change, show it again, and send that one's mark on their word.
- **Another account**: a person with two accounts may name the other. Preview again with its `plugin` and `binding`
  exactly as `accounts` lists them, show it again, and send that one's mark on their word.
- **When they ask to change an item already sent, or to add to it**, one whose send answered `sent` or ended where it
  may have gone (the table below): it is closed, and nothing can be changed in it or added to it from here; say so in one
  sentence. You may offer what is new, or a file that did not go with it, as an item of its own, in new words that name
  the earlier request's `id` where there is one, previewed and sent on their word like any item.

**A send with files may take minutes**: the request is made first, then each file is added to it, one after another.
Where your host lets you set how long a command may run, give the send six minutes. A send your host stopped before it
answered is "the command was stopped" below.

## When Jason cannot send it

The preview's `account` is null and its `hand_over` is set where no account here sends feedback, and a send answers
`handed_over` where the provider refused the person or failed without making a request. Either way:

- give the person the masked `title` and `description` of the preview where none is left, read as "Preview, then send"
  says, whole, from `hand_over`, and its `link`; where its `place` is `problem_form`, laid out as below;
- **say that the place is public**: anyone can read what is posted there, so they read it once more before posting;
- name the item's files, which did not go: adding them there is theirs too, and a file posted there is public;
- pass on its `notes` as they are.

The problem form has no field for a description: it asks what was run, what it answered and what was expected. Lay the
text out for it, so the person pastes each part rather than cutting it by hand: the title in the form's title, after
the `[Problem]: ` it starts with; under **What you ran**, each command the description names, as the description writes
it, or where it names none, the sentences that say what was tried; under **What you expected**, the sentences that say
what was expected; under **What it answered**, every other sentence of the description, word for word, the person's
words among them. The link fills **Version** and **Platform**, which the description's last line, Jason's facts, also
gives: the rest of that line, the plugin and the host where it names them, ends **What it answered**. Take every word
from the masked title and description: nothing from the conversation, which the masking never read. An idea or a
question goes to its place with the title and the description as they are.

Posting it is theirs. You post nothing yourself: no browser, no issue, no message of your own.

## What a send answers

| The answer | What you say and do |
|---|---|
| `outcome` `sent` | It went. Name the request's `id`. The answer comes to them by the provider's email, at the account's address; nothing inside Jason shows the item again. |
| `outcome` `sent`, a file in `files` `not_attached` | The request was made without that file. Name the file, and say that the request stands without it and that the same item is not sent again; if they want the team to have the file, it goes as "When they ask to change an item already sent, or to add to it" says. |
| `outcome` `sent`, a file in `files` `unknown` | That file may have been added to the request, or may not; name it, and say that it is not tried again and the item is not sent again for it. |
| `outcome` `handed_over` | "When Jason cannot send it", above. |
| `feedback_outcome_unknown` | It may have arrived; if it did, the provider's email will say so. **Never send it again**, not by this mark and not by a new preview of the same item. |
| `feedback_limit_reached`, `feedback_busy` | Nothing was made. Say when it can go, where the answer's message says so; send the same mark again only on their word, then. |
| `feedback_preview_unknown` | The runtime no longer knows the mark (it lasts a day, and a restart forgets it). Preview again, show it again, and send the new mark on their word; but never an item whose send may have gone, one that ended in `feedback_outcome_unknown`, `request_timed_out` or `runtime_unreachable`, or whose command was stopped: it is not sent again. |
| `feedback_file_changed` | Nothing was made: a file the answer names is gone, or is no longer the size the preview read. Preview again with the file as it is now, or without it, show it again, and send the new mark on their word. |
| `feedback_files_unsupported` | Nothing was made: the provider's tool on this machine cannot send a file. Pass on the answer's message, which says how to update it; on their word, send the same mark again once it is updated, or preview the item again without its files. |
| `request_timed_out`, `runtime_unreachable` from a send, or the command was stopped | The send may have reached the runtime before the command stopped waiting for it, lost the runtime, or was stopped by your host or the person; if it did, it may make the request, or have made it already, and add its files. Send the same mark again to read what it made, on the person's word where they stopped it themselves; never preview this item again to send it. |
| any other code | Nothing was made. Say what the answer's message says. |
