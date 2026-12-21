# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.2

Words only. The README's installation step gives the commands first (`jason plugin grant`, `jason plugin set-config` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting.

## 1.1.1

Words only. The README's check step says that `plugin_grants` does not name `Env` for `teams` while the key `url` holds
the flow's URL, in the settings file or a `JASON_` variable: from Jason 0.52.5, `jason plugin list --human` and
`jason status` ask for no variable that stands in for a setting holding a value, since the plugin reads the setting
first. It said `Env` may be named then, and that this was expected. For a channel named with a destination, `jason plugin list` and `jason status` still name the stand-in variable; the README says that is expected, and that granting it is needed only where the flow's URL is kept in the variable.

## 1.1.0

The manifest declares the setting the plugin reads, under `config`: `url`, the whole URL the flow gave, a secret it
cannot post without, for which `TEAMS_WEBHOOK_URL` stands in, and read for a named destination by the destination's
name alone, `{destination}`. `jason plugin list` says whether it is set, for the destination the channel is named with,
and `jason plugin set-config teams <key>` writes it.

A destination whose URL is not set, or holds what is not one, fails naming the setting, `url`, as the destination's,
and, where it is not set, saying that `jason plugin list` names it. 1.0.3 named the key, which for a named destination
is the destination's name, in the line every subscriber of the kind reads. The README names `jason plugin set-config`
beside the settings file, `jason notification name` for the channel, and `jason notification test` where it said that no
verb sends a test.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.3

Any 2xx from the flow's host is delivered. Only a 202 was before, and every other 2xx was `notification_unreachable` and
tried again, so a flow that answered 200 would have posted each pointer twice and recorded it as failed. A 202 is what the
template's flow answers and the one status Microsoft documents, for the Logic Apps Request trigger; no page gives the
status of the Teams trigger itself.

Words: the README's example URL, its grant line and the manifest's example host take the shape a flow's URL has today, a
host under `environment.api.powerplatform.com` with `:443` written out and an `sp` whose slashes are escaped; a test
holds that shape. Step 1 says to leave **Who can trigger the flow** at **Anyone**, and the 401 row names it as the likely cause, not a documented one. A
destination named `true` or `false` is said to be unusable, and an answer lost after the flow took the request, or a 408 or a 5xx after it, is said
to be tried once more and to post the card twice.

## 1.0.2

Words only. The README's check step says that a granted host that is not your flow's, the example host left in or a mistyped one, is not named under `plugin_grants` either, since Teams takes any granted host: compare the two by eye.

## 1.0.1

Words only. The refusal of a URL that holds a space or a `#` read "holds holds"; it now reads "holds has a space or a #".

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as an Adaptive Card
to a Microsoft Teams channel or chat by a Workflows flow, with the flow's whole URL from `Plugins:Config:teams:url` (or a
named destination) or `TEAMS_WEBHOOK_URL`. Proven against Microsoft's documentation only. What it does not do, and why,
is in [README.md](README.md).
