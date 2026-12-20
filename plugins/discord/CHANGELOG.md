# Changelog

This package versions independently of the Jason runtime, under SemVer.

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
