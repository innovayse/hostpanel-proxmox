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
}
