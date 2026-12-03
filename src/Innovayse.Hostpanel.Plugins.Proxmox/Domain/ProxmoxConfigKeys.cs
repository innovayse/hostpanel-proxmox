namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The keys of the plugin's settings, as <c>plugin.json</c> declares them. A key is never renamed after a release.
/// </summary>
internal static class ProxmoxConfigKeys
{
    /// <summary>The plan list: one plan per line, as <c>name, cores, memory in MiB, disk in GiB</c>.</summary>
    public const string Plans = "plans";

    /// <summary>The seconds one wait for a task or a lock lasts; the default applies when it is not saved.</summary>
    public const string TaskTimeoutSeconds = "task_timeout_seconds";

    /// <summary>The storage the disks of a clone go to; the template's storage when it is not saved.</summary>
    public const string CloneStorage = "clone_storage";

    /// <summary>The resource pool a clone joins; none when it is not saved.</summary>
    public const string ClonePool = "clone_pool";

    /// <summary>The node a clone is made on; the template's node when it is not saved.</summary>
    public const string CloneTargetNode = "clone_target_node";

    /// <summary>The disk format of a clone on a file storage; the platform's when it is not saved.</summary>
    public const string CloneFormat = "clone_format";

    /// <summary>
    /// The storage the backups of the machines are made on and read from; without it the backup operations are refused.
    /// </summary>
    public const string BackupStorage = "backup_storage";

    /// <summary>The server setting that names the bridge of the first network interface.</summary>
    public const string NetworkBridge = "network_bridge";

    /// <summary>The server setting that names the VLAN tag of the first network interface.</summary>
    public const string NetworkVlan = "network_vlan";

    /// <summary>The server setting that switches the firewall of the first network interface on or off.</summary>
    public const string NetworkFirewall = "network_firewall";

    /// <summary>The server setting that says how a machine gets its IPv4 address.</summary>
    public const string NetworkIpv4 = "network_ipv4";

    /// <summary>The server setting that says how a machine gets its IPv6 address.</summary>
    public const string NetworkIpv6 = "network_ipv6";

    /// <summary>The server setting that names the name servers of a machine.</summary>
    public const string NetworkNameserver = "network_nameserver";

    /// <summary>The server setting that names the search domain of a machine.</summary>
    public const string NetworkSearchDomain = "network_searchdomain";
}
