# Changelog

This package versions independently of the Jason runtime, under SemVer.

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
