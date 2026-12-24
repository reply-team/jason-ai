# `feedback.level` — how readily the person's agent offers to send feedback on Jason

**Version 1.** The machine-readable document is [`feedback.level.json`](feedback.level.json); this page explains it.
Where the two seem to differ, the document is right and this page is a bug.

> **A named preference, not a canonical operation.** It is published beside the operations under
> [`../operations/`](../operations/) and never among them: no work item names it, no route carries it, and no plugin is
> invoked for it. It is a fact about the client that a person states, kept once for the whole installation.

## What it is for

A person working with Jason may send what they think of it to the team that makes it: a problem, an idea or a
question, composed by their agent, shown to them masked, and sent only on their yes, with `jason feedback preview`
and `jason feedback send`. This key says whether the agent offers that by itself. At `suggest` the agent may offer it
once a matter is over, in one closing line, and never again for that matter; at `off` it never offers. At either level
a person who asks to send feedback is answered: the key governs the offer, never the person's own request.

The key is read by the agent, not by the runtime: `feedback.preview` and `feedback.send` work at either level, since
the person who asks has already answered the question this key settles.

## The value

```json
{ "level": "off" }
```

- `level` is `off` or `suggest`. Required.

**Unset means `suggest`.** The catalog keeps no defaults, so an unset key answers null, and an agent reads that as
`suggest`. A level that also drafts items by watching sessions is not accepted by this version.

## Setting it

A preference is the person's word, so only a person sets it, and the request names them as its actor. An agent working
for the person in their own session sets it when they say so, under their name; a request from inside a run is refused
whatever actor it names (`decided_inside_a_run`).

```sh
jason preference set feedback.level --value-file level.json --actor human:Marta
jason preference unset feedback.level --actor human:Marta
```

The file `level.json` holds the value shown above, so the inner quotes reach the runtime on every shell. Unsetting
removes the value, and the agent may offer again. A person also switches it in Jason Desktop's Settings, under
Feedback: the switch **Suggest feedback** writes `suggest` when turned on and `off` when turned off, in the person's
name, and never unsets the key. The installation's record of what changed keeps that it was set and unset, by whom and
when, with the value's size and a hash of it — never the value itself.

## The fields

<!-- BEGIN GENERATED properties -->
<!-- Rendered from feedback.level.json. Edit the document; this block follows it. -->

| What it is | Value |
|---|---|
| key | `feedback.level` |
| version | 1 |

| Field | Required | What it holds |
|---|---|---|
| `level` | yes | one of `off`, `suggest` |

<!-- END GENERATED properties -->

The fixtures under [`../fixtures/preferences/feedback.level/`](../fixtures/preferences/feedback.level/) are run by the
repository's tests against this document, so an example on this page and the schema cannot drift apart.
