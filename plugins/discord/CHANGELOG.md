# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as plain text to one
Discord channel by an incoming webhook, with the webhook's id and token from `Plugins:Config:discord` (`webhook_id` and
`token`) or the variables `DISCORD_WEBHOOK_ID` and `DISCORD_WEBHOOK_TOKEN`, and an optional binding `destination` that
names a second pair of keys. What it does not do, and why, is in [README.md](README.md).
