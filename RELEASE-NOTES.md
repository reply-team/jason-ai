<!--
What one release says of itself. The release workflow puts everything below its title into the release's body,
after the template's opening paragraph, with {{version}} filled in as the template's is; this comment is dropped,
so it is the only comment the file holds.

The shape: the title is `# Jason <version>`, then only these sections, each at most once:
`## What is new since <version>`, `## Fixed since <version>`, `## Upgrading from <version>` and `## Known issues`.
What is below this comment is the body of a public release, read on the release page and in the mail that announces
it: a link in it is an address into the public repository or the product's own, never a relative one.

After a release this file still names it: the version pull request leaves it as it is, and the next release rewrites
it. That is safe because a tag is checked before anything is built: a tag whose file is missing, untitled or names
another version stops the release there, so notes written for one release can never ship with another. The
button's run carries the template alone in that case, and says so. A candidate's tag needs the file to name the
candidate: v1.0.0-rc.1 reads `# Jason 1.0.0-rc.1`.

While a release's notes are not yet written, the file names its version with `-unwritten`, as
`# Jason <version>-unwritten`, which no tag carries, so a placeholder can never ship; whoever writes the notes
replaces the title and the body together.
-->

# Jason 0.54.0-rc.5

Jason 0.54.0 brings eight new plugins, from finding people to writing from your own Gmail mailbox. It holds everything 0.53.4 does, which
[that release's notes](https://github.com/reply-team/jason-ai/blob/v0.53.4/RELEASE-NOTES.md) tell.

## What is new since 0.53.4

- **A Hunter plugin finds the people for a campaign.** You give the web domains of the companies, and
  [Hunter](https://hunter.io) gives the people it knows there with their work email addresses, by department, seniority, job
  title or how sure the address is. A preview counts them for free, and Jason asks you before a search spends anything,
  unless you gave that audience an allowance. A search spends your own Hunter credits: 1 credit for every 10 addresses returned, rounded up for each company, so
  one person at each of 50 companies costs up to 50; from January 12, 2027 Hunter charges 1 credit an address for a search
  filtered by seniority, job title or verification status. `jason plugin install hunter` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/hunter/README.md) gives the key, the grant
  and the route, which is set on the command line.
- **An Attio plugin writes down what Jason did on the person in your CRM.** For each message Jason sent, each reply and
  the verdict on it, each bounce and each opt-out, it adds one note to the person in [Attio](https://attio.com), found by
  email address: facts and the verdict, never a reply's text. It changes and deletes nothing there. Two settings are off
  until you turn them on, and act only for a message Jason sent: `create_persons` creates a person Attio does not hold, and
  `list` adds the person to a list you name. When a person is created, Attio by itself makes or matches a company from the
  address's domain.
  `jason plugin install attio` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/attio/README.md) gives the token, its
  scopes and the grants.
- **A Notion plugin keeps a database of the people who answered well.** A positive reply or a booked meeting makes one page
  for the person in a [Notion](https://www.notion.com) database you name, found by email address, and each verdict on their
  replies and an opt-out is a comment on that page: facts and the verdict, never a reply's text. It edits nothing, so after a
  page is made only its comments grow: the name, the address, the company and the job title on it stay as they were, and no
  column says where the conversation stands. `jason plugin install notion` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/notion/README.md) gives the one property the
  database needs, the connection's capabilities, its token and the grants.
- **A People Data Labs plugin finds people by who they are.** You give job titles, seniority, companies, industries, company
  sizes or places, and [People Data Labs](https://www.peopledatalabs.com) gives the people who match, to land as a campaign's
  audience once you approve the search. A search spends your own credits, one for each person it returns and never more than
  the count you approved; people over the limit for one company are paid for and left out. There is no preview, since People
  Data Labs charges for a count. Its free plan gives no email addresses: an ordinary search on it stops after one credit and
  says so. `jason plugin install people-data-labs` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/people-data-labs/README.md) gives the key,
  the grant and the route, which is set on the command line.
- **A Matrix plugin posts Jason's notifications to a room.** It posts the same short pointer the other channels get, how many
  things wait for you and where to look, to one [Matrix](https://matrix.org) room, on matrix.org or on a homeserver you
  grant. The room must be unencrypted: the plugin asks before each message and posts nothing to an encrypted one. It works
  with a homeserver that runs Synapse or Dendrite, and not with one that runs Tuwunel or Continuwuity. When the homeserver's
  answer is lost, the same pointer may show twice. `jason plugin install matrix` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/matrix/README.md) gives the account, the
  access token, the room's id and the grant.
- **A Salesforce plugin logs what Jason did as tasks in your CRM.** Each message Jason sent, each reply and the verdict on it,
  each bounce and each opt-out becomes one completed task on the person's contact in
  [Salesforce](https://www.salesforce.com), or on their open lead: facts only, never a reply's text. It changes no field you
  set, deletes nothing, and creates a missing lead only where you turn that on. The sign-in stays in the Salesforce CLI,
  `sf` 2.136.8 or later, which on Windows is installed with npm; your org's edition must allow the API.
  `jason plugin install salesforce` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/salesforce/README.md) gives the sign-in, what
  granting `sf` allows, the settings and the grants.
- **An Apollo plugin finds people and their work email addresses.** You give job titles, seniority, places, companies,
  industries or company sizes, and [Apollo](https://www.apollo.io) gives the people who match, to land as a campaign's
  audience once you approve the search. Counting them first is free. A search spends your own Apollo credits, one for each
  person whose details it gets and never for more people than the count you approved. Every Apollo plan includes the API; a
  free account has to be registered with a work email address. One search takes about 500 people at most, about 200 on a
  free plan, and it takes no phone numbers. `jason plugin install apollo` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/apollo/README.md) gives the key, the grant
  and the route, which is set on the command line.
- **A Gmail plugin sends from your own mailbox.** Jason's letters go one at a time from your Gmail or Google Workspace mailbox,
  each on your approval, and a follow-up goes into the thread of the letter it follows. Jason notices the answers to them by
  itself, reads them and can answer them, and reads no letter outside these conversations. It needs a Google app password, which takes 2-Step
  Verification and stands as plain text in Jason's settings, and a `curl` with SMTP and IMAP. A letter that could not be
  delivered and an answer in Spam are not noticed. `jason plugin install gmail` installs it, and
  [its README](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/gmail/README.md) gives the settings, the grant
  and the routes.
- **The cards answer for the agent in front of you.** Under a Start card the sign-in and account buttons use the Reply account
  that agent sends through, and the line above them names it. Asked which agents you have, the Agents card's answer names
  the agent with the most people.
  [Jason's cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).
- **A mended account is read again by itself.** Where a provider refused an account's password or sign-in, Jason looks for
  answers there again about a minute after you change a setting or a grant of its plugin, and within the events cadence, ten
  minutes unless set otherwise, once anything else goes through on that account.
  [Events](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/events.md).
- **One plugin's failure no longer keeps a journal line from the others.** Where several plugins are told the same kind of
  facts, say HubSpot and the journal forwarder, a line one of them fails on for good still goes to the ones after it, and
  the journal says each failure in a `subscription_failed` line of its own. While Jason tries a passing failure again, the
  plugins after it still wait.
- **The journal forwarder's README shows how to start an n8n workflow and fill a Google Sheet.** A Webhook node takes each line Jason writes
  of the kinds you grant; a row in a sheet comes through n8n or through a script in the sheet.

## Upgrading from 0.53.4

- **The database does not change.**
- **The Reply plugin package moves to 0.22.2,** in place of 0.22.1. Jason Desktop's first start of 0.54.0 places it,
  however that version came, and so does `jason update apply`; where neither has run, `jason plugin update` does. A
  Reply package edited on this machine is left as it is, until `jason plugin install reply --replace` puts 0.22.2 in its
  place and drops your edit.
- **Lines an earlier Jason kept from a plugin do not come by themselves.** Where a plugin before it had failed, hand them
  again with `jason subscription rewind --kind <kind> --line <jrn_id> --actor human:<Your name>`; every plugin told that
  kind gets them again. A subscriber you wrote that reads what an earlier plugin put in the envelope has to allow for it
  missing: that plugin may have failed.
