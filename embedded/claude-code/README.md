# Jason for Claude Code

A Claude Code plugin named `jason`. It is a hooks module (a "mod") that draws Jason's cards under a tool call's row in
a Claude Code conversation, so what Jason needs from a person appears in the conversation itself.

It is a proof of concept: it only talks to Jason through the `jason` command line, adds nothing to the runtime, the CLI
or the API, and keeps nothing across sessions.

## The two cards

- **Needs you** (this folder's `hooks/needs-you.tsx`): the tool `mcp__jason__needs_you` reads the approvals and the
  questions waiting on a person (`jason approval list|get`, `jason decision list|get`) and the card under its row shows
  them: for an approval, what will be done, to whom, which campaign and the first lines of the text; for a question,
  its sentence and its options. The tool answers the model the same facts as text. Up to ten of each kind are read.
- **Start** (`hooks/start.tsx`): the first steps, from signing in to the mail provider to the first plan. It is built in
  a separate unit and is not described further here.

## Decisions are only ever the person's own press

The `needs_you` tool and every read behind it only read: no command the module runs on the model's behalf approves,
rejects or answers anything, and the tests hold that no argument list contains one of those words. The text the tool
returns ends by saying that the person decides with the buttons on the card. The buttons themselves are a later, separate
step; until then the card is read-only. A letter's text is drawn as plain text, never as Markdown, and is never handed to
the model.

## Checking it locally

Continuous integration has no Claude Code, so the plugin's checks run on a machine that has it, from the repository root:

```
claude plugin validate embedded/claude-code
claude plugin test embedded/claude-code
```

`validate` also type-checks the module. `test` mounts the card on every surface (terminal, desktop, vscode, mobile)
with the command line's answers replaced by recorded ones, so no real `jason` or `reply` command runs.
