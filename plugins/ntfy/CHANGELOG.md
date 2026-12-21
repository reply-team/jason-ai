# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.1

Words only. The README's installation step gives the commands first (`jason plugin grant` and `jason notification name`), as the way that changes only its own entry of the settings file, and says that the settings block it shows holds keys to add inside the file's one `Notifications` and `Plugins` objects, never pasted in place of the file nor as a second `Plugins` key. A new paragraph, "When the first one comes", says that nothing is sent in the first minute after the runtime starts, that a burst of waiting things is sent only after about 60 quiet seconds, that after a notification that reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default, and that `jason notification test` checks the channel at once, without waiting.

## 1.1.0

The manifest says the plugin reads no setting, `config: []`: the topic and the server are the binding's, and a server's
token is the granted variable `NTFY_TOKEN` alone, so `jason plugin list` names none as missing.

A server that did not answer is said as such, with the operating system's reason and without the address it names, the
binding's `server`: a failure's message names no value of the binding, since its line reaches every subscriber of its
kind. 1.0.6 passed the address on. The README says so, and names `jason notification test` where it said that no verb
sends a test.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.6

Words only. The README says that a topic of digits and one `e` is better given a letter that is not `e`, and that the
topics `true` and `false` are not usable, since the settings file reads them back as booleans.

## 1.0.5

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.4

A topic of digits only, written in `settings.json`, is published to. That file is read through a string store that turns
such a topic back into a number, quoted or not, and the binding schema took text only, so every notification to it ended
`not_attempted` `binding_invalid` (`/topic type`) and nothing was sent. The schema now takes the topic as a number too,
while a number holds it exactly, and the plugin sends the topic as text, which ntfy's JSON publishing takes.

## 1.0.3

A server of your own no longer needs an edit of the package: the manifest says `capabilities.http.any_granted_host: true`,
so you grant your host under `Plugins:Grants:ntfy:Http` and name it in the binding's `server`, and the package stays the
one a release published, which `jason update` moves on. `any_granted_host` needs Jason 0.31.0 or newer. An edited copy of
an earlier version reads as behind this one, and `jason plugin install ntfy --replace` drops the edit; the host granted by
name and the binding it already has are all it needs. The README leads with `jason plugin install ntfy`, since releases
publish the package from 0.32.0 on, and says that a failure's detail names an unreachable server by its address.

## 1.0.2

The README says what a pointer may carry by pointing at the delivery contract, `notification.send`, and says in
place which environment a runtime started at logon reads, rather than pointing at pages this repository does not
publish. What the package does is unchanged; the version moves because the package's content digest covers its
README.

## 1.0.1

The README and the manifest's description no longer restate what the runtime makes a pointer from. The README says
nothing else about the work travels and points at docs/notifications.md, which says exactly what a pointer may carry, now that a pointer may also say that
protective actions failed and name up to three campaigns by public id. What the package does is unchanged; the version
moves because the package's content digest covers its README and its manifest.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, published as JSON to an
ntfy server's root, with a bearer token from `NTFY_TOKEN` where the server needs one. What it does not do, and why, is
in [README.md](README.md).
