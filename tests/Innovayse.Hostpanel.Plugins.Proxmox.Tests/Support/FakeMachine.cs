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

    /// <summary>
    /// Gets or sets the configuration text of the first network interface, or <see langword="null"/> for none.
    /// </summary>
    public string? Net0 { get; set; } = "virtio=BC:24:11:00:00:01,bridge=vmbr0";

    /// <summary>Gets the snapshots of the machine, in the order they were taken.</summary>
    public List<FakeSnapshot> Snapshots { get; } = [];

    /// <summary>
    /// Gets or sets the snapshot the machine was last rolled back to, or <see langword="null"/> for none.
    /// </summary>
    public string? RolledBackTo { get; set; }

    /// <summary>
    /// Gets or sets the backup volume the machine was last restored from, or <see langword="null"/> for none.
    /// </summary>
    public string? RestoredFrom { get; set; }

    /// <summary>Gets or sets a value indicating whether the firewall of the machine is on.</summary>
    public bool FirewallEnabled { get; set; }

    /// <summary>Gets or sets the policy for inbound traffic no rule matches; the platform's default is DROP.</summary>
    public string PolicyIn { get; set; } = "DROP";

    /// <summary>
    /// Gets or sets the policy for outbound traffic no rule matches; the platform's default is ACCEPT.
    /// </summary>
    public string PolicyOut { get; set; } = "ACCEPT";

    /// <summary>Gets the firewall rules of the machine, in the order they apply, each as its members by name.</summary>
    public List<Dictionary<string, string>> FirewallRules { get; } = [];
}
