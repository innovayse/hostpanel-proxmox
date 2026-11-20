namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// A virtual machine the plugin made, with the configuration read when it was found and what the plugin remembers
/// about it in its store.
/// </summary>
/// <param name="Vm">The machine as the cluster lists it.</param>
/// <param name="Config">The machine's configuration.</param>
/// <param name="IsReady">
/// <see langword="true"/> when the plugin finished making the machine, which is when it carries the installation's
/// managed tag.
/// </param>
/// <param name="IsSuspended"><see langword="true"/> when the host has the server suspended.</param>
/// <param name="IsRestartPending">
/// <see langword="true"/> when an earlier plan change or password reset shut the server down and did not start it
/// again.
/// </param>
internal sealed record ProxmoxServer(
    ProxmoxVm Vm,
    ProxmoxVmConfig Config,
    bool IsReady,
    bool IsSuspended,
    bool IsRestartPending);
