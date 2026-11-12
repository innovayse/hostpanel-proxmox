namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The keys of the plugin's settings, as <c>plugin.json</c> declares them. A key is never renamed after a release.
/// </summary>
internal static class ProxmoxConfigKeys
{
    /// <summary>The plan list: one plan per line, as <c>name, cores, memory in MiB, disk in GiB</c>.</summary>
    public const string Plans = "plans";
}
