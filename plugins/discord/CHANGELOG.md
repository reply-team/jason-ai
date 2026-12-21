# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.3

Words only. The README's opening says what is proven: a notification sent through Discord and received in the channel. The answers to a wrong webhook token and the other refusals follow Discord's published reference and are tested against a stand-in.

## 1.1.2

Words only. The README's installation step gives the commands first (`jason plugin grant`, `jason plugin set-config` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting.

## 1.1.1

Words only. The README's check step says that `plugin_grants` does not name `Env` for `discord` while the keys
`webhook_id` and `token` hold the id and the token, in the settings file or `JASON_` variables: from Jason 0.52.5,
`jason plugin list --human` and `jason status` ask for no variable that stands in for a setting holding a value, since
the plugin reads the setting first. It said `Env` may be named then, and that this was expected. For a channel named with a destination, `jason plugin list` and `jason status` still name the stand-in variable; the README says that is expected, and that granting it is needed only where the token is kept in the variable.

## 1.1.0

The manifest declares the settings the plugin reads, under `config`: `webhook_id` and `token`, the secret one, both
needed to post, for which `DISCORD_WEBHOOK_ID` and `DISCORD_WEBHOOK_TOKEN` stand in, and each read for a named
destination as `{destination}_webhook_id` and `{destination}_token`. `jason plugin list` says which are set and which are
missing, for the destination the channel is named with, and `jason plugin set-config discord <key>` writes one.

A destination whose id or token is not set fails naming the setting, `webhook_id` or `token`, as the destination's, and
saying that `jason plugin list` names it. 1.0.4 named the key built from the destination's name, which put the name in
the line every subscriber of the kind reads. The `User-Agent` carries the new version. The README names `jason plugin
set-config` beside the settings file, `jason notification name` for the channel, and `jason notification test` where it
said that no verb sends a test.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.4

Words only, and the `User-Agent`'s version with them. The README names the channel with `"Enabled": true`, as the
notifications page does for a plugin that needs no binding, where it wrote an empty `"Binding": {}`, which the settings
file reads as no binding and which delivered the same. It says that a destination named `true` or `false` is not usable,
and that an answer lost after Discord took the message is tried once more and may post the pointer twice.

## 1.0.3

Words only. In the `capability_not_granted` row, "which is how it stands right after the install" now belongs to "no host is granted", not to the other host.

## 1.0.2

Words only. The README no longer lists `http_host_not_allowed` among the outcomes: the manifest asks for one host, so a grant
of any other host is dropped when the package is loaded and the package stands with no host, which is
`capability_not_granted`, and that row now says so.

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.1

Performs the same delivery contract, with the webhook's id and token both read from `Plugins:Config:discord` (`webhook_id`
and `token`) or the variables `DISCORD_WEBHOOK_ID` and `DISCORD_WEBHOOK_TOKEN`, and an optional binding `destination` that
names a second pair of keys, in place of 1.0.0's id in the binding: a settings file reads a string of digits back as a
number, which at the id's length cannot hold it exactly, so an id could never reach a binding as the string its schema
asks for. A binding that names a `webhook` is no longer accepted. No release has published 1.0.0, so no installed copy
holds it, and its line stays on the digest list as the version the package had before this one.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as plain text to one
Discord channel by an incoming webhook, with the webhook's id in the binding and its token from
`Plugins:Config:discord:token` or `DISCORD_WEBHOOK_TOKEN`. What it does not do, and why, is in [README.md](README.md).
