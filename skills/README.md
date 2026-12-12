# Skills

Two packs live here, and they teach different things to the same agent.

| Pack | Teaches | Changes when |
|---|---|---|
| [`skills/runtime`](runtime/README.md) | How to operate **this runtime**: durable campaign work, what waits on a person, running the installation, why work stopped, reporting outside effects — one skill per launched role, and a session file for a role that sits with a person | the Runtime API does |
| [`skills/business`](business/README.md) | The **SDR profession**, independent of any provider or runtime: the operation catalogue, planning, audiences, launch, replies, analysis, and the guardrails | the profession's practice does |

Keeping them apart is the point. Runtime skills move in lockstep with the API they print commands
against, and a test hands every command they print to this build's own argument router on every run.
Business skills are refreshed on their own cadence and are true whether or not Jason is installed at
all. A single pack would have to move at the faster of the two rates and would carry knowledge that
goes stale for a reason nobody can see.

To change a role's instruction, add a role or add a plugin, a person asks their own AI; the runtime pack's `customising-jason` skill teaches it how, and [Changing Jason](../docs/customising.md) says the same for a person.

Neither directory depends on the runtime's code, has a build step, or is compiled into anything. They are
text and they are meant to stay that way.

## How skills get installed

```sh
jason skills install --dry-run
jason skills install
jason skills install --roles-only
jason skills update
```

The first prints exactly what would be written where and deploys nothing — a source not on this machine
yet is fetched into Jason's staging directory first, so there is something to show; the second does it. **The
target roots are printed before anything is written, in every mode** — writing into somebody's home
directory is not a silent act.

`update` re-runs the deployment against the source its own record names, which is why it takes neither
`--source` nor `--ref`: an update is the same act repeated, not a second decision about where things come
from. A verb that accepted both would let you "update" a deployment into one from somewhere else and leave
a record saying it had always been that way. From the default source or a git one it takes the ref this build carries, so a
deployment made at an older build's pin moves to this one's — unless its record says the ref was chosen
with `--ref`, which stays chosen. A directory is read where it stands, and a development build keeps the
record's ref, since the release its own pin names is not published yet; the line `update` prints says
which of these applies. With nothing to update it says so and names `jason skills install` rather than
quietly installing.

These are the rules both verbs keep:

- **Skills come in a package of their own, never inside the executable's archive.** Each release publishes
  `jason-skills.zip`, this tree's `skills/` at its tag, and the default source reads it, held to its line in that
  release's `checksums.txt`; `--source` takes a directory instead, or a git repository at a ref, which needs `git`.
  An executable's archive is frozen at a
  version; the business pack is refreshed on its own cadence, and a person who installed Jason in
  March should be able to take this month's SDR knowledge without updating the runtime. And a build from
  source takes them from its own working tree with `--source`, so its skills never depend on a release
  existing at all.
- **From a pinned ref, not a moving branch.** A floating default would mean two people installing on
  the same day could get different texts, and nothing could then say whether a deployment is current.
  The pin is derived from the build rather than written down — `v` and its own release version, through
  the same rule that puts a `-dev` build before the release of its number — so a development build points
  at the release it is on the way to and no literal goes stale. `--ref` overrides it, and a deployment made
  with an override says so in its record. **Until a release publishes that tag the default cannot
  resolve**, and the verb says so in those words rather than passing on a download's error: install from a
  directory with `--source` until then.
- **The installed version is recorded where it was installed, and `jason status` reports it.** Each
  target directory keeps a record naming the pack, the source and ref it came from, the commit, a
  digest per file, and every path the installer wrote. That record is what says whether a deployment is
  current, and it is what an uninstall removes by — a verb that deleted by pattern would eventually
  delete somebody's own file. A root whose record cannot be read is reported `unknown` and nothing
  guesses at it. **Both roots are read**: the harness roots a person chose and the runtime's own, which
  is the half this document calls not optional. On a release, a deployment a default install made at
  another tag fails its check — the runtime's own root against the runtime's tag, a harness against this
  build's — and the repair printed moves it; one its record pins, made with `--ref`, passes, and the
  check says how to move it.
- **Two destinations, because there are two readers.** The role halves go to the runtime's own data
  directory, where the runtime reads them at every launch to teach a role its job; the interactive
  and business packs go to the agent harnesses a person actually uses. The first is not optional: a
  runtime with no role skills launches every role untaught.
- **So the first can be deployed on its own.** `--roles-only` writes into the runtime's own directory and
  into no agent harness, and it is what `jason status` prints as the repair for `role_skills`. The harness
  half is somebody's own agent configuration, and a required check whose only repair also wrote there could
  not be repaired by anybody who would not allow that. `update` carries a root only where its record says a
  deployment was made, and each pack in it from the source that record names, at the ref the paragraph
  above gives — so an installation taught with `--roles-only` stays that way, and a harness installed from
  one source is not updated from another. A directory source is recorded as its full path, so `update`
  finds it from anywhere.
- **Nothing is written until the whole tree is known to be deliverable.** The runtime refuses to launch
  a role whose skill file is a link, cannot be read, gives itself no name or names itself differently from
  its directory, or whose tree is over `Roles:MaxSkillBytes`; `jason status` reports each of these in a
  sentence that ends with its code. A deployment that wrote such a tree would turn a role with no skill — which
  runs untaught — into a role whose *every* launch is refused, which is strictly worse. So the install
  validates the whole source first and refuses the whole deployment, naming the skill and the reason.
  The cap comes from the running runtime, because it is a live setting; where no runtime answers, the
  documented default is used and the output says which was used, since a pass against the wrong cap is
  not a pass.
- **A role is deployed by rename.** Each skill is assembled beside its destination and moved into place,
  so a launch reading a role's tree sees the tree that was there or the tree that arrived and never a
  blend of the two. A launch that loses that race reads again; one that loses it twice is refused rather
  than run with no skill, because a role that was given a skill and did not receive it would do the job
  untaught at the price of a real launch. A skill holding a file of yours, below, is the exception: it is
  written file by file where it stands, so a launch reading it meanwhile may read some files new and some old.
- **And if a launch is reading a role's skill when the deployment reaches it, the deployment waits** — up
  to ten seconds — **and then fails for that role rather than forcing it**, leaving what was there in
  place and saying which role and why. Stop the runtime, or try again. What it will not do is write over
  a tree somebody is reading. A skill holding a file of yours is not waited for: a file of it held open fails
  that skill there, the files written before it stay written, and the record says so.
- **There is nothing to reload.** The runtime reads the role skills directory at every launch, so a
  deployment is live the moment it lands.
- **Installing twice costs nothing.** A skill already on disk exactly as the source has it is not written
  and not renamed, and the second run says it wrote nothing — down to the record, whose timestamp does not
  move either, because "it wrote nothing" has to mean the bytes are the bytes that were there.
- **A file you deleted is put back**, which is what a deployment being current means.
- **A file you edited is reported and kept, and everything else is written around it.** An installer
  that quietly reverts somebody's edit is a data-loss bug wearing a convenience label, and one that writes
  nothing over it leaves you your edit or your skills, never both. A skill holding a file of yours — an edit,
  or a file you put in it — is written file by file where it stands instead of replaced whole; the run names
  each file it kept and succeeds, and the next run still knows the file for yours. Such a skill is a blend
  of two hands, yours and the release's, and reconciling them is yours. `--force` is the word
  that says otherwise. A file that merely differs from the source while still matching the record is out of date
  rather than edited, and is simply written — which is what the digest per file is for.
- **And an uninstall removes by that record, or keeps what it cannot account for.** `jason uninstall`
  removes the paths the record names and nothing else, then the record, then each directory only if
  nothing is left in it — so a skill you put in the same root, and a file you added inside one of Jason's,
  both stay. A recorded file whose bytes are no longer the bytes the record names is your edit, and it is
  reported and kept unless `--force`; the record stays with it, because a receipt removed while the file
  it names is still there leaves a file nothing can account for again.
- **A skill of your own under a name Jason ships is left alone**, whoever put it there and whenever. A folder
  under a shipped name that no record of Jason's in that root names is taken for yours: every deployment —
  `jason install`, the Desktop's first start and the finishing step after an update, `jason update apply`,
  `jason skills install` and `jason skills update`, into an agent host's folder and into the roles home alike
  — writes nothing of it, records nothing of it, and names it in its answer every time; Jason's skill of that
  name is then not installed there, an agent asked to use it reads your folder, and the runtime teaches a role
  of that name from yours. `--force` does not reach it. To have the one Jason ships, move or remove the folder,
  then run `jason skills update` for an agent host's folder or `jason skills install --roles-only` for the
  roles home. `jason status` names it too. The one exception is a folder byte for byte the skill Jason ships,
  which is what a deployment writes before its record lands: that is adopted — recorded as Jason's, nothing
  written — and said. A skill whose record never landed cannot be told from yours by what is on disk, and is
  left alone and named in the same words.
- **Claude Code's plugin `jason` goes with the runtime pack into Claude Code's own root, and only there.** It is a
  plugin of Claude Code's, not one of Jason's (`jason plugin list` never shows it and `jason plugin install` never
  places it): it carries the server that draws Jason's cards in Claude Code's conversation and the buttons under
  them. A deployment brings its folder, `<data>/claude-code/`, to what the executable carries, naming the installed
  `jason` a new terminal runs by its full path and the data directory, always; then it runs Claude Code's own
  program, each line printed in full before it runs (`claude plugin list --json`, then
  `claude plugin marketplace add <data>/claude-code --json` and `claude plugin install jason@jason-cards -s user --json`
  where none of this installation's stands, and the list again, which must then name this installation's folder).
  Jason edits no file of Claude Code's. `--dry-run` names the lines and
  runs none. Never with `--roles-only`, `--root`, `--host` naming another host, or `--pack` naming the business
  pack. Where the `claude` program is not found nothing is registered and the skills are deployed all the same; a
  line that fails is a problem of the typed verb, with the skills deployed. Claude Code holds one registration of
  it an account, from the marketplace `jason-cards`: one Claude Code lists reading from another folder, or from none
  it could read, is another installation's, and this one takes its place and names whose it was, by the marketplace's
  add, which points the installed plugin at this folder, and the plugin's update, never taking it off first; another
  installation's turned off is left as it is by every act but a typed `jason skills install`. `update` carries it
  where this installation's own record says a deployment placed it; where no record of it is here, an update places it for the account's own installation (its data directory is `~/.jason`) where that update redeploys Jason's runtime skills in Claude Code's root together with this installation's role skills, whichever installation put them there; an installation on another data directory gets it from `jason install` or a typed `jason skills install`, never from an update.
  One Claude Code no longer lists, or lists turned off, stays off until Claude Code lists it turned on again, or
  `jason skills install` registers it. A typed install that could not finish is finished by the next update. A chat
  turn's run registers nothing and takes nothing off, and inside a launched run the verbs that deploy are refused.

### What a pack has to look like

- A directory of skills, each one `<name>/SKILL.md`, where the directory name and the front matter's
  `name` are the same string. A skill whose front matter names anything else is loaded by nobody and
  reported by nobody.
- Front matter of exactly `name`, a one-line `description`, and `metadata.status` — `draft` or
  `verified`. `verified` means a named agent host read that exact text, its description and its body,
  while driving this runtime and the digest of what it read is recorded in the pack's catalog. It is a
  claim about evidence, and the guards refuse it without one.
- A `README.md` beside them that links every skill — the catalog. A guard holds both halves: every skill
  linked, and every link a skill.
- No build step and no dependency on the runtime's source.

## Installing by hand

Copying still works, and is what somebody without this build does: put a skill's directory wherever
your agent host looks for skills — for Claude Code, `~/.claude/skills/<name>/` for yourself or
`.claude/skills/<name>/` inside a project; the [host matrix](../docs/execution-profiles.md#12-the-hosts) lists the
others. Nothing records that you did, so `jason status` will not report it and no uninstall will remove it;
and a deployment that later ships a skill of the same name leaves your copy where it is and names it, unless
it is byte for byte the one it ships.

This repository also offers both packs through the **skills marketplace** at
[`.claude-plugin/marketplace.json`](../.claude-plugin/marketplace.json), by relative path, so a clone
is installable with no network. That is a different thing from the **plugin marketplace** under
[`plugins/`](../plugins/README.md), which holds the JavaScript packages that execute provider
operations in the plugin host.

A third thing is neither: **Claude Code's plugin `jason`**, which no marketplace of this repository offers, since
its registration names an installed executable and its data directory. `jason skills install` places and registers
it; by hand, `claude plugin uninstall jason@jason-cards -s user`, then `claude plugin marketplace remove jason-cards`,
take it off.

## Taking the business pack without the runtime

The business pack stands in this repository at [`skills/business`](business/README.md), and it is true whether or not
Jason is installed. A host's own skill tools can take it without the runtime: point it at this
repository's skills marketplace and install the skill pack `jason-business-skills`, or copy the directory into the place your host reads
skills from, as described above. There is no separate skills repository; the pack is read here, and `jason skills`
is what installs it for a person who runs Jason.
