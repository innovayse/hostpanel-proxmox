namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>An asynchronous task Proxmox VE started for a call, which the plugin waits for.</summary>
/// <param name="Node">The cluster node the task runs on.</param>
/// <param name="Upid">The platform's identifier of the task.</param>
internal sealed record ProxmoxTask(string Node, string Upid);
