# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.3

Words only. The README's opening says what is proven: a notification sent through Resend and received in the inbox. The answers to a wrong API key and the other refusals follow Resend's published reference and are tested against a stand-in.

## 1.1.2

Words only. The README's installation step gives the commands first (`jason plugin grant`, `jason plugin set-config` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting.

## 1.1.1

Words only. The README's check step says that `plugin_grants` does not name `Env` for `resend-email` while the keys
`api_key`, `from` and `to` hold the key and the addresses, in the settings file or `JASON_` variables: from Jason
0.52.5, `jason plugin list --human` and `jason status` ask for no variable that stands in for a setting holding a value,
since the plugin reads the setting first. It said `Env` may be named then, and that this was expected. For a channel named with a destination, `jason plugin list` and `jason status` still name the stand-in variable; the README says that is expected, and that granting it is needed only where the key or an address is kept in the variable.

## 1.1.0

The manifest declares the settings the plugin reads, under `config`: `api_key`, a secret, `from` and `to`, all three
needed to send, for which `RESEND_API_KEY`, `RESEND_FROM` and `RESEND_TO` stand in, and `to` read for a named destination
as `{destination}_to`. `jason plugin list` says which are set and which are missing, for the destination the channel is
named with, and `jason plugin set-config resend-email <key>` writes one.

A destination whose recipient is not set fails naming the setting, `to`, as the destination's, and saying that `jason
plugin list` names it. 1.0.2 named the key built from the destination's name, which put the name in the line every
subscriber of the kind reads. The README names `jason plugin set-config` beside the settings file, `jason notification
name` for the channel, and `jason notification test` where it said that no verb sends a test.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.2

Words only. The README names the recipient with `"Enabled": true`, as the notifications page does for a plugin that needs
no binding, where it wrote an empty `"Binding": {}`, which the settings file reads as no binding and which delivered the
same. It says that the `Idempotency-Key` keeps the runtime's own retry from sending the email twice and nothing beyond
it: a runtime that stops while it sends is followed by one that sends the pointer as a new notification, under a new key.

## 1.0.1

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, sent as a plain-text email
through Resend's Send Email, with the API key, the sender and the recipient from `Plugins:Config:resend-email` or the
variables `RESEND_API_KEY`, `RESEND_FROM` and `RESEND_TO`, and the package's id, the destination's name and the notification's id as the idempotency key. What it does
not do, and why, is in [README.md](README.md).
