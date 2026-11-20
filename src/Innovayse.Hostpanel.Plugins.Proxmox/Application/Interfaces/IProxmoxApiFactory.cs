using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;

/// <summary>
/// Builds the port to one Proxmox VE cluster for a server the host saved. How the cluster is reached (the host's
/// transport, the address, the token) is the adapter's business, so the application layer holds none of it.
/// </summary>
internal interface IProxmoxApiFactory
{
    /// <summary>Builds the port to the cluster of a server.</summary>
    /// <param name="server">The server the host saved.</param>
    /// <returns>
    /// The port, or <see langword="null"/> when the saved server cannot be called: no token, a token id that is not
    /// one, or an address that is not HTTPS or not usable.
    /// </returns>
    IProxmoxApi? Create(PanelServerConnection server);
}
