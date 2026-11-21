namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// A background task the plugin started for a machine and has not seen end, with the name of what it works on.
/// </summary>
/// <param name="Name">
/// The name the host used for the work: the id of the snapshot or backup that is restored, or the name of the backup
/// that is made. A repeat of the same request carries the same name.
/// </param>
/// <param name="Task">The platform's task.</param>
internal sealed record ProxmoxPendingTask(string Name, ProxmoxTask Task);
