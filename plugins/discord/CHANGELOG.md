# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as plain text to one
Discord channel by an incoming webhook, with the webhook's id in the binding and its token from
`Plugins:Config:discord:token` or `DISCORD_WEBHOOK_TOKEN`. What it does not do, and why, is in [README.md](README.md).
