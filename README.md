# Hostpanel Proxmox VE plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A virtual server plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs QEMU servers on a Proxmox VE
cluster. It is owned and published by Innovayse. It is an external plugin: a separate .NET class library that
references only the published `Hostpanel.Sdk` package and implements `IVirtualServerPlugin`,
`IVirtualServerListPlugin`, `IVirtualServerSnapshotPlugin`, `IVirtualServerBackupPlugin` and
`IVirtualServerFirewallPlugin`.

- Plugin id: `proxmox`, type `Provisioning`, capabilities `virtualServer`, `virtualServerList`,
  `virtualServerSnapshots`, `virtualServerBackups` and `virtualServerFirewall`, server module `proxmox`, manifest
  version 2. It needs Hostpanel 0.12.0 or later.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

> **Security warning: applying a firewall rule set opens the machine.** Every time the host applies a set of firewall
> rules, the plugin sets `policy_in` and `policy_out` of that machine to `ACCEPT`, switches its firewall on, and makes
> its first network interface carry the firewall. Anything that no rule denies is allowed in both directions, so an
> empty set means no restriction at all. A host that wants a closed default must end its list with a rule that denies
> every protocol and address. The plugin also resets a policy an operator changed by hand to `ACCEPT` on the next apply.

## What it does

One plugin instance serves every cluster. The host sends the server with each call. What the plugin has to remember about a machine (a
suspension, a restart that is due, a rebuild that is running) is kept in the host's plugin store, keyed by the host's
server id and the machine id, and never on the machine. The plugin takes the plugin store in its constructor, and the
host gives it one. All requests go through the host's `IPanelTransport`; the plugin never creates its own `HttpClient`.

A server is a QEMU machine **cloned from a template**. Its provisioning reference is the machine's numeric id (VMID).
The image of a server is a template, the plan comes from the plugin's own settings (see below).

- **Create** (`POST nodes/{node}/qemu/{template}/clone`, then resize, config, start): keyed on the name. The clone
  carries a description naming the installation and the service (`Managed by Hostpanel installation <id>, service N`).
  Several machines can hold the name; the one with that description is the earlier attempt and is answered
  `AlreadyApplied` with its id. When no machine under the name has it, the create is `Refused` with `NameInvalid`. A
  create that stopped half way is carried on by its retry: the managed tag (`hostpanel-<id>`) is written last and says
  the create is complete. The installation id is 16 characters made at the first call and kept in the plugin store.
- **Start, stop** (`status/start`, `status/shutdown`): the state is read first. A stop is a graceful shutdown that the
  platform turns into a power off after 30 seconds. A suspended server is not started (`Refused`, `AccessDenied`). A
  stop is final: it also clears the restart mark in the plugin store, on a stopped server as well, so a plan change or
  a password reset that follows never starts a server the client stopped.
- **Reboot** (`status/reboot`): every call restarts. A stopped server is refused (`Other`).
- **Suspend, unsuspend** (a mark in the plugin store and a shutdown): Proxmox VE has no suspension. The mark
  is set first and the machine is powered off after, so a retry finishes a half done suspend. The restart mark is
  cleared with it, because a suspension is final like a stop. No tag of the machine is written.
- **Terminate** (shutdown, then `DELETE nodes/{node}/qemu/{id}` with `purge`): a machine that is gone, or that was made
  for another service or another installation, is `AlreadyApplied`. The keys the plugin kept for the machine are
  cleared in both cases, so they do not pile up toward the store limit of 1000 keys. A machine that is neither running nor stopped is `Refused` with `Other`.
- **Rebuild** (delete, then clone again under the same id, name and description): Proxmox VE cannot reinstall in place.
  The size and the name the machine had are recorded in the plugin store before the delete and cleared when the new
  machine is finished. A retry of a rebuild that stopped carries an unfinished new machine on, or clones the template
  again when the machine is gone, with the recorded size and name. See the limits.
- **Change plan** (resize, config): a disk only grows. A running server is shut down and started again to change
  processors and memory; it carries the restart mark in the plugin store while it is down, and a retry of a call that stopped
  half way starts it.
- **Root password** (`cipassword` on the cloud-init drive, restart): applied for the user `root`. The requested
  password is applied, so no generated password is returned. A running server is restarted with the same
  restart mark as a plan change.
- **Snapshots** (`snapshot`, `snapshot/{name}`, `snapshot/{name}/rollback`): list, take, delete and return to a snapshot.
  The id of a snapshot is its name, and the live state the platform lists beside the snapshots is left out. A take or a
  delete of a name that is already in the wanted state is `AlreadyApplied`. A machine that another job holds a lock on
  (a backup, a clone, another snapshot) answers `Pending` and the host asks again. A name the platform would not accept
  is `Refused` with `NameInvalid` before any call. A suspended server is not snapshotted or returned to a snapshot.
- **Restore** of a snapshot or a backup replaces the disks, so the machine is shut down first (with the restart mark of a
  plan change) and started again when it ran. The task of the restore is kept in the plugin store from the moment the
  platform accepted it, and the intent to restore is written before the platform is asked, so an answer that is lost
  never leads to a second restore: the repeat finds the intent without a task, answers `Pending` while the machine is
  locked and otherwise `Refused` with `Other` once, and a new request after that restores. A repeat of a call that was
  cut short asks the platform where the task is: it answers
  `Pending` while the task runs, never starts a second restore on top of it, and finishes the work when the task has
  ended. A restore of another snapshot or backup while one runs is `Refused` with `Other`. A repeat of a restore that has
  ended sets the same state again and answers `Succeeded`, as the contract says.
- **Backups** (`vzdump`, `storage/{storage}/content`): list, start, delete and restore, on the storage named in the
  `backup_storage` setting. Without it every backup operation is `Refused` with `Other` and the platform is not called.
  The backup is made in snapshot mode with zstd compression, so the machine keeps running, and the name the host chose is
  written into its notes, and the first line of the notes is compared with the name: that is how a repeat finds the
  backup it made (`AlreadyApplied`). After a task that ended well the same name never starts another backup: the first
  repeat that does not find it in the listing answers `Pending` once more, and every repeat after answers
  `AlreadyApplied`. Every entry of the listing is checked against the machine by its own `vmid` (or the volume id
  prefix `vzdump-qemu-<vmid>-`), so a backup of another machine is never listed, deleted or restored. A backup can run for hours, so
  the plugin never waits for it: it answers `Pending` at once, keeps the task in the plugin store, and a repeat asks the
  task. A backup whose task failed is `Refused` with `Other`. The id of a backup is its volume id; only a volume that the
  listing of this server holds is deleted or restored. A name with a line break, padding, or a `{{variable}}` is refused
  with `NameInvalid`, because it would not come back from the notes as it went in.
- **Firewall** (`firewall/options`, `firewall/rules`): the host sends the whole set of rules and the machine ends with
  exactly that set. The plugin switches the firewall of the machine on with the default policies for inbound and outbound
  traffic set to `ACCEPT`, so the list is the whole behaviour and an empty list means no restriction. A host that wants a
  closed default ends its list with a rule that denies every protocol and address. The first network interface is made to
  carry `firewall=1`, because the firewall filters only an interface that does. The operator has to switch on the
  firewall of the datacenter, which the plugin cannot read or set with the privileges it asks for. Only rules the host's
  rule can describe are managed: a security group reference, a disabled rule, a rule with a log level, a macro, a source
  port, an interface or an ICMP type, a list of ports and a reject are left where they are and never reported. A rule of
  the host is written as `in` or `out`, `ACCEPT` or `DROP`, the protocol (none for any), `dport` as one port or
  `first:last`, the address as `source` for inbound and `dest` for outbound, and the note as `comment`. The rules are
  deleted from the highest position down and then added in order. The change is not atomic, but every step is safe to
  repeat and a repeat works out what is left from what the platform holds. A suspended server is `Refused`. The whole
  set is checked before the platform is called, so a bad rule never leaves the machine with its old rules deleted: an
  address that is not one IP address or one network (a `+ipset` reference, an alias name, a range or a list), and a
  comment longer than 255 characters or with a control character, are `Refused` with `Other` and nothing is changed.
- **Console**: not supported. See the limits.
- **Usage** (`status/current`): state, processor load, memory in use and limit, disk size, and the traffic of the last month
  (`rrddata`, `timeframe=month`): the platform keeps the average rate of each stretch of time, so the plugin adds up
  rate times the time since the sample before, in and out together. It is an estimate over the last month, not a
  billing period, and a machine without history reports none. The bandwidth limit is the `traffic` of the plan.
- **Images** (`cluster/resources?type=vm`): the templates. The image id is the template's VMID.
- **Plans**: the `plans` setting of the server, or of the plugin when the server has none. No call to the platform.
  A plan line is `name, cores, memory in MiB, disk in GiB` and then optional limits as `key=value`: `cpulimit`
  (processors), `cpuunits` (weight), `rate` (MB/s of the first interface), `mbps` and `iops` (of the boot disk, reads
  and writes alike) and `traffic` (GiB, the bandwidth limit of the usage). They are set on a create, a rebuild (for the
  plan the old size fits uniquely) and a plan change. The plugin only sets what a plan names and never removes a limit,
  so a plan that names none leaves the machine as it is.
- **Network** (per server settings `network_bridge`, `network_vlan`, `network_firewall`, `network_ipv4`,
  `network_ipv6`, `network_nameserver`, `network_searchdomain`): on a create and a rebuild the bridge, VLAN tag and
  firewall switch are set on the first interface, and `ipconfig0`, `nameserver` and `searchdomain` on the cloud-init
  drive. The address is never chosen by the plugin: the contract has no address pool, so only `dhcp`, `manual` (IPv4)
  and `auto`, `dhcp`, `manual` (IPv6) are accepted and the address comes from the network. A bad value throws a
  setting exception before anything changes.
- **List servers** (`cluster/resources?type=vm`): only machines that carry the tag of this installation (`hostpanel-<id>`), in pages of 50 in VMID order, the
  cursor is the last VMID. The plan name is given when exactly one plan fits the machine.
- **Test connection** (`version`, `cluster/resources`): never throws for a cluster that cannot be reached. A server
  saved without SSL, without a token or with a bad token id is `NotConfigured`; every other operation has no such
  reason, so for that server they answer `Refused` with `AccessDenied` and send nothing.

Every wait for a task or a lock is bounded (2 second pauses, 120 seconds unless `task_timeout_seconds` says otherwise).
When the time is up, an operation that answers a result with `Pending` (start, stop, restart, suspend, unsuspend,
terminate, change plan, and the snapshot, backup and firewall operations) answers `Pending`: the platform accepted the
work and the host asks again, and the repeat finds the machine in the wanted state or locked. A create, a rebuild and a
root password reset have no `Pending` and throw, and the host retries. A task that ends without success throws for
every operation. A create carries on from the machine it finds. A rebuild carries on an unfinished new machine, but a
rebuild whose delete had begun ends as a rebuild-incomplete exception that is logged with the machine id and the
service id.

A refusal is only a clear final answer: a rejected token (HTTP 401 or 403) before the call changed anything, a plan, an
image, a name or a password the plugin can judge itself, or a state it read from structured data. A token that is
rejected after the call made its first change is an exception, not a refusal, because part of the work is done. Any
other status, an answer that is not the API, a task that ends badly, a cluster that gives no answer and, for the operations
that have no `Pending`, a timeout throw, so the host retries. The platform's sentences are never read, returned or logged, so a refusal is never worked out from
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
**API token**. The header sent is `Authorization: PVEAPIToken=user@realm!tokenid=secret`. The host server record has no member for a token id and a secret as a pair, so this is how the pair is stored: the token id is not a user name and the secret is not an API token in the usual sense. It moves to a proper pair when the SDK offers one. Leave the port empty for
8006. A server saved without SSL is not called, because the token would travel in clear text.

Create the token in Datacenter, Permissions, API Tokens. A token with privilege separation needs, on `/` or on the
pools and nodes in use: `VM.Audit`, `VM.Clone`, `VM.Allocate`, `VM.Config.CPU`, `VM.Config.Memory`, `VM.Config.Disk`,
`VM.Config.Options`, `VM.Config.Cloudinit`, `VM.PowerMgmt`, `Datastore.AllocateSpace` and `Sys.Audit`.

The new operations need more, and a token without the privilege gets a 403 from the platform, which the plugin answers
as a refusal while nothing has changed yet:

- Snapshots: `VM.Snapshot` and `VM.Snapshot.Rollback` on the machine.
- Backups: `VM.Backup` on the machine, `Datastore.AllocateSpace` and `Datastore.Audit` on the backup storage, and
  `VM.Allocate` to restore a backup.
- Firewall: `VM.Config.Network` on the machine to change the interface, the firewall options and the rules, and
  `VM.Audit` to read them.

## Preparing a template

A template is an image. Make it from a machine with a cloud-init drive, the guest agent and a boot disk (for example
`scsi0`) that is listed in its boot order, then convert it to a template. The plugin sets processors, memory, the disk
size, the cloud-init user `root`, the root password and an optional public key on the clone. Give the template a name:
it is the image name the admin sees.

## Settings

- `plans` (textarea, required): one plan per line, as `name, cores, memory in MiB, disk in GiB`. Proxmox VE has no
  plans, so these are the sizes a product can select. A malformed line is a mistake in the settings: it is never
- `task_timeout_seconds` (number, optional, 30 to 3600, default 120): how long one call waits for a Proxmox task or a
  lock before it ends as an unfinished operation that the host retries. Raise it for large templates. The pause
  between two reads is fixed at 2 seconds. A value that is not a whole number in range throws a setting exception on
  every call, like a malformed plans line.
- `clone_storage`, `clone_pool`, `clone_target_node`, `clone_format` (text, optional): where a clone goes. They are sent
  as `storage`, `pool`, `target` and `format` on the clone of a create and of a rebuild; a setting that is empty is not
  sent and leaves the choice to the platform (the template's storage, no pool, the template's node). The target node is
  sent only when it differs from the template's node, and the platform allows it only when the template is on shared
  storage. A server made on the target node is found and driven there afterwards. The format is `raw`, `qcow2` or `vmdk`
  and the platform honours it only on a file storage. A value that is not an id of its kind throws a setting exception
  before a create or a rebuild changes anything.
- `backup_storage` (text, optional): the storage id the backups are made on and read from. It must allow backups and be
  available on the nodes of the servers. Without it the backup operations are refused. A value that is not a storage id
  throws a setting exception.

A product can override the placement with options of the same name: `clone_storage`, `clone_pool`,
`clone_target_node` and `clone_format` in the options of the product replace the setting of that name on a create. An
option that is blank, and a key the plugin does not know, change nothing. An option that is not an id of its kind is
refused with `Other` before an id is taken or anything is cloned, because it is the caller's input and not the
operator's setting. The plans stay a catalogue of the plugin.

The plans, the placement settings and the backup storage can be saved on each server (`serverSettings`, SDK 3.19.0) and
win over the plugin setting of the same name, which is the default for a server that saved none. The network settings
exist only per server, because a bridge belongs to a cluster.

## Limits

- **A rebuild erases the disk.** The machine is deleted and cloned again. Because the intent is recorded before the
  delete, a retry of a rebuild that stopped always continues, whatever step it stopped at; the data of the old disk is
  gone anyway. A rebuild whose delete and clone both finished but whose record was not cleared is repeated by its retry.
- **The cluster is listed once per operation.** Proxmox VE has no lookup of one machine by id, so one read of
  `cluster/resources` finds the node of the machine; only that machine is read after it. The full listing is also what
  the list operation uses, and a reply over 4 MiB throws.
- **The installation id is made at the first call.** The store has no write that fails when a value exists, so two
  first calls at the same instant of a brand new installation could settle on different ids. Once one call has finished
  there is no such risk.
- **The clone is made on the template's node** unless `clone_target_node` names another one. To spread machines over nodes
  without shared storage, keep a template on each node and choose it as the image. A target node needs the template on
  shared storage.
- **The disk only grows.** A plan with a smaller disk changes processors and memory and leaves the disk.
- **No address in the create answer.** The IP address is not known until the guest has started, and the SDK has no
  address pool or network input on a create, so `IpAddress` is empty and the address comes from the network (see
  Network).
- **No LXC containers.** The contract needs a root password that can be reset and a server that is rebuilt in place of
  a clone; the container API only takes a password when the container is made, so the plugin serves QEMU machines.
- **Names** are one host name label: letters, digits and hyphens, at most 63 characters.
- **Snapshot names** start with a letter and hold letters, digits and underscores, 2 to 40 characters. This is the narrow
  reading of the platform's rule, so a name the plugin accepts is one the platform accepts; a name with a hyphen is
  refused with `NameInvalid`.
- **Snapshots of a machine on a storage that cannot snapshot** (plain LVM, for example) fail on the platform and throw
  after the plugin has asked: the plugin does not read the storage types.
- **Sizes.** The size of a snapshot is not reported, and the size of a backup is the size of its volume.
- **The firewall of the datacenter is the operator's.** The plugin makes the machine's own firewall and interface ready,
  and nothing filters until the firewall of the datacenter is on.
- **Only the first network interface** is made to carry the firewall.
- **A restore from a backup** replaces the machine under its id. The description and the tags are part of the backup, so
  a machine that was backed up by this plugin is found again after the restore.
- **Machines of 1.0.x** carry the old tags (`hostpanel`, `hostpanel-suspended`, `hostpanel-restart`) and the old
  description, which are not read: they are not recognised as servers of this installation.

## Assumptions to verify against a real Proxmox VE

The tests run against a fake cluster written from the Proxmox VE API documentation. Version 1.0.0 shipped without a
run against a real cluster, so these points are taken from the documentation and are still not confirmed on one. A
difference shows as a failed or refused call, never as a wrong silent change, because the platform's answers are read
strictly. Report a difference as an issue:

- `GET cluster/resources?type=vm` lists `vmid`, `node`, `name`, `status`, `template`, `maxcpu`, `maxmem`, `maxdisk` and
  `tags` for every QEMU machine. If `tags` is missing from this list, the listing finds no server of the installation.
- `GET` of the config of a machine answers `description`, `tags`, `cores`, `memory`, `boot` (as `order=` followed by the devices), the disk entries with
  `size=`, and `lock` while a clone or another job runs. The size is read as a whole number with a K, M, G or T unit.
- The clone accepts `newid`, `name`, `description` and `full=1`, and answers a task id (UPID) in `data`. The description
  is read back unchanged; only its first line is compared, so an operator's note below it is harmless.
- `PUT` of the config and `PUT` of the resize of a machine are synchronous and answer `data: null`. If a version answers a task id for the
  resize, it is not waited for.
- `PUT` of the config of a machine takes `cipassword` and `ciuser=root`, and the guest applies them at the next start. The cloud-init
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
- The console is not offered: the console contract carries one address that opens the console, and Proxmox VE hands
  out a ticket and a port that the browser has to use for a WebSocket, which needs a relay in between. The capability is
  not declared and the operation answers that it is not supported. It is offered when the SDK has a contract for a
  relay.
- A snapshot name is a configuration id. The plugin accepts letters, digits and underscores only, which is the narrow
  reading; if the platform also accepts hyphens, the plugin refuses more than it has to.
- `POST nodes/{node}/qemu/{vmid}/snapshot` takes `snapname` and answers a task id, the delete of
  `snapshot/{name}` and `POST snapshot/{name}/rollback` below the machine answer a task id, and the listing at
  `snapshot` gives `name`, `snaptime` and one entry named `current` that is not a snapshot. These points are read from the API viewer of the
  platform and are not confirmed on a cluster.
- `POST nodes/{node}/vzdump` takes `vmid`, `storage`, `mode`, `compress` and `notes-template`, answers a task id, and
  the notes come back in the first line of the notes of the volume in `GET nodes/{node}/storage/{storage}/content` with
  `content=backup` and `vmid`. `DELETE` of a volume answers a task id or nothing, and the volume id is sent as one
  escaped path segment. A restore is `POST nodes/{node}/qemu` with `vmid`, `archive` and `force=1`.
- The firewall options answer `enable`, `policy_in` and `policy_out`, and a rule lists `pos`, `type`, `action`, `proto`,
  `dport`, `source`, `dest`, `comment` and `enable`. The platform's own limits on the number of rules and on the length of
  a comment are not read by the plugin, so a rule over a limit fails on the platform and throws. The API viewer
  documents no maximum for the comment of a rule, so the plugin holds it to 255 characters and one line, which is a
  conservative limit of its own and not the platform's.
- The contract does not say whether a create starts the server. This plugin starts it, because a created server that is
  off is of no use to the client. If the host starts it too, that start answers `AlreadyApplied`.
- Proxmox VE's default certificate is self signed. Whether to trust it is the operator's decision, made per server: turn
  on the setting "accept a self signed certificate" for the server in Hostpanel. The host then trusts the certificate
  of that one host name and port and of nothing else, and the plugin creates its client with
  `IPanelTransport.CreateClient(PanelServerConnection)` to get that. With the setting off, the cluster has to serve a
  certificate the host trusts.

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
- `src/Innovayse.Hostpanel.Plugins.Proxmox/assets/icon.png` is the official square Proxmox app icon (the brandmark on
  white), unaltered. A test checks that it is a square PNG.
- The cover and the screenshots show the full lockup on black, which the brand guideline lists as a preferred
  background, with the artwork of the official file inlined and the editor's own data left out.
