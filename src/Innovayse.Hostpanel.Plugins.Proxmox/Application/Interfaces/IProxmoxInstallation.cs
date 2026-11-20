namespace Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;

/// <summary>
/// The identity of this Hostpanel installation. It is written on every machine the plugin makes, so two installations
/// that use one cluster each recognise only their own machines.
/// </summary>
internal interface IProxmoxInstallation
{
    /// <summary>Reads the identity, making and keeping one the first time it is asked for.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The identity: lower case letters and digits, the same for the life of the installation.</returns>
    Task<string> IdAsync(CancellationToken ct);
}
