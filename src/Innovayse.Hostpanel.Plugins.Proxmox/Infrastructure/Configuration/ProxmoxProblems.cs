namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

/// <summary>
/// What is wrong with an answer of Proxmox VE, in words that carry no platform text. They go into the message of a
/// <c>ProxmoxApiException</c> and nowhere else.
/// </summary>
internal static class ProxmoxProblems
{
    /// <summary>The body is not JSON.</summary>
    public const string NotJson = "the answer is not JSON";

    /// <summary>The body is JSON but not an object with a data member.</summary>
    public const string NotTheApi = "the answer is not an object with a data member";

    /// <summary>The status is not a success.</summary>
    public const string UnexpectedStatus = "unexpected status";

    /// <summary>The version answer holds no version.</summary>
    public const string NoVersion = "the answer holds no version";

    /// <summary>The configuration answer holds no configuration.</summary>
    public const string NoConfiguration = "the answer holds no configuration";

    /// <summary>The status answer holds no status.</summary>
    public const string NoStatus = "the answer holds no status";

    /// <summary>The next id answer holds no machine id.</summary>
    public const string NoMachineId = "the answer holds no machine id";

    /// <summary>A call that starts a task answered no task id.</summary>
    public const string NoTaskId = "the answer holds no task id";

    /// <summary>The task status answer holds no status.</summary>
    public const string NoTaskStatus = "the answer holds no task status";

    /// <summary>The task status is neither running nor stopped.</summary>
    public const string UnknownTaskStatus = "the task status is neither running nor stopped";

    /// <summary>An entry of the resource list holds no machine id.</summary>
    public const string EntryWithoutId = "an entry holds no machine id";

    /// <summary>An entry of the resource list holds no node.</summary>
    public const string EntryWithoutNode = "an entry holds no node";

    /// <summary>An entry of a snapshot, backup or firewall listing holds no name, volume id or position.</summary>
    public const string EntryWithoutKey = "an entry holds no name, volume or position";

    /// <summary>The firewall options answer holds no options.</summary>
    public const string NoFirewallOptions = "the answer holds no firewall options";
}
