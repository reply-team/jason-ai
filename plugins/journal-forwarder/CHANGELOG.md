# Changelog

This package versions independently of the Jason runtime, under SemVer. It declares every journal kind a plugin may
subscribe to, so a version that adds a kind to its manifest is a new version of the package.

## 1.12.4

Words only. The README's "Beside another subscriber" says that a line one plugin of a shared chain failed still goes to the plugins after it, as Jason does from 0.54.0, and that a rewind brings it back to the one that failed. What the plugin does is unchanged.

## 1.12.3

The README gains a recipe, "Start an n8n workflow": the Webhook node, the grants and settings, what the workflow receives and what the recipe does not do. A second, "Add a row to a Google Sheet", gives two ways: n8n's Google Sheets node, where a row that fails is a failed line, and a script in the sheet, where it is not. The README's "Beside another subscriber" says the order of a shared chain as plugin-id order, alphabetical by the plugin's id, and no longer lists Jason's own packages, so a package added later leaves it true. What the plugin does is unchanged.

## 1.12.2

Words only. The README gives the commands first for the grants and the settings (`jason plugin grant` and `jason plugin set-config`), as the way that changes only its own entry of the settings file, and says that every block it shows holds keys to add inside the file's one `Plugins` object, never pasted in place of the file nor as a second `Plugins` key.

## 1.12.1

Words only. A new paragraph of the README, "Beside another subscriber", says that every plugin granted a kind shares that
kind's one chain and one position, in plugin-id order unless `Subscriptions:Order:<kind>` says otherwise, so that with
the HubSpot and Pipedrive plugins granted the same kind a failure of this plugin withholds the line from the Pipedrive
plugin, and a failure of the HubSpot plugin withholds it from this one, until the kind is rewound.

## 1.12.0

The manifest declares `plugin_config_updated`, which Jason 0.52.5 writes when `jason plugin set-config` gives a setting a
plugin's manifest declares a value or `jason plugin unset-config` takes it out, so a person can grant it. Nothing else
changes.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.11.0

The manifest declares the settings the plugin reads, under `config`: `url`, `token`, a secret, and `file`, for which
`JOURNAL_FORWARDER_URL`, `JOURNAL_FORWARDER_TOKEN` and `JOURNAL_FORWARDER_FILE` stand in. None is required alone, since a
receiver or a file will do. `jason plugin list` says which are set, and `jason plugin set-config journal-forwarder <key>`
writes one; the README names that verb beside the settings file. Nothing the plugin does changes.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.10.0

The manifest declares `notification_channel_named` and `notification_tested`, which Jason 0.52.5 writes when a
notification plugin is named as a channel by `jason notification name` and when one channel is sent a test by
`jason notification test`, so a person can grant them. Nothing else changes.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.9.0

The manifest declares `message_unsent_observed`, which Jason 0.51.0 writes when a read of a send the provider took for a
moment finds it failed or cancelled, or the last read of it after its moment still finds it waiting, so a person can
grant it. Nothing else changes.

Jason 0.51.0 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.8.0

The manifest declares `contacts_finished`, `contacts_continued`, `contacts_reopened` and `contacts_paused`, which Jason
0.50.0 writes when people's lines in a campaign are ended, continued, reopened or held at a reply, so a person can grant
them. Nothing else changes.

Jason 0.50.0 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.7.0

The manifest declares `notification_channel_updated`, which Jason 0.48.5 writes when one notification channel is turned
on or off by `jason notification enable` or `jason notification disable`, so a person can grant it. Nothing else changes.

Jason 0.48.5 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.6.0

The manifest declares `provider_send_observed`, which Jason 0.47.0 writes when an account's events report a message the
account sent in a provider campaign one of its campaigns runs, so a person can grant it. Nothing else changes.

Jason 0.47.0 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.5.0

The manifest declares `default_profile_updated`, which Jason 0.46.0 writes when the configured default execution profile
is named or taken away by `jason profile set-default` or `jason profile unset-default`, so a person can grant it. Nothing
else changes.

Jason 0.46.0 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.4.0

The manifest declares `message_bounce_observed`, which Jason 0.43.0 writes when a read of a send finds the message came
back as a bounce, and `global_routes_updated` and `plugin_grants_updated`, which Jason 0.42.0 writes when a global route
or a plugin's grants change and which 0.43.0 makes subscribable, so a person can grant them. Nothing else changes.

Jason 0.43.0 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.3.0

The manifest declares the five kinds Jason 0.36.0 writes about a campaign's audience: `audience_reserve_low` and
`audience_reserve_recovered`, about its reserve of untouched people, and `audience_people_landed`,
`audience_search_ended` and `audience_search_held`, about the searches it is filled by, so a person can grant them.
Nothing else changes.

Jason 0.36.0 or newer: an earlier runtime rejects the reload, as every package problem does, over a kind it does not write.

## 1.2.0

A line can go to a file, beside the receiver or instead of it. The manifest asks for `capabilities.files`, so this asks for
more than 1.1.0 did, and names no place: a person grants the directories under `Plugins:Grants:journal-forwarder:Files`. The
plugin reads the key `file` under `Plugins:Config:journal-forwarder` first and `JOURNAL_FORWARDER_FILE` where it says
nothing; the line in the file is the POST's body, one JSON object per line. A file goes first, and a disk that refuses the
line still leaves the POST, after which the handler ends with the disk's failure. Nothing changes for a package that names
a URL and no file.

`forwarder_url_missing` is now `forwarder_receiver_missing`, since a URL is no longer the only receiver: neither a URL nor a
file is named.

Jason 0.32.0 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new word.

## 1.1.0

A receiver on another host no longer asks for an edit of the package. The manifest says `any_granted_host: true`, so a
host a person names in `Plugins:Grants:journal-forwarder:Http` is honoured, while `*` still means `localhost:8787` alone;
this asks for more than 1.0.1 did. The plugin reads the keys `url` and `token` under `Plugins:Config:journal-forwarder`
first, and `JOURNAL_FORWARDER_URL` and `JOURNAL_FORWARDER_TOKEN` where they say nothing. The failure codes are unchanged.
A copy edited under an earlier version stays the person's: `jason plugin install journal-forwarder --replace` puts the
release's package in its place, and the host and the URL then go in the settings as the README says.

Jason 0.31.0 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new word.

## 1.0.1

The package is published with every release of Jason from 0.30.0 on, as `jason-plugin-journal-forwarder.zip`, and the
README installs it with `jason plugin install journal-forwarder` rather than a copy out of a checkout. A receiver on
another host is an edit of the installed copy's `plugin.yaml`, after which the copy is the person's own: the README says
that `jason update` leaves it and says it differs, that `jason status` reports it as behind once a later version is
published and names the `--replace` that discards the edit, that a later version is theirs to apply, and that
`--replace` discards the edit. The plugin's code and manifest are otherwise unchanged.

## 1.0.0

First release. Performs the subscription contract `subscription.handle` version 1: each journal line of a kind the
person granted is POSTed as JSON to the URL in `JOURNAL_FORWARDER_URL`, with a bearer token from
`JOURNAL_FORWARDER_TOKEN` where the receiver needs one, and the envelope it was handed is answered unchanged. What it
does not do, and why, is in [README.md](README.md).
