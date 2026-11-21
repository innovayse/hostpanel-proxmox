namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>One snapshot a fake machine holds.</summary>
/// <param name="Name">The name of the snapshot.</param>
/// <param name="Time">When the snapshot was taken.</param>
internal sealed record FakeSnapshot(string Name, DateTimeOffset Time);
