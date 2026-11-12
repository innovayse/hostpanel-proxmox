# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.1] - 2026-11-12

### Fixed

- A stop or a suspend by the client is final: it removes the restart tag, also from a server that is stopped already, so
  a later plan change or password reset never starts a server the client stopped. A suspend swaps the restart tag for
  the suspended tag in one write.
- A connection that breaks while the body of an answer is read is now an unreachable-cluster exception, like one that
  breaks while the request is sent, instead of the raw transport exception.

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.7.0 and sets `minHostVersion` to 3.7.0, because it calls the new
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
