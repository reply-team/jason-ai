# Jason for Claude Code

A Claude Code plugin named `jason`. It is a hooks module (a "mod") that draws Jason's cards under a tool call's row in
a Claude Code conversation, so what Jason needs from a person appears in the conversation itself.

It is a proof of concept: it only talks to Jason through the `jason` command line, adds nothing to the runtime, the CLI
or the API, and keeps nothing across sessions.

## The two cards

- **Needs you** (this folder's `hooks/needs-you.tsx`): the tool `mcp__jason__needs_you` reads the approvals and the
  questions waiting on a person (`jason approval list|get`, `jason decision list|get`) and the card under its row shows
  them as Jason Desktop words them: for an approval, what will be done, to whom, from which account, on which
  channel, what an email follows, the whole text and the reviewers' doubts; for a question, its sentence and its
  options. A card's blocks are fixed when the tool is called; "Check again" reads again. The tool answers the model
  ids, kinds, recipients and subjects as text, never a letter's body. Up to ten of each kind are read.
- **Start** (`hooks/start.tsx`): the first steps, from signing in to the mail provider to the first plan. It is built in
  a separate unit and is not described further here.

## Decisions are only ever the person's own press

The `needs_you` tool and every read behind it only read: no command the module runs on the model's behalf approves,
rejects or answers anything, and the tests hold that no argument list contains one of those words. The text the tool
returns ends with one sentence from a single function (`closingSentence`, built from the session's surfaces): it names
where the person decides and never points at buttons that are not there. The deciding buttons are a later, separate
step; until then the card is read-only, and its one button, "Check again", decides nothing. A letter's text is drawn as plain text, never as Markdown, and is never handed to
the model.

## Where it stays out, and its limits

- It is inert in a launched run, a confined run and a Desktop chat turn: where `JASON_ATTEMPT_ID`, `JASON_CONFINED` or
  `JASON_CHAT_TURN` is set, the plugin offers no tool and draws nothing.
- The core (reading the command line's JSON, building each argument list, checking ids, the text for the model) is in
  plain files that import nothing from the engine; the hooks files only bind it to the tool and the card.
- The name a decision would be made under comes from the environment (the system account's name), not from a sign-in.
- Another plugin's hook on a child process, and the system's process list, can see the arguments of a command the
  module runs, a link among them once a later card passes one.

## Checking it locally

Continuous integration has no Claude Code, so the plugin's checks run on a machine that has it, from the repository root:

```
claude plugin validate embedded/claude-code
claude plugin test embedded/claude-code
```

`validate` also type-checks the module. `test` mounts the card on every surface (terminal, desktop, vscode, mobile)
with the command line's answers replaced by recorded ones, so no real `jason` or `reply` command runs.
