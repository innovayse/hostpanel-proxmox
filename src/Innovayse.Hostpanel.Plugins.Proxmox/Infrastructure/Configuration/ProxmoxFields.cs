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

    /// <summary>
    /// The name under which a snapshot listing shows the live state of the machine; it is not a snapshot. A listing
    /// entry holds its name in <see cref="Name"/>.
    /// </summary>
    public const string CurrentSnapshot = "current";

    /// <summary>The member of a snapshot entry that holds when it was made, in seconds since the Unix epoch.</summary>
    public const string SnapTime = "snaptime";

    /// <summary>The parameter of a snapshot that holds its name.</summary>
    public const string SnapName = "snapname";

    /// <summary>
    /// The parameter of a backup that holds the mode; the value <see cref="ModeSnapshot"/> keeps the machine running.
    /// </summary>
    public const string Mode = "mode";

    /// <summary>The mode of a backup that is taken from a snapshot of the running machine.</summary>
    public const string ModeSnapshot = "snapshot";

    /// <summary>The parameter of a backup that holds the compression.</summary>
    public const string Compress = "compress";

    /// <summary>The compression of a backup: Zstandard.</summary>
    public const string CompressZstd = "zstd";

    /// <summary>
    /// The parameter of a backup that holds the template of its notes, which is where the plugin writes the name.
    /// </summary>
    public const string NotesTemplate = "notes-template";

    /// <summary>The parameter of a storage listing that filters by the kind of content.</summary>
    public const string Content = "content";

    /// <summary>The kind of content a backup is.</summary>
    public const string ContentBackup = "backup";

    /// <summary>The member of a storage entry that holds the id of the volume.</summary>
    public const string Volid = "volid";

    /// <summary>The member of a storage entry that holds when it was made, in seconds since the Unix epoch.</summary>
    public const string CreationTime = "ctime";

    /// <summary>The member of a storage entry that holds its size, in bytes.</summary>
    public const string VolumeSize = "size";

    /// <summary>The member of a storage entry that holds its notes.</summary>
    public const string Notes = "notes";

    /// <summary>The parameter of a restore that holds the volume to restore from.</summary>
    public const string Archive = "archive";

    /// <summary>The parameter of a restore that lets it overwrite the machine that has the id.</summary>
    public const string Force = "force";

    /// <summary>The member of a firewall option and of a rule that says whether it is on.</summary>
    public const string Enable = "enable";

    /// <summary>
    /// The parameter of the firewall options that holds the policy for inbound traffic no rule matches.
    /// </summary>
    public const string PolicyIn = "policy_in";

    /// <summary>
    /// The parameter of the firewall options that holds the policy for outbound traffic no rule matches.
    /// </summary>
    public const string PolicyOut = "policy_out";

    /// <summary>The policy that lets the traffic pass.</summary>
    public const string PolicyAccept = "ACCEPT";

    /// <summary>The policy that drops the traffic without an answer.</summary>
    public const string PolicyDrop = "DROP";

    /// <summary>The policy that drops the traffic and tells the sender.</summary>
    public const string PolicyReject = "REJECT";

    /// <summary>The member of a firewall rule that holds its position in the list.</summary>
    public const string Position = "pos";

    /// <summary>
    /// The direction of a rule for traffic that arrives at the machine; a rule holds its direction in
    /// <see cref="Type"/>.
    /// </summary>
    public const string RuleIn = "in";

    /// <summary>The direction of a rule for traffic that leaves the machine.</summary>
    public const string RuleOut = "out";

    /// <summary>The member and parameter of a firewall rule that holds what it does with the traffic.</summary>
    public const string RuleAction = "action";

    /// <summary>The member and parameter of a firewall rule that holds the protocol.</summary>
    public const string RuleProtocol = "proto";

    /// <summary>The protocol TCP.</summary>
    public const string ProtocolTcp = "tcp";

    /// <summary>The protocol UDP.</summary>
    public const string ProtocolUdp = "udp";

    /// <summary>The protocol ICMP.</summary>
    public const string ProtocolIcmp = "icmp";

    /// <summary>
    /// The member and parameter of a firewall rule that holds the destination port or a range of ports.
    /// </summary>
    public const string DestinationPort = "dport";

    /// <summary>The member and parameter of a firewall rule that holds the source address.</summary>
    public const string Source = "source";

    /// <summary>The member and parameter of a firewall rule that holds the destination address.</summary>
    public const string Destination = "dest";

    /// <summary>The member and parameter of a firewall rule that holds its comment.</summary>
    public const string Comment = "comment";

    /// <summary>The member of a firewall rule that holds its log level.</summary>
    public const string RuleLog = "log";

    /// <summary>The log level of a rule that logs nothing.</summary>
    public const string LogNone = "nolog";

    /// <summary>The separator between the first and the last port of a range.</summary>
    public const char PortRangeSeparator = ':';

    /// <summary>
    /// The member of a configuration, and the parameter of a change, that holds the first network interface.
    /// </summary>
    public const string Net0 = "net0";

    /// <summary>
    /// The members of a firewall rule that make it match on more than the host's rule can say; a rule with one is not
    /// managed.
    /// </summary>
    public static readonly string[] RuleExtraMatches = ["sport", "macro", "iface", "icmp-type"];

    /// <summary>The member of a configuration, and the parameter of a change, that holds the processor time cap.</summary>
    public const string CpuLimit = "cpulimit";

    /// <summary>The member of a configuration, and the parameter of a change, that holds the processor weight.</summary>
    public const string CpuUnits = "cpuunits";

    /// <summary>The parameter of a change that holds the network setting of the first cloud-init interface.</summary>
    public const string IpConfig0 = "ipconfig0";

    /// <summary>The parameter of a change that holds the name servers of cloud-init.</summary>
    public const string Nameserver = "nameserver";

    /// <summary>The parameter of a change that holds the search domain of cloud-init.</summary>
    public const string SearchDomain = "searchdomain";

    /// <summary>The member of a history sample that holds the time of the sample, in seconds since 1970.</summary>
    public const string SampleTime = "time";

    /// <summary>The member of a history sample that holds the bytes per second received.</summary>
    public const string NetIn = "netin";

    /// <summary>The member of a history sample that holds the bytes per second sent.</summary>
    public const string NetOut = "netout";

    /// <summary>The parameter of a history read that holds the period.</summary>
    public const string Timeframe = "timeframe";

    /// <summary>The parameter of a history read that holds how samples are consolidated.</summary>
    public const string ConsolidationFunction = "cf";

    /// <summary>The period of a history read that covers the last month.</summary>
    public const string TimeframeMonth = "month";

    /// <summary>The consolidation that gives the average rate of each sample.</summary>
    public const string Average = "AVERAGE";
}
