namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

/// <summary>
/// The kind of background work whose task the plugin keeps in its store, so a repeat of the call that started it can
/// ask the platform where the task is instead of starting it again. The values start at 1 and 0 is not valid.
/// </summary>
internal enum ProxmoxPendingKind
{
    /// <summary>A restore of a snapshot or a backup, which replaces the disks of the machine.</summary>
    Restore = 1,

    /// <summary>A backup the platform makes, which can run for hours.</summary>
    Backup = 2,

    /// <summary>
    /// A backup whose task ended well and that the listing did not hold yet: the name is kept until the next repeat,
    /// so a lagging listing never leads to a second backup of the same name.
    /// </summary>
    BackupSettled = 3,
}
