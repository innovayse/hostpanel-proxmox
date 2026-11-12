namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// One machine or template the fake Proxmox VE holds. Every member is plain state a test can read and set.
/// </summary>
internal sealed class FakeMachine
{
    /// <summary>Gets or sets the machine id.</summary>
    public int Vmid { get; set; }

    /// <summary>Gets or sets the node the machine is on.</summary>
    public string Node { get; set; } = FakeProxmox.DefaultNode;

    /// <summary>Gets or sets the name, or <see langword="null"/> for a machine without one.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets a value indicating whether the entry is a template.</summary>
    public bool Template { get; set; }

    /// <summary>Gets or sets a value indicating whether the machine runs.</summary>
    public bool Running { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the machine is paused, a state that is neither running nor stopped.
    /// </summary>
    public bool Paused { get; set; }

    /// <summary>Gets or sets the description, or <see langword="null"/> for none.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the tag text, or <see langword="null"/> for none.</summary>
    public string? Tags { get; set; }

    /// <summary>Gets or sets the number of processors.</summary>
    public int Cores { get; set; } = 1;

    /// <summary>Gets or sets the memory in MiB.</summary>
    public int MemoryMiB { get; set; } = 1024;

    /// <summary>Gets or sets the boot disk size in GiB.</summary>
    public int DiskGiB { get; set; } = 10;

    /// <summary>Gets or sets the configuration key of the boot disk.</summary>
    public string BootKey { get; set; } = "scsi0";

    /// <summary>Gets or sets the lock the platform holds on the machine, or <see langword="null"/> for none.</summary>
    public string? Lock { get; set; }

    /// <summary>
    /// Gets or sets how many reads of the configuration still show the lock before the platform lifts it.
    /// </summary>
    public int LockReadsLeft { get; set; }

    /// <summary>Gets or sets the cloud-init user last set.</summary>
    public string? CloudInitUser { get; set; }

    /// <summary>Gets or sets the cloud-init password last set.</summary>
    public string? CloudInitPassword { get; set; }

    /// <summary>Gets or sets the public key text last set, as the platform received it.</summary>
    public string? SshKeys { get; set; }
}
