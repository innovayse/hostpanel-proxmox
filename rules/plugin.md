# The plugin

> **Required:** every member documented, every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md) · [testing.md](testing.md)

This repository holds one Hostpanel virtual server plugin for Proxmox VE, published by Innovayse. The plugin
contract is the `Hostpanel.Sdk` NuGet package, pinned to one released version in `Directory.Packages.props`. Move the pin
deliberately, with a `CHANGELOG.md` entry.

## Layout

```
src/Innovayse.Hostpanel.Plugins.Proxmox/
  plugin.json                  the manifest the host reads
  Domain/                      pure rules and value types: names, plans, sizes, tags, task states, power states
    Enums/                     the enums, with explicit values
    Exceptions/                the two outcomes of Proxmox VE that the entry point turns into an answer or lets the host retry
  Application/                 the entry point (ProxmoxVirtualServerProvider) and the behaviour it orchestrates
    Interfaces/                ports: the calls the plugin makes to Proxmox VE, as IProxmoxApi
  Infrastructure/              everything that touches the outside world
    Configuration/             the server address and token, endpoint paths, field and setting names
    Dtos/                      Proxmox VE's JSON shapes, mapped to Domain types before they leave
    Exceptions/                typed Proxmox VE failures
tests/Innovayse.Hostpanel.Plugins.Proxmox.Tests/   mirrors src/, plus Architecture/ and Support/
```

Dependencies point inward only: Infrastructure may use Application and Domain, Application may use Domain, Domain uses
nothing of ours. The entry point is the one Application class allowed to build the Infrastructure client, because the host
creates the plugin and the plugin has to compose itself. `Architecture/LayerDependencyTests` enforces this.

## The manifest (`plugin.json`)

- `id` is the plugin id: lower case, digits and single hyphens, never changed after release.
- `author` is `Innovayse`. `type` is `Provisioning`. `capabilities` lists `virtualServer` and `virtualServerList`. `serverModules` lists the module
  ids the plugin serves.
- `entryPoint` is the full name of the provider class and must be updated if the class moves.
- `version` equals `<Version>` in the project file and the release tag, without the `v`.

## What a plugin may and may not do

- **Never carry the host's assemblies.** The SDK is referenced with `ExcludeAssets="runtime"`: the host already loads it.
- **Reach Proxmox VE only through `IPanelTransport`.** The plugin never creates its own `HttpClient`.
- **Never log or report a token secret, a root password or a Proxmox VE response body.**
- **Refusals, missing servers and unsupported operations are outcomes**, never exceptions. Throw only when the result is
  unknown (an unexpected status, a task that failed or ran out of time), so the host retries. A refusal is final and is never
  worked out from text that echoes what the caller sent.
- **Every operation is idempotent**, as the SDK contract states.
- **No external product names, internal system names or real server data** in code, comments, fixtures or documentation.

## Signing and release

An uploaded package carries a detached Ed25519 signature, `plugin.sig`, at its root, made by the release workflow in the
protected `release` environment. The private key never enters this repository.

1. Bump `<Version>` in the project file, `version` in `plugin.json`, and add a `CHANGELOG.md` section headed `## [X.Y.Z]`
   with at least 10 characters of notes.
2. Merge to `main`; `ci.yml` must be green.
3. Push the tag `vX.Y.Z`. `release.yml` verifies the versions, builds and tests, then stops at the `release` environment,
   signs the package and uploads it to the plugin marketplace.
