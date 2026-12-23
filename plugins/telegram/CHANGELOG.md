# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.2

Words only. The README's installation step gives the commands first (`jason plugin grant`, `jason plugin set-config` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting.

## 1.1.1

Words only. The README's check step says that `plugin_grants` does not name `Env` for `telegram` while the key `token`
holds the token, in the settings file or a `JASON_` variable: from Jason 0.52.5, `jason plugin list --human` and
`jason status` ask for no variable that stands in for a setting holding a value, since the plugin reads the setting
first. It said `Env` may be named then, and that this was expected.

## 1.1.0

The manifest declares the setting the plugin reads, under `config`: `token`, the bot token, a secret it cannot send
without, for which `TELEGRAM_BOT_TOKEN` stands in. `jason plugin list` says whether it is set, and `jason plugin
set-config telegram token` writes it. The README names that verb beside the settings file, `jason notification name` for
the channel, and `jason notification test` where it said that no verb sends a test. Nothing the plugin does changes.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.3

Words only. The README says a chat id needs the package's 1.0.1 or later, where it named 1.0.1 alone as the version Jason
0.52.5 publishes, and that an update to Jason 0.52.5 places 1.0.3.

## 1.0.2

Words only. The README now says that a number is sent as JavaScript writes it, so `1e5` reaches the chat `100000`, where it
said that anything but an id or an `@name` is refused.

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.1

A chat id written in `settings.json` is sent. That file is read through a string store that turns an id back into a
number, quoted or not, and 1.0.0's binding schema took text only, so every notification to a chat named by its id ended
`not_attempted` `binding_invalid` (`/chat type`) and nothing was sent; an `@name` was. The schema now takes the id as a
number too, within the range Telegram documents for a chat id (at most 52 significant bits), and the plugin sends the
chat as text, which the Bot API's `chat_id` takes as well as an integer.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, sent as plain text to one
Telegram chat by a bot, with the bot's token from `Plugins:Config:telegram` or `TELEGRAM_BOT_TOKEN`. What it does not do,
and why, is in [README.md](README.md).
