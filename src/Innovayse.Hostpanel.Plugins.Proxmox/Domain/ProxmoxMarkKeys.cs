using System.Globalization;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Names the keys of the plugin store. A key is 1 to 200 characters of letters, digits, <c>.</c>, <c>-</c>, <c>_</c>
/// and <c>:</c>, which these keys keep to. The store belongs to the plugin and is shared by every cluster, and a
/// machine id is only unique within a cluster, so a key holds the host's id of the server as well as the machine id.
/// </summary>
internal static class ProxmoxMarkKeys
{
    /// <summary>The key that holds the identity of this installation.</summary>
    public const string Installation = "installation";

    /// <summary>
    /// The value stored under the key of a mark that is set. The mark is the key's presence, so the text only has to
    /// be non empty.
    /// </summary>
    public const string SetValue = "1";

    /// <summary>The start of every key of a machine.</summary>
    private const string MachinePrefix = "machine:";

    /// <summary>The word of the suspended mark in a key.</summary>
    private const string SuspendedWord = "suspended";

    /// <summary>The word of the restart mark in a key.</summary>
    private const string RestartWord = "restart";

    /// <summary>The word of the rebuild intent in a key.</summary>
    private const string RebuildWord = "rebuild";

    /// <summary>Builds the key that holds one mark of one machine.</summary>
    /// <param name="serverId">The host's id of the server the cluster is saved as.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="mark">The mark.</param>
    /// <returns>The key.</returns>
    /// <exception cref="InvalidOperationException">The mark is a value this code does not handle.</exception>
    public static string For(int serverId, int vmid, ProxmoxMark mark)
    {
        var word = mark switch
        {
            ProxmoxMark.Suspended => SuspendedWord,
            ProxmoxMark.RestartPending => RestartWord,
            _ => throw new InvalidOperationException("The mark is a value this code does not handle."),
        };
        return Machine(serverId, vmid) + word;
    }

    /// <summary>
    /// Builds the key that holds the intent of a rebuild of one machine: the size and the name it must get. The key is
    /// present from before the old machine is deleted until the new one is finished.
    /// </summary>
    /// <param name="serverId">The host's id of the server the cluster is saved as.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The key.</returns>
    public static string ForRebuild(int serverId, int vmid)
    {
        return Machine(serverId, vmid) + RebuildWord;
    }

    /// <summary>Builds the start of the keys of one machine.</summary>
    /// <param name="serverId">The host's id of the server the cluster is saved as.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The start, which ends with a colon.</returns>
    private static string Machine(int serverId, int vmid)
    {
        return MachinePrefix
            + serverId.ToString(CultureInfo.InvariantCulture)
            + ":"
            + vmid.ToString(CultureInfo.InvariantCulture)
            + ":";
    }
}
