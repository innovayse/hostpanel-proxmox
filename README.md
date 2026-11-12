# Hostpanel Proxmox VE plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A virtual server plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs QEMU servers on a Proxmox VE
cluster. It is owned and published by Innovayse. It is an external plugin: a separate .NET class library that
references only the published `Hostpanel.Sdk` package and implements `IVirtualServerPlugin` and
`IVirtualServerListPlugin`.

- Plugin id: `proxmox`, type `Provisioning`, capabilities `virtualServer` and `virtualServerList`, server module
  `proxmox`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.7.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

One plugin instance serves every cluster. The host sends the server with each call, and the plugin keeps no state. All
requests go through the host's `IPanelTransport`; the plugin never creates its own `HttpClient`.

A server is a QEMU machine **cloned from a template**. Its provisioning reference is the machine's numeric id (VMID).
The image of a server is a template, the plan comes from the plugin's own settings (see below).

- **Create** (`POST nodes/{node}/qemu/{template}/clone`, then resize, config, start): keyed on the name. The clone
  carries a description naming the service. Several machines can hold the name; the one with that description is the
  earlier attempt and is answered `AlreadyApplied` with its id. When no machine under the name has it, the create is
  `Refused` with `NameInvalid`. A create that stopped half way is carried on by its retry: the managed tag (`hostpanel`)
  is written last and says the create is complete.
- **Start, stop** (`status/start`, `status/shutdown`): the state is read first. A stop is a graceful shutdown that the
  platform turns into a power off after 30 seconds. A suspended server is not started (`Refused`, `AccessDenied`). A
  stop is final: it also removes the tag `hostpanel-restart`, on a stopped server as well, so a plan change or a
  password reset that follows never starts a server the client stopped.
- **Reboot** (`status/reboot`): every call restarts. A stopped server is refused (`Other`).
- **Suspend, unsuspend** (tag `hostpanel-suspended` and a shutdown): Proxmox VE has no suspension. The tag goes on first
  and the machine is powered off after, so a retry finishes a half done suspend. The same write takes the tag
  `hostpanel-restart` off, because a suspension is final like a stop.
- **Terminate** (shutdown, then `DELETE nodes/{node}/qemu/{id}` with `purge`): a machine that is gone, or that was made
  for another service, is `AlreadyApplied`. A machine that is neither running nor stopped is `Refused` with `Other`.
- **Rebuild** (delete, then clone again under the same id, name and description): Proxmox VE cannot reinstall in place.
  The size the machine had is kept, and the new machine's description records it from the moment it is cloned. A retry
  of a rebuild that stopped carries an unfinished new machine on with that size. See the limits.
- **Change plan** (resize, config): a disk only grows. A running server is shut down and started again to change
  processors and memory; it carries the tag `hostpanel-restart` while it is down, and a retry of a call that stopped
  half way starts it.
- **Root password** (`cipassword` on the cloud-init drive, restart): applied for the user `root`. The requested
  password is applied, so no generated password is returned. A running server is restarted with the same
  `hostpanel-restart` tag as a plan change.
- **Console**: not supported. See the limits.
- **Usage** (`status/current`): state, processor load, memory in use and limit, disk size. Traffic is not reported.
- **Images** (`cluster/resources?type=vm`): the templates. The image id is the template's VMID.
- **Plans**: the `plans` setting. No call to the platform.
- **List servers** (`cluster/resources?type=vm`): only machines tagged `hostpanel`, in pages of 50 in VMID order, the
  cursor is the last VMID. The plan name is given when exactly one plan fits the machine.
- **Test connection** (`version`, `cluster/resources`): never throws for a cluster that cannot be reached. A server
  saved without SSL, without a token or with a bad token id is `NotConfigured`; every other operation has no such
  reason, so for that server they answer `Refused` with `AccessDenied` and send nothing.

Every wait for a task or a lock is bounded (2 second pauses, 120 seconds): when the time is up the call throws and the
host retries. A create carries on from the machine it finds. A rebuild carries on an unfinished new machine, but a
rebuild whose delete had begun ends as a rebuild-incomplete exception that is logged with the machine id and the
service id.

A refusal is only a clear final answer: a rejected token (HTTP 401 or 403) before the call changed anything, a plan, an
image, a name or a password the plugin can judge itself, or a state it read from structured data. A token that is
rejected after the call made its first change is an exception, not a refusal, because part of the work is done. Any
other status, an answer that is not the API, a task that ends badly, a cluster that gives no answer and a timeout throw,
so the host retries. The platform's sentences are never read, returned or logged, so a refusal is never worked out from
text that echoes what the caller sent. The token secret, root passwords and addresses never appear in a log line, an
exception or a result: a cluster that gives no answer is reported as an unreachable-cluster exception that names the
call only, and the transport's own text, which can hold the address, is dropped. That holds when the connection breaks
while the body of an answer is read, too. An answer is read up to 4 MiB; a larger one, declared or not, throws.

A machine in a state other than running or stopped (paused, being moved) is refused with `Other` by start, stop,
reboot, suspend and terminate. The operations that have to stop it first (rebuild, a plan change, a password reset)
throw until it is running or stopped again. A plans setting that is malformed throws a setting exception on every call
that reads it: no retry helps until an administrator corrects it.

## Credentials

The host server record supplies the full API token id in its **user name** (`user@realm!tokenid`) and the secret in its
**API token**. The header sent is `Authorization: PVEAPIToken=user@realm!tokenid=secret`. Leave the port empty for
8006. A server saved without SSL is not called, because the token would travel in clear text.

Create the token in Datacenter, Permissions, API Tokens. A token with privilege separation needs, on `/` or on the
pools and nodes in use: `VM.Audit`, `VM.Clone`, `VM.Allocate`, `VM.Config.CPU`, `VM.Config.Memory`, `VM.Config.Disk`,
`VM.Config.Options`, `VM.Config.Cloudinit`, `VM.PowerMgmt`, `Datastore.AllocateSpace` and `Sys.Audit`.

## Preparing a template

A template is an image. Make it from a machine with a cloud-init drive, the guest agent and a boot disk (for example
`scsi0`) that is listed in its boot order, then convert it to a template. The plugin sets processors, memory, the disk
size, the cloud-init user `root`, the root password and an optional public key on the clone. Give the template a name:
it is the image name the admin sees.

## Settings

- `plans` (textarea, required): one plan per line, as `name, cores, memory in MiB, disk in GiB`. Proxmox VE has no
  plans, so these are the sizes a product can select. A malformed line is a mistake in the settings: it is never
  skipped, and what needs the plans throws.

## Limits

- **Rebuild has a window.** The machine is deleted and cloned again. The new machine's description records the size the
  old one had, so a retry that finds an unfinished new machine gives it that size and does not delete it again. Nothing
  on the platform records the size, or that a rebuild was running, in the time between the end of the delete and the
  clone. If the plugin stops there, or the answer of the delete is lost, the retry finds nothing under the reference and
  answers `NotFound`; the exception of the failed call and its log line are the only trace. The disk is erased by a
  rebuild anyway; the service record needs repair.
- **The clone is made on the template's node**, so a rebuild or a create puts the machine there. Spread over nodes by
  keeping a template on each node and choosing it as the image.
- **The disk only grows.** A plan with a smaller disk changes processors and memory and leaves the disk.
- **No address in the create answer.** The IP address is not known until the guest has started, so `IpAddress` is
  empty.
- **Names** are one host name label: letters, digits and hyphens, at most 63 characters.
- **Two Hostpanel installations must not share one cluster**, because ownership is the description
  `Managed by Hostpanel, service N` and a service id is only unique within one installation.

## Assumptions to verify against a real Proxmox VE

The tests run against a fake cluster written from the Proxmox VE API documentation, not against a real one. Check these
on a test cluster before the first release:

- `GET cluster/resources?type=vm` lists `vmid`, `node`, `name`, `status`, `template`, `maxcpu`, `maxmem`, `maxdisk` and
  `tags` for every QEMU machine. If `tags` is missing from this list, the listing cannot show a suspended server as
  suspended.
- `GET .../config` answers `description`, `tags`, `cores`, `memory`, `boot` (as `order=...`), the disk entries with
  `size=`, and `lock` while a clone or another job runs. The size is read as a whole number with a K, M, G or T unit.
- The clone accepts `newid`, `name`, `description` and `full=1`, and answers a task id (UPID) in `data`. The description
  may hold two lines and is read back unchanged, because the rebuild records the size on the second one.
- `PUT .../config` and `PUT .../resize` are synchronous and answer `data: null`. If a version answers a task id for the
  resize, it is not waited for.
- `PUT .../config` takes `cipassword` and `ciuser=root`, and the guest applies them at the next start. The cloud-init
  user `root` may be disabled by the guest image.
- `sshkeys` must be URL encoded before the form encoding; the plugin does that.
- A task status answers `status` `running` or `stopped` with `exitstatus` `OK`. A status that starts with `WARNINGS`
  counts as a success.
- The task id is sent as one escaped path segment (`%3A` for the colons) and the platform decodes it.
- `shutdown` with `forceStop=1` and `timeout=30` ends in a stopped machine, and `reboot` with `timeout=30` restarts a
  running one.
- `DELETE` with `purge=1` and `destroy-unreferenced-disks=1` removes the machine and its disks, and fails for a running
  or locked machine.
- A rejected token answers 401 or 403; every other failure answers a different status.
- Tags are accepted separated by semicolons and written back as one text.
- The console is not offered: Proxmox VE hands out a console only to a signed in web session, and an API token cannot
  give the client an address that opens one, so the host should stop offering the feature for this plugin.
- The contract does not say whether a create starts the server. This plugin starts it, because a created server that is
  off is of no use to the client. If the host starts it too, that start answers `AlreadyApplied`.
- The host side is not complete: it has no `IPanelTransport` implementation registered, does not activate a plugin that
  lists `virtualServer`, and maps `ServerModule` to a fixed enum and not to the plugin's `serverModules` id.
  `PanelServerConnection` has no member for a token id and a secret as a pair, so the token id goes in the user name
  and the secret in the API token.
- Proxmox VE's default certificate is self signed. Whether to trust it is the operator's decision, made per server: turn
  on the setting "accept a self signed certificate" for the server in Hostpanel. The host then trusts the certificate
  of that one host name and port and of nothing else, and the plugin creates its client with
  `IPanelTransport.CreateClient(PanelServerConnection)` to get that. With the setting off, the cluster has to serve a
  certificate the host trusts. This needs a host of 3.7.0 or later, which `minHostVersion` in `plugin.json` states.

## Development

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

The marketplace pictures in `screenshots/` are rendered from the SVG sources in `design/` at 1600 by 1000 pixels.

Read `rules/` before changing anything. Releases are described in `rules/plugin.md`.

## Brand assets

The Proxmox name and logo belong to Proxmox Server Solutions and are used here only to identify the integration. The
logo comes from the official logo pack of the Proxmox media kit
(https://www.proxmox.com/en/about/company-details/media-kit).

- `design/proxmox-logo.svg` is the official full lockup for dark backgrounds
  (`proxmox-full-lockup-inverted-color.svg`). Paths, colours, transforms and viewBox are unchanged, and a test pins
  them with a hash. Only `role="img"` was added, and the editor metadata (Inkscape and Sodipodi data, export paths,
  colour profile reference) was removed.
- `src/Innovayse.Hostpanel.Plugins.Proxmox/assets/icon.svg` is the official stacked logo
  (`proxmox-logo-stacked-color.svg`). Paths, colours, transforms and viewBox are unchanged, and a test pins them with a
  hash. Only `role="img"` and a `<title>` were added, and the editor metadata was removed. The kit has no separate file
  of the brandmark alone, so the stacked logo is the icon. The guideline gives 400 pixels of width as the screen
  minimum for it, which a small icon in the host is below.
- The cover and the screenshots show the full lockup on black, which the brand guideline lists as a preferred
  background, with the artwork of the official file inlined and the editor's own data left out.
