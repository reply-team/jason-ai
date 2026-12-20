# Changelog

This package versions independently of the Jason runtime, under SemVer.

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
