# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.1

Words only. The README's installation step gives the commands first (`jason plugin grant`, `jason plugin set-config` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting.

## 1.1.0

The manifest declares the setting the plugin reads, under `config`: `token`, the bot token, a secret it cannot send
without, for which `SLACK_BOT_TOKEN` stands in. `jason plugin list` says whether it is set, and `jason plugin set-config
slack token` writes it. The README names that verb beside the settings file, `jason notification name` for the channel,
and `jason notification test`. Nothing the plugin does changes.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.1

A channel name of digits only, written in `settings.json`, is posted to. That file is read through a string store that
turns such a name back into a number, quoted or not, and the binding schema took text only, so every notification to it
ended `not_attempted` `binding_invalid` (`/channel type`) and nothing was sent. The schema now takes the channel as a
number too, while a number holds it exactly, and the plugin sends it as text, which `chat.postMessage` takes. A channel
written as an id or a name with a letter in it is sent exactly as before. A name the file reads as another number, such as
`1e5` or `2.0`, reaches the channel of that number's digits (`100000`, `2`), which the plugin cannot tell from the name
written; the README says to write such a channel by its id.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as plain text to one
Slack channel with `chat.postMessage`, with a bot token from `Plugins:Config:slack:token` or `SLACK_BOT_TOKEN`. What it does not do,
and why, is in [README.md](README.md).
