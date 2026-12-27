# Runtime skills

Skills that teach an AI agent how to operate Jason itself: turning an objective into durable campaign work,
presenting what is waiting on a person, running the installation, reading why something stopped, telling Jason
about effects produced outside it, and sending what a person thinks of Jason to the team that makes it. They move in lockstep with the runtime's API and **ship with it**:
this pack ships with Jason **0.53.3**.

Every command any of these skills prints is handed to this build's own argument router by a test on every run,
so a skill cannot drift from the program it ships beside.

**What they do not teach yet.** Of the eleven, `jason skills install` and `jason skills update` are mentioned only by
`operating-the-installation`, `jason status` only by it, `troubleshooting-jason`, `customising-jason` and
`managed-campaign-work`; `jason logs` is taught by `troubleshooting-jason` only, and `jason doctor` by it and
`feedback-on-jason`. `verified` in this repository means a named agent host read *that exact text* — its description and
its body — while driving this runtime and the digest of what it read is recorded, so a verified text cannot gain the new
verbs without being re-read by a host — which is why the ones verified before 0.2.0 still teach what this build did
before those verbs existed, correctly and incompletely.

## The skills a person's own session reads

One per moment somebody asks for something, because a host chooses a skill by its description and a
description that promises everything matches nothing.

- [`quick-start`](quick-start/SKILL.md) — The first minutes after an install: one question about what the person sells and
  who should buy it, the connected channels read and not asked, and the plan said in one message that ends with
  "Say what to change, or say go."
- [`managed-campaign-work`](managed-campaign-work/SKILL.md) — Turning an objective into durable campaign work and following it: the provider check, the chat of
  Jason Desktop's differences in one passage, whose name a session's acts carry, what the person has already written
  down, a campaign set up with the person and started on their yes, with `campaign-launch` and `audience-building` as
  its method, a draft campaign filled in rather than a second one made, its goals, the people it is about, from a list
  or from a search the planner forms, and its first batch of twenty, with the messages left to the roles after the
  start; provider operations and AI role work, what the runtime does with them afterwards, answering a conversation
  after the responder has been at it, and stopping or holding work.
- [`approvals-and-questions`](approvals-and-questions/SKILL.md) — What Jason is waiting for a person to decide: the approvals parked at a claim and the questions a running role
  raised — including when a notification brought the person — presented in their own words and recorded as their
  decision, and the standing approval a person sets in advance for one category of reply in a campaign, or for the
  searches under one of its audiences, the allowance, offered once the audience is judged to work.
- [`operating-the-installation`](operating-the-installation/SKILL.md) — The installation itself: whether the runtime is up, starting and stopping it, having it start at logon, opening Jason Desktop on what waits or on one item (`jason ui open`, which never opens a browser) and
  unpairing a page (`jason ui`), the plugins and routes it has, the accounts whose events it reads and reading a
  span of one again, the journal's kinds and the plugins that subscribe to them, the hosts it can launch, whether notifications reach the person and turning them off, whether a
  newer version exists, and installing it or taking it off again.
- [`troubleshooting-jason`](troubleshooting-jason/SKILL.md) — Why
  work stopped: the runtime, the work item's error code and the chronicle and its kinds; the states a person needs told
  apart, a subscribing plugin that is behind or failing and the rewind that is a person's, the repairs that are safe, and the diagnostic file `jason doctor` writes.
- [`reporting-outside-effects`](reporting-outside-effects/SKILL.md) — Telling Jason about an effect
  produced somewhere else, before it acts on a view of the world that is wrong.
- [`feedback-on-jason`](feedback-on-jason/SKILL.md) — What a person thinks of Jason itself, sent to the team that
  makes it: when a session may offer it and how often, the level the person sets for that, one item written with them
  and shown to them masked before it goes, with the files they choose, which go as they are, sent on their word under
  their own account, and handed to them to post in public where Jason cannot send it.
- [`planner-in-session`](planner-in-session/SKILL.md) — The planner's judgement in a person's own
  conversation about a campaign: its first words on where the person's files live, an opening in the order a real
  start needs, with who writes and how the company sounds set as the person's word, taking a brief as it comes and
  asking for what is missing one question at a time, what stays a quick look, what is agreed with the person before
  anything is created, among it a campaign named for what it is for, under a project named from what they sell, when it
  becomes campaign work, and the first message seen before anything is sent; a campaign never split only to give
  some of its people another tone of voice, and an audience from a search formed with the person by free looks before
  its probe. The session file of the planner, below.
- [`researcher-in-session`](researcher-in-session/SKILL.md) — The researcher's judgement in a person's own
  conversation about an account or a person: taking the question as it comes, what stays a quick look and what
  becomes research work items, what Jason already holds and the launched researcher's notes read as a lead, the
  method left to `sdr-operations`, and an answer that says what was established and what was not. The session file
  of the researcher, below.
- [`customising-jason`](customising-jason/SKILL.md) — Changing Jason itself rather than doing campaign work: a
  role's instruction, a new role, a plugin for a service the person uses, a route or a grant, what an update keeps and
  what is never touched; the skill the session `jason session open --setup` starts is told to use.
- [`offering-a-plugin`](offering-a-plugin/SKILL.md) — A person names a tool, channel or service Jason does not work
  with for them yet, or asks what it connects to: the plugin store's catalog read as a brief index at that moment and
  never before, one entry read whole only on a hint and offered only where it truly answers, in one sentence with its
  state, a plugin of Jason's own installed on the person's yes, an outside author's pointed to and a Coming soon one
  named as planned and not installable.

### Installing them

```sh
jason skills install --dry-run --pack jason-runtime-skills
jason skills install --pack jason-runtime-skills
jason skills update --pack jason-runtime-skills
```

That deploys the eleven interactive skills into the agent harnesses it finds, and the nine role skills below
into the runtime's own data directory, where the runtime reads them at every launch. The second destination is
not optional: a runtime with no role skills launches every role untaught — which is why it can be deployed on
its own, into nothing but the runtime's directory:

```sh
jason skills install --roles-only
```
[`skills/README.md`](../README.md) is the contract the verb keeps.

A person without this build installs an interactive skill by copying its directory into wherever their own
agent host looks for skills — for Claude Code that is `~/.claude/skills/<name>/` for themselves or
`.claude/skills/<name>/` inside a project, as its own documentation describes. Other hosts have their own
location; the [host matrix](../../docs/execution-profiles.md#12-the-hosts) lists the others. The directory name is
the skill's name, and the two must match: a skill whose front matter names anything else is loaded by nobody and
reported by nobody.

## The skills a launched role reads

`roles/<role>/` holds one skill per role, named after its directory because that is how a host looks one up.
All **nine roles this runtime seeds** are taught here, and every one of them carries the same launch contract
— what it may type, what it reads first and in which order, what its notes are worth, what shape its answer
takes — held identical by a test. What
differs between them is one paragraph of purpose and one of what this build can and cannot give that role — and,
for a role that sits with a person, the judgement it shares with its session file (below).

- [`roles/researcher`](roles/researcher/SKILL.md) — What a brief asks about an account or a person,
  found and verified: what counts as established, why anything from outside Jason is the host's doing and never
  the runtime's promise, an answer that says what was established and what was not, and what belongs in its note.
- [`roles/manager`](roles/manager/SKILL.md) — The review a manager
  is launched for: why it was
  woken, what a noticed reply or provider-event line asks of it and whose thread it is, what it reads and in which
  order, what it may decide alone, how it asks a person the one question it cannot answer, and the line it leaves in
  the chronicle every time; for replies, the verdicts it reads by category and the responder it defers to; and for the
  audience, how a search ended, the analyst asked once the probe has had its window, the planner launched on a verdict
  of replace, and the top-ups it runs under the person's allowance. Its five entries are the reviews it is launched for
  by name: a first start, a start after a pause, the quick look, the deep review that accounts for every person's line,
  and a reply.
- [`roles/planner`](roles/planner/SKILL.md) — The next short horizon of work: what a planner reads
  before it plans, the order a first campaign opens in, a campaign never split only to give some of its people
  another tone of voice, the goals a campaign is made with, an audience formed from a search with its probe sized by the
  look's count and the threshold and allowance it proposes, what this build stores of a plan and what it does not, and
  how a horizon becomes work items a dispatcher will claim.
- [`roles/copywriter`](roles/copywriter/SKILL.md) — The campaign-level messaging: what the campaign
  itself says about voice and guardrails, the tone and the sender it writes in, where the copy goes when it is
  written, when one text may be a template for a whole audience, and why writing it is not sending it.
- [`roles/personalizer`](roles/personalizer/SKILL.md) — The messaging adapted to one person: what
  this runtime knows about them and where to read it, a first message kept short and built on what is known, the
  tone and the sender's forms it writes in, where the wording goes afterwards, and why a contact record is not the
  place for it.
- [`roles/critic`](roles/critic/SKILL.md) — The review of a draft against the brief and the
  guardrails: what to read before judging it, what a verdict is worth here, and why saying plainly what fails
  is the whole of the job.
- [`roles/responder`](roles/responder/SKILL.md) — What a reply means and what should happen
  next: the reply is the result of the read its brief names, or nowhere; it is classified by the categories in
  the data file beside the skill and by the person's own, the verdict is recorded first, and the reaction is an
  act of its own, a question for the person, or an answer in the person's own thread as a draft, which a person
  approves or a standing approval they set for its category releases.
- [`roles/analyst`](roles/analyst/SKILL.md) — What is working in a campaign, read off the four things
  this runtime keeps — the work items, the chronicle, the reports and the campaign's activity, with the replies counted by category over a window — and honest about
  where the record runs out; and whether one audience works, judged on its own people over equal time since they landed,
  answered working, replace or stop.
- [`roles/deliverability-specialist`](roles/deliverability-specialist/SKILL.md) — What the
  do-not-contact register and the failed items say about whether anything is arriving, and what somebody
  would have to do outside Jason about it.

These are not read from here at run time. An operator composes the directory the runtime hands out,
`<data>/skills/roles/<role>/`, from this pack and — later — from the business pack, and the runtime copies it
into each attempt's own work directory. Composing rather than reading from two places keeps one question
answerable: what exactly was this role taught on this attempt.

**What each pack contributes to that one directory.** This pack contributes `SKILL.md` — the runtime's launch
contract and the role's purpose — and, for the manager, one file under `entries/` for each named way into its job:
[`start`](roles/manager/entries/start.md), [`resume`](roles/manager/entries/resume.md),
[`quick_look`](roles/manager/entries/quick_look.md), [`deep_review`](roles/manager/entries/deep_review.md) and
[`inbound_reply`](roles/manager/entries/inbound_reply.md). The manager's `SKILL.md` is then its head, what every review
shares, and a check-in the runtime created with an entry is handed that entry's text in its launch envelope, which the
run follows first. An entry file names its entry and its status in its front matter, and carries no name and no launch
contract, so no host loads it as a skill of its own. The business pack will contribute `METHOD.md` beside them, the
profession's method for that role. They are separate files so that installing one never overwrites the other, and a
role with no `METHOD.md` is taught the contract and nothing else, which is complete on its own.

## A role that sits with a person

Some of a role's work happens in a person's own conversation rather than on a work item: somebody who brings a
campaign's goals wants the planner's judgement while they talk, not after a launch. A role that sits with a
person has two files. **The launched role's file**, `roles/<role>/SKILL.md`, is the one the runtime hands to the
role it launches: it answers in the shape a work item asks for and carries the launch contract. **The session
file**, `<role>-in-session/SKILL.md`, is one of the skills a person's own session reads: it talks with the person,
carries no launch contract, and hands the commit to `managed-campaign-work`. Today that is the planner,
[`roles/planner`](roles/planner/SKILL.md) and [`planner-in-session`](planner-in-session/SKILL.md), and the
researcher, [`roles/researcher`](roles/researcher/SKILL.md) and [`researcher-in-session`](researcher-in-session/SKILL.md).
The manager has none: it organises the other roles' work on a check-in, and a person keeping a campaign moving does
that through `managed-campaign-work`, `approvals-and-questions` and `troubleshooting-jason`.

The two share one block, the role's judgement, between `<!-- craft:begin -->` and `<!-- craft:end -->`, and a test
holds it to the same bytes in both; everything outside it belongs to one file. The block prints no command, because
how the work reaches the role and how its answer leaves are exactly what differ between the two, and each file says
its own status outside it. An edit to the block changes the text of both files, so both are drafts again until a
host has read each of them.

**The block is judgement, never a record of results.** What happened on a campaign is in Jason, where every role
can read it. What a role learns of its craft on one campaign and carries to the next is its own note at the
client's level, or at a project's for that project's campaigns: its working memory, written by the role for itself
in its own words. Learned practice, which this version does not have, would be the installation's own knowledge,
distilled from what happened across campaigns and written by no role for itself. A block that began to collect
either would teach every campaign what one campaign happened to find.

## What `verified` means

Every skill here carries `metadata.status`, and it has exactly two values.

- **`draft`** — no real agent host has read this text in the state it ships in. Its commands still parse
  against this build, because every skill's do.
- **`verified`** — a real agent host read *this* text and did the job it teaches. The row below records which
  host, which Jason build, and the SHA-256 of the text that was read — the description a host chose it by and
  the body it followed — so that an edit to either without a new reading is a failing test rather than a claim
  nobody can check.

A role's entry carries the same status, and has a row of its own, keyed `` `<role>/<entry>` ``. What a host reads when
it is launched with an entry is the head and the entry together, so a verified entry's row records the SHA-256 of the
head's description and body followed by the entry's body, and an edit to the head turns every entry's row stale as an
edit to the entry does. Every entry is a draft in this build: no host has read one yet.

| skill | host that read it | Jason | the text it read |
|---|---|---|---|
| `reporting-outside-effects` | Claude Code 2.1.278 | 0.1.0 | `sha256:7b25a5f8ab091f38607e9b8a891d6fdfd56673e0935c4a47d972eec957ee4d45` |
| `manager/start` | none yet | - | draft |
| `manager/resume` | none yet | - | draft |
| `manager/quick_look` | none yet | - | draft |
| `manager/deep_review` | none yet | - | draft |
| `manager/inbound_reply` | none yet | - | draft |
