# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.3

Words only. The README's opening says what is proven: a notification sent through Pushover and received on a device. The answers to a wrong application token or user key and the other refusals follow Pushover's published reference and are tested against a stand-in.

## 1.1.2

Words only. The README's installation step gives the commands first (`jason plugin grant`, `jason plugin set-config` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting. "What it cannot do" names the case of an account with no active device: Pushover still accepts the message, so Jason records `delivered` with a receipt and nothing reaches a phone, which Pushover's own `users/validate` reports and the send does not. The plugin makes no validate call.

## 1.1.1

Words only. The README's check step says that `plugin_grants` does not name `Env` for `pushover` while the keys `token`
and `user` hold the token and the user key, in the settings file or `JASON_` variables: from Jason 0.52.5,
`jason plugin list --human` and `jason status` ask for no variable that stands in for a setting holding a value, since
the plugin reads the setting first. It said `Env` may be named then, and that this was expected.

## 1.1.0

The manifest declares the settings the plugin reads, under `config`: `token`, the application's token, and `user`, the
user or group key, two secrets it cannot send without, for which `PUSHOVER_TOKEN` and `PUSHOVER_USER` stand in. `jason
plugin list` says which are set and which are missing, and `jason plugin set-config pushover <key>` writes one. The
README names that verb beside the settings file, `jason notification name` for the channel, and `jason notification
test` where it said that no verb sends a test. Nothing the plugin does changes.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.3

Words only. The README says that an answer lost after Pushover queued the message is tried once more and may send the
pointer twice.

## 1.0.2

Words only. In the `capability_not_granted` row, "which is how the package stands right after it is installed" now belongs to "no host is granted", not to the other host.

## 1.0.1

Words only. The README no longer lists `http_host_not_allowed` among the outcomes: the manifest asks for one host, so a grant
of any other host is dropped when the package is loaded and the package stands with no host, which is
`capability_not_granted`, and that row now says so.

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, sent as the title and text of
one message to a Pushover user or group, with the application's token and the user's key from `Plugins:Config:pushover`
(`token`, `user`) or `PUSHOVER_TOKEN` and `PUSHOVER_USER`, in the body of the request. What it does not do, and why, is in
[README.md](README.md).
