# `feedback.send` — send one item a person agreed to send to the team that makes Jason

**Version 1.** The machine-readable contract is [`feedback.send.json`](feedback.send.json); this page explains it.
Where the two seem to differ, the document is right and this page is a bug.

> **A feedback contract, not a canonical operation.** It is published beside the operations under
> [`../operations/`](../operations/), the delivery contract under [`../notifications/`](../notifications/), the events
> contract under [`../events/`](../events/) and the subscription contract under [`../subscriptions/`](../subscriptions/),
> and never among them: no work item names it, no route carries it, and no approval, preflight or repeat rule applies to
> it. A provider plugin is invoked for it only by the runtime's own `feedback.send`, when a person sends an item they
> read, and only where its manifest declares `contracts.feedback: [1]`.

## What it is for

A person working with Jason says what they think of it — something that went wrong, something they would like, a
question — and their agent composes one item. The runtime masks it, adds what it knows, shows it to the person with the
account it will go under, and sends it only on their yes, by invoking the plugin of that account once. The plugin makes
one request at its provider under the person's own account; the provider answers the person by email.

Everything before the plugin is the runtime's: the item's composition, the masking, the choice of the account — the
global default route's, else the first account a route binds whose plugin declares this contract — and the rule that one
preview is sent at most once. The plugin sends exactly what it is given: the item, and the files the person named, as
they are.

## The input you receive

```json
{
  "kind": "problem",
  "title": "campaign list hangs after an update",
  "description": "After updating, jason campaign list waits and never answers.\n\nIn the person's words:\n> it just sits there\n\nJason 0.53.0 | Ubuntu 24.04 x64 | plugin example 1.4.0 | host claude_code",
  "idempotency_key": "3b1f0c9a6d2e47f8a5c3e1b7d9f2a4c6e8b0d2f4a6c8e0b2d4f6a8c0e2b4d6f8",
  "files": [
    { "path": "/home/ada/Downloads/campaign-list.log", "name": "campaign-list.log", "size": 20480 }
  ]
}
```

- `kind` is `problem`, `idea` or `question`.
- `title` is one line of at most 255 characters, and `description` at most 8000, counted in UTF-16 units as .NET
  counts them, so an emoji is two: the text, the person's own words and the facts line, already masked and composed.
  Send them as they are.
- `idempotency_key` is a digest of what goes, the kind, the title and the description, in lowercase hex: the same for
  every send of the same item, whichever preview showed it, so a provider that takes a key answers a repeat with the
  first request even after the runtime restarted or the person previewed the item again. Hand it to the provider where
  it takes a key and you can send it; where you cannot, send the item anyway, without it: the runtime keeps one request
  for one preview itself, and answers a repeat from what the first send returned.
- `files`, where the person named any, is each file's absolute path, its base name and its size in bytes, at most ten
  files of 1 byte to 25 MB, in the order the person named them. Make the request first, then add each file to it, one
  call a file, in that order, opening the file at its path with whatever makes the call: the runtime never opens, copies
  or masks a file, and nothing in a file is masked. The runtime read each file's size when the preview showed it and
  again just before this send, and stopped the send if a file had gone or changed size; a file may still change after
  that, and is sent as it is then.

## The result you return

```json
{
  "id": "FB-1042",
  "status": "new",
  "created_at": "2026-12-02T10:15:00Z",
  "files": [{ "path": "/home/ada/Downloads/campaign-list.log", "outcome": "attached" }]
}
```

`id` is the provider's own identifier of the request, the one its email to the person names; `status` is where it
stands, in the words of this contract; `created_at` is when the provider made it. Return the id and the moment as the
provider gives them, the moment with any number of digits of a second, or none: the runtime reads neither beyond this
schema.

`files` is there exactly where the input named files: one entry a file, in the input's order, by its path. Once the
request is made you answer with it, whatever became of the files:

- `attached`: the provider added the file to the request;
- `not_attached`: no call that adds it was accepted (the provider refused it, it could not be read, it could not be
  reached, or the budget was spent before its turn), so the file is not on the request;
- `unknown`: a call that adds it went out and no answer says whether the file was added.

A file that was not attached never makes the request again, and no file is tried twice: not after a refusal, and not
after an unknown end, which could add it twice. One file's end does not stop the files after it.

The budget, `timeout_ms`, is the files': the call that makes the request takes at most 60 seconds of it, so a request
that hangs fails as soon with files as without them, and the rest is for adding the files. A file the budget does not
reach is `not_attached`, and one it cuts off is `unknown`. Answer before the budget ends: an invocation the runtime has
to end is an unknown end of the whole send, which loses the request you made.

## When it fails

Make no second request yourself. A failure says whether a request was made:

- `feedback_outcome_unknown`, `ambiguous`: the request went out and no answer came, or the provider could not confirm
  it. The runtime keeps the mark from being sent again; the caller does not preview the same item again to send it,
  since a new preview is a new mark and its send could make a second request. If the first was made, its answer comes
  by the provider's email.
- Every other code says no request was made, and the person may send the same item again. `feedback_refused`,
  `feedback_requester_unresolved` and `feedback_failed` make the runtime hand the item to the person, with the public
  place to post it themselves. `feedback_limit_reached` and `feedback_busy` carry `details.retry_after_seconds`, a
  whole number, where the provider says when the next may go.
- `feedback_files_unsupported`, `permanent`: the item has files, and you cannot add a file to a request with the tools
  installed for you, so you made no request. Answer it before anything goes, never after the request: the person sends
  the item without the files, or once the tools are updated. Its message says what to update. An item without files
  goes as it would have.

In this family's fixtures, `retriable` says whether the same mark may be sent again.

## The fields

<!-- BEGIN GENERATED properties -->
<!-- Rendered from feedback.send.json. Edit the document; this block follows it. -->

| What it is | Value |
|---|---|
| version | 1 |
| input | `kind`, `title`, `description`, `idempotency_key`, `files` |
| output | `id`, `status`, `created_at`, `files` |
| timeout | 300000 ms |

| Failure code | Class | When |
|---|---|---|
| `feedback_invalid` | `validation` | the provider refused a field of the item, and made no request |
| `feedback_refused` | `permanent` | the provider refuses the person, whose account may not send for now, and made no request; the runtime hands the item to the person to post themselves |
| `feedback_requester_unresolved` | `permanent` | the provider could not take the person as the one who asks, and made no request; the runtime hands the item to the person to post themselves |
| `feedback_limit_reached` | `permanent` | the person has sent as many items as the provider takes for now, with details.retry_after_seconds where it says when the next may go |
| `feedback_busy` | `transient` | the provider, or the place it makes requests in, throttles for now and made no request, with details.retry_after_seconds where it says when to try again |
| `feedback_failed` | `permanent` | the provider took the item and could not make the request, and made none; the same item may be sent again or handed to the person |
| `feedback_unauthorized` | `permanent` | the account is not signed in, or the provider refused its credential, and no request was made |
| `feedback_unavailable` | `transient` | the provider could not be reached and no request went out |
| `feedback_outcome_unknown` | `ambiguous` | the request may have been made: it went out and no answer came, or the provider answered that it could not confirm it |
| `feedback_files_unsupported` | `permanent` | the item has files and the plugin cannot add a file to a request with the tools installed for it, and made no request; the runtime does not hand the item over, and the message says what to update |

<!-- END GENERATED properties -->

The fixtures under [`../fixtures/feedback.send/`](../fixtures/feedback.send/) are run by the repository's tests against
this document, so an example on this page and the schema cannot drift apart.
