# Claude Code's plugin jason

The plugin that brings Jason's cards into a Claude Code conversation. The cards themselves are pages that Jason's
MCP server (`jason mcp-server`) serves; this folder's hooks module draws only the small native strips under them where
the act is the person's own: the decide strip (Approve, Reject, a question's options) and the connect strip.

Jason places and registers the plugin itself; nothing here is installed by hand.

## Layout

- `.claude-plugin/plugin.json`: the manifest. Its `version` follows Jason's.
- `hooks/register.ts`: the one hooks module; each strip keeps its hooks in a file of its own.
- `hooks/decide.tsx`: the decide strip, its tool and its drawing. `hooks/decide-core.ts`: the press rules, a plain
  core with no engine in it. `hooks/decide-mark.ts`: the mark. `hooks/installation.ts`: which Jason the strip runs.
- `hooks/connect.tsx`: the connect strip.
- `types/index.d.ts`: the plugin's values in `$.state`.
- `installation.json`: written at placement by the installation that placed the plugin (below); not in the repository.

Tests: `claude plugin test embedded/claude-code` (every child process stands in; nothing reaches a real Jason, a real
Reply or a real Claude Code), and `claude plugin validate embedded/claude-code`.

## The decide strip

The model calls `mcp__jason__decide` right after the Needs you card, with the items the card showed and the mark the
card gave each one: `{"items": [{"id": "apr_…", "mark": "…"}, {"id": "dec_…", "mark": "…"}]}`. The tool reads each
item once (`jason approval get`, `jason decision get`), fixes one block per item, and answers the model one sentence
saying where the person's buttons are, or that none are drawn. It decides nothing.

Under the call's row each block has one line naming the item: what it is, to whom (the preview's contact, frozen when
the work was parked, as the card names them, never the contact's name as it reads now) and the subject; or a
question's sentence. Then its buttons, drawn only where all of these hold:

- the surface is Claude Code's desktop app (`desktop`), the one surface that draws the card's page. The terminal draws
  none, so a button there would stand under a letter nobody was shown; there, as on every other surface, the strip
  says to decide in words, and the text road of the skills stays whole;
- the item is a letter (an approval of `message.send` or `conversation.reply`) or a question. The card shows nothing
  else whole, so every other approval (a search, a sequence's start, an invitation) says "This one is decided in Jason
  Desktop or in words.", whatever mark the model passed;
- the item waits and its text still has the mark the card gave it;
- what the model passed has the shape of an approval's or a question's id (the prefix and a ULID of 26 uppercase
  Crockford characters). Anything else is named by a fixed sentence, never by the words passed.

A press runs in the button's handler, as the person, with no model in between:

- Approve and an option are one press. Reject is two, as in Jason Desktop, since a rejection ends the work and nothing
  in the runtime takes it back: the first press runs nothing and turns the block to Desktop's own question ("Reject
  this? It ends the work, and a rejection cannot be taken back.") with Cancel and Reject, neither with a focus of its
  own; Cancel puts Approve and Reject back; only the second Reject runs the command;
- it reads the item again (and, for a letter, its work item, as Jason Desktop does before it approves);
- it decides only when the item still waits, still has the card's mark and still holds what the block was read from;
  otherwise it decides nothing and says the item changed;
- one command, one item: `jason approval approve|reject <id> --actor human:<account>` or
  `jason decision answer <id> --answer=<label> --option=<label> --actor human:<account>`;
- one command in flight per item, and a recorded decision is never overwritten; after a refusal the item is read
  again and the block shows who decided it, in the runtime's own fields and with the actor's type (`human:ada`), or
  that it still waits. A refusal is shown as the runtime said it, with its code and, where it names a field, its
  first detail;
- `<account>` is the system account's name (`USERNAME` on Windows, `USER` elsewhere) under Jason Desktop's rule for a
  usable name; with no usable name there are no buttons. It is a label read from the environment, which other code in
  the session can set;
- a press tells the model nothing.

No deciding button has a hotkey, `autoFocus` or an `action`. When `JASON_CHAT_TURN`, `JASON_ATTEMPT_ID` or
`JASON_CONFINED` is in the environment the module registers no tool, denies a call that reaches it, and draws nothing.

## The mark

A short digest of an item as `jason approval get <id>` or `jason decision get <id>` prints it, computed byte for byte
the same by the server (in C#) and by this plugin (in TypeScript). Its status, who decided it and when are not in it.
Version `jason-mark-1`.

What it is: a check that the id the model passed is one whose text the card served, and a tripwire should the runtime
ever come to rewrite an approval's row. What it is not: a secret, since anything that can read the item can compute
it, nor a proof that the host drew the page. That the card showed the item whole is the server's promise and the
model's obedience, which the strip cannot see.

**Fields, in order.** A path is read through objects; a field is *absent* where the path meets null or a missing
member.

- An approval (`id` starts `apr_`): `"jason-mark-1"`, `"approval"`, `id`, `subject_hash`, `operation`,
  `preview.summary`, `preview.contact.name`, `preview.contact.channel`, `preview.contact.value`, then the number of
  `preview.doubts` in decimal (`"0"` when absent), then for each doubt in order: `source`, `by.type`, `by.id`, `role`,
  `code`, `note`, `line`.
- A question (`id` starts `dec_`): `"jason-mark-1"`, `"decision"`, `id`, `question`, then the number of `options` in
  decimal (`"0"` when absent), then for each option in order: `label`, `detail`.

The letter itself (from, to, the channel, the thread it follows, the subject and the body) is in an approval's mark
through `subject_hash`: the runtime's own canonical hash of the subject it parked, the one its claim compares. No list
of the subject's members is taken instead, because such a list drifts the day an operation's contract gains a member,
and the runtime's hash cannot.

What binds the letter the card draws to that hash is the runtime's construction, not the mark's arithmetic. The card
draws the letter from `preview.highlights`, which neither the mark nor the hash covers; the runtime takes those
highlights from the very input it hashes and writes the subject, its hash and the preview once, when the work is
parked, and an edit of a parked item supersedes the approval under a new id rather than rewriting it. So under one id
every field the mark lists never changes, and a mark that differs means another id's text, or a row rewritten.

**Encoding.** Each field is a netstring over UTF-8: a string `s` is the decimal byte length of `s` in UTF-8, `:`, the
bytes, `,`; an absent field is `-,`. The fields are concatenated with nothing between them, so no field's boundary can
shift into the next. The mark is the first 16 characters of the lowercase hexadecimal SHA-256 of those bytes.

**No mark.** An item has none, and the strip draws no deciding button for it, when it is not an object; its `id` is
not a string or starts with neither prefix; a path meets anything but an object on the way, or anything but a string
or null at its end; an approval's `subject_hash` is missing or not a string; or `preview.doubts` or `options` is
neither absent nor a list of objects.

**Worked examples.** Each input is exactly this JSON text. The subject hashes in them are made up for the examples,
not the runtime's own hashes of these subjects.

1. A letter with a doubt, following another letter:

   ```json
   {"id":"apr_01","operation":"message.send","status":"pending","subject_hash":"sha256:5d41402abc4b2a76b9719d911017c592ae16c5f8e7e1b3c5d2b4f6a8c0e2d4f6","subject":{"input":{"args":{"channel":"email","sender":{"external_id":"s_12","address":"robin@example.test"},"message":{"format":"email","subject":"Selo\u2019s month-end","body":"Hi Joana,\n\nWould Thursday work?\n\nRobin"}},"follows":{"work_item":"wi_07","operation":"message.send","reference":"m_501","because":"line_root"}}},"preview":{"summary":"Send joana@example.test a message by email","contact":{"id":"cnt_1","name":"Joana Matos","channel":"email","value":"joana@example.test"},"doubts":[{"source":"ask_person","by":{"type":"role","id":"writer"},"role":null,"code":"sensitive_topic","note":"She asked about the price.","line":null}]}}
   ```

   mark `73165c18fc829e9a`, over the bytes
   `12:jason-mark-1,8:approval,6:apr_01,71:sha256:5d41…d4f6,12:message.send,42:Send joana@example.test a message by email,11:Joana Matos,5:email,18:joana@example.test,1:1,10:ask_person,4:role,6:writer,-,15:sensitive_topic,26:She asked about the price.,-,`
   (the hash written whole). With a second channel on the contact (`subject.input.contacts[0].channels` gains
   `{"channel":"email","value":"joana.m@example.test","primary":false}`), a member no list of fields would have named,
   and the subject hash `sha256:d4735e3a265e16eee03f59718b9b5d03019c07d8b6c51f90da3a666eec13ab35` the runtime then
   gives, the mark is `4ab82051426432bf`. With one space added at the end of the body and the hash
   `sha256:6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b` it is `2f0fe71c93227ece`. With `status`
   `approved` it is unchanged; with no `subject_hash`, or one of `7`, there is no mark.

2. A reply in a thread:

   ```json
   {"id":"apr_02","operation":"conversation.reply","status":"pending","subject_hash":"sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08","subject":{"input":{"args":{"channel":"email","thread":{"external_id":"t_501"},"body":"Thanks Kai, Thursday at ten works for me."},"follows":null}},"preview":{"summary":"Reply in thread t_501 by email","contact":{"id":"cnt_1","name":"Kai Lindt","channel":"email","value":"kai@example.test"},"doubts":null}}
   ```

   mark `ec3f9745549faf87`, over the bytes
   `12:jason-mark-1,8:approval,6:apr_02,71:sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08,18:conversation.reply,30:Reply in thread t_501 by email,9:Kai Lindt,5:email,16:kai@example.test,1:0,`.

3. A question with two options:

   ```json
   {"id":"dec_03","status":"pending","question":"Add LinkedIn for the twelve who have not replied?","options":[{"label":"Yes, add LinkedIn","detail":"An invitation with no note, then one message."},{"label":"N\u00e3o agora","detail":null}]}
   ```

   mark `5ab9ac37e9704973`, over the bytes
   `12:jason-mark-1,8:decision,6:dec_03,49:Add LinkedIn for the twelve who have not replied?,1:2,17:Yes, add LinkedIn,45:An invitation with no note, then one message.,10:Não agora,-,`.

The server gives a mark only for an item its card shows whole; the strip draws no deciding button for an item passed
without one, or whose text no longer has it at the call or at the press. Beside the mark, a press also requires the
item to hold what the strip read at its call, the whole subject included, so a change between the call and the press
is caught even where the hash would not show it.

## installation.json

The strip runs the Jason of the installation that placed the plugin, never one found on the `PATH`. That
installation writes, beside `.claude-plugin/`, one file:

```json
{ "executable": "C:\\Program Files\\Jason\\jason.exe", "data_dir": "D:\\jason-data" }
```

- `executable`: the absolute path of the program, by the rule of the system the session runs on: a drive letter on
  Windows, a `/` root elsewhere; a network path is refused.
- `data_dir`: the absolute path of the data directory, by the same rule. It is required, the default data directory
  included: a command started without it would take whatever `JASON_DATA_DIR` the session's environment carries, and
  decide in that Jason. It reaches each command as `JASON_DATA_DIR`.
- Any other member is ignored.

The file is read at each call of the strip. Absent, unreadable or not this shape, the strip reads nothing, draws no
button and says that Jason is not set up for this plugin; with no data directory in it, the strip says that.

## Limits

Named here, not mended:

- Another plugin installed in the same Claude Code can hook this one's presses, its state and the programs it runs.
- Whoever can write the plugin's `installation.json` chooses the program a press starts.
- The person's name is the session's account name as the environment gives it, and other code in the session can set
  the environment.
- The strip cannot know that the host really drew the card's page, only that the server served it.
- A model with a shell can decide by the CLI, as it can without the plugin; what it may run is the host's
  permissions' and the skills' to govern.
