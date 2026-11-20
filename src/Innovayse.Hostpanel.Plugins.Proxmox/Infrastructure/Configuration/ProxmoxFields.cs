namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

/// <summary>
/// The names and values of the Proxmox VE JSON API: members of an answer, parameters of a call and the words of
/// a status.
/// </summary>
internal static class ProxmoxFields
{
    /// <summary>The member of every answer that holds the data.</summary>
    public const string Data = "data";

    /// <summary>The member that holds the machine id.</summary>
    public const string Vmid = "vmid";

    /// <summary>The member that holds the node name.</summary>
    public const string Node = "node";

    /// <summary>The member that holds the machine name.</summary>
    public const string Name = "name";

    /// <summary>The member that holds the power state or the task state.</summary>
    public const string Status = "status";

    /// <summary>The member that marks a template.</summary>
    public const string Template = "template";

    /// <summary>The member that holds the tag text.</summary>
    public const string Tags = "tags";

    /// <summary>The member of a resource that holds the number of processors.</summary>
    public const string MaxCpu = "maxcpu";

    /// <summary>The member that holds the memory the machine has, in bytes.</summary>
    public const string MaxMem = "maxmem";

    /// <summary>The member that holds the boot disk size, in bytes.</summary>
    public const string MaxDisk = "maxdisk";

    /// <summary>The member that holds the memory in use, in bytes.</summary>
    public const string Mem = "mem";

    /// <summary>The member that holds the processor load as a fraction.</summary>
    public const string Cpu = "cpu";

    /// <summary>The member that holds the kind of a resource.</summary>
    public const string Type = "type";

    /// <summary>The member that holds the platform version.</summary>
    public const string Version = "version";

    /// <summary>The member of a configuration that holds the description.</summary>
    public const string Description = "description";

    /// <summary>
    /// The member of a configuration that holds the lock, which is present while the platform works on the machine.
    /// </summary>
    public const string Lock = "lock";

    /// <summary>
    /// The member of a configuration, and the parameter of a change, that holds the number of processors.
    /// </summary>
    public const string Cores = "cores";

    /// <summary>The member of a configuration, and the parameter of a change, that holds the memory in MiB.</summary>
    public const string Memory = "memory";

    /// <summary>The member of a task status that holds how the task ended.</summary>
    public const string ExitStatus = "exitstatus";

    /// <summary>The resource kind of a QEMU machine.</summary>
    public const string TypeQemu = "qemu";

    /// <summary>The resource filter that lists machines and no storage or node.</summary>
    public const string TypeMachines = "vm";

    /// <summary>The power state and task state of something that runs.</summary>
    public const string StatusRunning = "running";

    /// <summary>The power state and task state of something that is stopped or ended.</summary>
    public const string StatusStopped = "stopped";

    /// <summary>The exit status of a task that succeeded.</summary>
    public const string ExitOk = "OK";

    /// <summary>The start of the exit status of a task that succeeded and logged warnings.</summary>
    public const string ExitWarningsPrefix = "WARNINGS";

    /// <summary>The parameter of a clone that holds the id of the new machine.</summary>
    public const string NewId = "newid";

    /// <summary>The parameter of a clone that asks for a full copy of the disks instead of a linked one.</summary>
    public const string Full = "full";

    /// <summary>The parameter of a clone that names the storage the disks go to.</summary>
    public const string Storage = "storage";

    /// <summary>The parameter of a clone that names the resource pool the machine joins.</summary>
    public const string Pool = "pool";

    /// <summary>
    /// The parameter of a clone that names the node it is made on; the platform accepts it for another node only.
    /// </summary>
    public const string Target = "target";

    /// <summary>The parameter of a full clone that names the disk format on a file storage.</summary>
    public const string Format = "format";

    /// <summary>The parameter of a change that holds the user the cloud-init password is for.</summary>
    public const string CloudInitUser = "ciuser";

    /// <summary>The parameter of a change that holds the cloud-init password.</summary>
    public const string CloudInitPassword = "cipassword";

    /// <summary>The parameter of a change that holds the public keys, URL encoded.</summary>
    public const string SshKeys = "sshkeys";

    /// <summary>The parameter of a resize that names the disk.</summary>
    public const string Disk = "disk";

    /// <summary>The parameter of a resize that holds the new size.</summary>
    public const string Size = "size";

    /// <summary>The parameter of a shutdown or restart that holds how many seconds to wait for the guest.</summary>
    public const string Timeout = "timeout";

    /// <summary>
    /// The parameter of a shutdown that powers the machine off when the guest does not shut down in time.
    /// </summary>
    public const string ForceStop = "forceStop";

    /// <summary>The parameter of a delete that removes the machine from backup jobs and replication too.</summary>
    public const string Purge = "purge";

    /// <summary>The parameter of a delete that removes the disks nothing else uses.</summary>
    public const string DestroyUnreferencedDisks = "destroy-unreferenced-disks";

    /// <summary>The value of a switch that is on.</summary>
    public const string On = "1";

    /// <summary>
    /// The seconds a shutdown and a restart wait for the guest; the plugin's own wait for the task is longer.
    /// </summary>
    public const string GuestTimeoutSeconds = "30";

    /// <summary>The unit letter of a disk size in GiB.</summary>
    public const string GibUnit = "G";

    /// <summary>The value a JSON <c>true</c> is flattened to.</summary>
    public const string True = "true";

    /// <summary>The value a JSON <c>false</c> is flattened to.</summary>
    public const string False = "false";
}
