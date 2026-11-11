namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

/// <summary>The <c>data</c> member of a Proxmox VE answer, whichever form it has.</summary>
/// <param name="Value">
/// The data when it is a single string or number, such as a task id or the next machine id; otherwise
/// <see langword="null"/>.
/// </param>
/// <param name="Object">
/// The data when it is one object, such as a configuration; otherwise <see langword="null"/>.
/// </param>
/// <param name="Items">
/// The objects of the data when it is a list, such as the resource list; empty otherwise. Entries that are not objects
/// are left out.
/// </param>
internal sealed record ProxmoxReplyWire(
    string? Value,
    ProxmoxObjectWire? Object,
    IReadOnlyList<ProxmoxObjectWire> Items);
