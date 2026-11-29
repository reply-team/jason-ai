# Jason's cards

In Claude Code's desktop app, the agent can answer some questions about Jason with a card in the conversation instead
of a list in text: what waits for you, how one agent is doing, the day at a glance, and the start of a first campaign.
Under a card that has something for you to do, a small strip of buttons follows. This page says what each card is,
where it is drawn, what the buttons do and what they never do, and the limits that are known.

## 1. The four cards

Each card is the answer of a read-only tool of Jason's that the agent calls. The numbers and words on it come from the
same reads a CLI verb makes; a card keeps nothing and changes nothing.

- **Today** (`show_today`): what waits for your decision, approvals and questions, and the last 14 days of outreach
  across every agent, by day: contacted, replied and the reply rate, interested, meetings booked and bounced. Up to ten
  waiting items stand as rows, each with Open.
- **Agent report** (`show_agent`, for one campaign): the agent's status, where its people stand now, the last 30 days
  of activity, how its messages are decided, and what waits in it, with Review.
- **Needs you** (`show_needs`): the approvals and questions waiting for you, in every agent or in one. One item is
  opened whole: a letter with its sender, recipient, channel, the thread it follows, its subject, its body and the
  reviewers' doubts, or a question with its options. Every other item is a row; Open on a row asks the agent to open
  that one. An item the card cannot draw whole, an operation that is not a letter or a format it has no drawing for,
  is shown as what it is and decided in Jason Desktop or in words.
- **Start** (`show_start`): the agent's proposal for a first campaign (who, what is offered, who it is written as, the
  channels), which provider each channel's sends go through, the accounts Jason can send from on each channel, what is
  on record, and that every message waits for your yes, with Go.

Each card has Expand where the host can show it larger, which moves it into the pane beside the chat with more room. Open, Review and Go never
act: each puts a sentence into your message box, for you to send or not.

## 2. Where they are drawn

The cards are drawn in Claude Code's desktop app, the Code tab of the Claude desktop app, by Claude Code's plugin
jason, which Jason places and registers when it deploys its skills
([operating-the-installation](../skills/runtime/operating-the-installation/SKILL.md) says how it is placed, kept and
taken off). Claude Code in a terminal draws no card: the same tools answer there in a sentence, and the agent goes on in
text. Another agent host has no cards, and Jason's skills teach the same work in text there.

They are not offered in Jason Desktop's own chat, which has cards of its own, nor inside a run Jason launched: the
server lists no tool where `JASON_CHAT_TURN`, `JASON_ATTEMPT_ID` or `JASON_CONFINED` is in its environment. With no
runtime running, a tool says so and names `jason runtime start`; it starts nothing.

## 3. The two strips

- **decide**, right under the Needs you card: for the item the card opened whole, a letter, a reply or a question, one
  line that names it and its buttons, Approve and Reject, or one button per option of the question. A press records
  your decision at once, under your name, with no model in between, through the same commands a terminal would run
  (`jason approval approve`, `jason approval reject`, `jason decision answer`). Reject asks a second time first, since a
  rejection ends the work and cannot be taken back. The buttons are drawn in the desktop app only: elsewhere the strip
  says in a line that nothing is decided under the card, and you decide in Jason Desktop or by telling the agent.
- **connect**, right under the Start card: whether Reply is signed in and the state of its accounts, with Sign in with
  Reply, Add Gmail, Add Outlook, Add LinkedIn (its name first) and Check again. A link a press makes is handed to your
  system's own opener and never shown or kept.

## 4. A card is not an act

Nothing on a card approves, rejects, answers, starts or connects anything, and the agent is taught never to say that
one did. You decide with the strip's buttons, or in your own words to the agent, which records your word as
[approvals-and-questions](../skills/runtime/approvals-and-questions/SKILL.md) says. The agent never presses for you, and
a decision a press recorded is not recorded a second time.

## 5. Known limits

- Another plugin installed in the same Claude Code can hook this one's presses, its state and the programs it runs.
- Whoever can write the plugin's `installation.json`, in its folder under the data directory, chooses the program a
  press starts.
- The name a decision is recorded under is the session's account name, as the environment gives it.
- The strip cannot know that the host really drew the card, only that Jason's server served it.
- An agent with a shell can still decide by the CLI, as it always could; the skills tell it not to.

The cards' server has three limits of its own. It reads each request line whole, whatever its length, and each answer
of the runtime whole too, since both writers are on this machine and trusted. It answers one request at a time. So a
ping or a cancel sent during a call waits for that call, and a runtime that does not answer can hold it for as long as
its reads are allowed to take.
