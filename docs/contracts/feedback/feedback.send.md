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
preview is sent at most once. The plugin sends exactly what it is given.

## The input you receive

```json
{
  "kind": "problem",
  "title": "campaign list hangs after an update",
  "description": "After updating, jason campaign list waits and never answers.\n\nIn the person's words:\n> it just sits there\n\nJason 0.53.0 · Ubuntu 24.04 x64 · plugin example 1.4.0 · host claude_code",
  "idempotency_key": "fbk_01K9ZZZZZZZZZZZZZZZZZZZZZZ"
}
```

- `kind` is `problem`, `idea` or `question`.
- `title` is one line of at most 255 characters, and `description` at most 8000, counted in UTF-16 units as .NET
  counts them, so an emoji is two: the text, the person's own words and the facts line, already masked and composed.
  Send them as they are.
- `idempotency_key` is the preview's mark, the same however many times that preview is sent. Hand it to the provider
  where it takes a key; where it takes none, send the item anyway: the runtime keeps one request for one mark itself, and
  answers a repeat from what the first send returned.

## The result you return

```json
{ "id": "FB-1042", "status": "new", "created_at": "2026-12-02T10:15:00Z" }
```

`id` is the provider's own identifier of the request, the one its email to the person names; `status` is where it
stands, in the words of this contract; `created_at` is when the provider made it. Return the id and the moment as the
provider gives them, the moment with any number of digits of a second, or none: the runtime reads neither beyond this
schema.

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

In this family's fixtures, `retriable` says whether the same mark may be sent again.

## The fields

<!-- BEGIN GENERATED properties -->
<!-- Rendered from feedback.send.json. Edit the document; this block follows it. -->

| What it is | Value |
|---|---|
| version | 1 |
| input | `kind`, `title`, `description`, `idempotency_key` |
| output | `id`, `status`, `created_at` |
| timeout | 60000 ms |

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

<!-- END GENERATED properties -->

The fixtures under [`../fixtures/feedback.send/`](../fixtures/feedback.send/) are run by the repository's tests against
this document, so an example on this page and the schema cannot drift apart.
