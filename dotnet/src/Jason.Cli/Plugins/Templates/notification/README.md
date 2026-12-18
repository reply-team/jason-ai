# My notification plugin for Jason

The folder and the manifest's `id` carry this plugin's id, `yourname-notification`. The name, the description and the `homepage` in `plugin.yaml`, and this README, are placeholders: replace them with your own before you submit the plugin.

One sentence: what it does and for which product.

## What it does

It implements the delivery contract notification.send: what it sends, where, and what leaves the computer Jason runs on.

## What it asks for

- **Hosts:** `api.example.com`
- **Variables:** the token's variable, set by you and never written into the package

## Installing it

Copy this folder into Jason's plugins directory, named `yourname-notification` as the manifest's id, then load it:

```sh
jason plugin validate <the folder>
jason plugin reload
jason plugin list --human
```

`jason plugin list --human` names each capability it asks for with the `jason plugin grant` command that grants it.

## Settings

The binding or the settings that name it, with an example.

## Every outcome it reports

Each failure code, its class, and what a person does about it.

## License

MIT
