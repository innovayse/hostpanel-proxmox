# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.1.0] - 2026-11-20

### Added

- Placement on clone: the settings `clone_storage`, `clone_pool`, `clone_target_node` and `clone_format` are sent as
  `storage`, `pool`, `target` and `format` on the clone of a create and of a rebuild. A setting left empty is not sent,
  so a plugin with none saved behaves as before. A server made on a target node is finished and driven on that node. The
  target is sent only when it differs from the template's node. A value that is not an id of its kind is a setting
  mistake that stops a create before anything changes and a rebuild before the delete.
- The setting `task_timeout_seconds` (30 to 3600, default 120) sets how long one call waits for a task or a lock, so an
  operator with large templates can raise it.

### Changed

- `minHostVersion` is 0.5.0 (it was 0.4.0). The plugin calls `IPanelTransport.CreateClient(PanelServerConnection)`,
  which needs SDK 3.7.0, and 0.5.0 is the first host release that ships it. On an older host the call failed with a
  missing method. A test pins the value.
- The transport and the sending code left the application layer. A factory in Infrastructure builds the client of a
  cluster behind a new port, and the entry point composes it. The provider no longer holds the transport or its own
  HTTP sender.
- The user for the root password is documented where it is named, and the README states which pieces of the contract
  are taken from the documentation and not yet seen on a cluster. The stale release checklist and the paragraph about
  the host are gone. The README now says how the token id and the secret are stored and why, and where plans belong.
- What the plugin remembers about a machine moved out of the Proxmox VE tags and description into the host's plugin
  store, keyed by the host's server id and the machine id: that a server is suspended, that a restart is due after a
  plan change or a password reset, and the intent of a rebuild (the size and the name of the old machine). The plugin
  takes the plugin store in its constructor, like the other virtual server plugins. A rebuild records its intent before
  the delete, so a retry always continues: it carries on an unfinished clone, or clones the template again when the
  machine is gone, with the recorded size and name, where it used to answer not found. A suspend, an unsuspend and a
  stop no longer write the tags of the machine.
- The only marks left on a machine are an ownership marker that carries the identity of the installation: the
  description `Managed by Hostpanel installation <id>, service <n>` (written at the clone, so a create that stopped
  half way is still recognised) and, once a machine is finished, the tag `hostpanel-<id>`. The identity is made once,
  at the first call, and kept in the plugin store. Two Hostpanel installations can now share one cluster, and a list
  shows only the machines of the installation that asks.
- A terminate clears the keys of the machine in the plugin store, after a delete and when the machine was gone
  already, so the keys do not pile up toward the store limit of 1000 keys.
- A rebuild lists the cluster once and no longer a second time for the image.
- A token that the platform rejects after the plugin set a mark in its store is an unfinished operation that the host
  retries, not a refusal.

### Removed

- A machine made by 1.0.x carries the old tags (`hostpanel`, `hostpanel-suspended`, `hostpanel-restart`) and the old
  description, and these are not read any more: such a machine is not recognised as the server of its service until it
  is described and tagged as above by hand, and a suspension kept in an old tag is lost.

## [1.0.1] - 2026-11-12

### Fixed

- A stop or a suspend by the client is final: it removes the restart tag, also from a server that is stopped already, so
  a later plan change or password reset never starts a server the client stopped. A suspend swaps the restart tag for
  the suspended tag in one write.
- A connection that breaks while the body of an answer is read is now an unreachable-cluster exception, like one that
  breaks while the request is sent, instead of the raw transport exception.

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.7.0, because it calls the new
  `IPanelTransport.CreateClient(PanelServerConnection)`.
- The client of a call is created for its server, so the operator's setting "accept a self signed certificate" now
  works for Proxmox VE, which installs with a self signed certificate. The README describes the setting instead of the
  old limit.
- The client uses `PluginHttp` of the SDK for the send, the bounded and timed read of the body and the check of the
  final host. The hand written body reader, connection fault wrapping and the test of a lost connection are gone. The
  wait for the headers and the read of the body each have a deadline of a minute, and an answer that does not come
  from the cluster's own scheme, host and port is not read.
- The cloud-init password and the token print as `SecretMask.Text` of the SDK, and the private mask constant is gone.
- Tests run the SDK checks `PluginHttpContract.AssertRedirectIsNotFollowedAsync` and the two
  `PanelTransportContract` self signed checks against a transport double, and cover that a call asks for the client
  of its server.

## [1.0.0] - 2026-11-12

### Added

- First release: the Proxmox VE virtual server plugin for Hostpanel, built on `Hostpanel.Sdk` 3.6.0. It creates
  servers by cloning a template, powers them on and off, restarts, suspends, unsuspends, rebuilds and deletes them,
  changes the plan, sets the root password, reads usage, lists images, plans and servers, and tests the connection.
- A rebuild records the size the machine had in the description of the new machine, so a retry of a rebuild that
  stopped carries the unfinished machine on with that size and does not delete it again. A rebuild that stops after
  the delete began ends as a typed exception that is logged with the machine id and the service id.
- A plan change or a password reset marks a running server with the tag `hostpanel-restart` while it is down, so a
  retry of a call that stopped half way starts the server again.
- A terminate of a server that is neither running nor stopped is refused with `Other` instead of throwing for ever.
- A cluster that gives no answer is reported with a fixed message that holds no address.
- The icon, cover and screenshots use the official Proxmox logo, unchanged apart from the editor metadata that was
  removed.
