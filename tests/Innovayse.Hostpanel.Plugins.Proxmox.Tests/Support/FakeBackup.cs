namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>One backup the fake cluster holds on a storage.</summary>
/// <param name="Storage">The id of the storage the backup is on.</param>
/// <param name="Volid">The id of the backup volume.</param>
/// <param name="Vmid">The id of the machine the backup was taken of.</param>
/// <param name="Notes">The notes of the backup, or <see langword="null"/> for none.</param>
internal sealed record FakeBackup(string Storage, string Volid, int Vmid, string? Notes);
