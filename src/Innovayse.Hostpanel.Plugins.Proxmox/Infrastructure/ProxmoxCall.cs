namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

/// <summary>
/// One call to send to Proxmox VE. It is a class and not a record because its arguments can hold a password, and a
/// record
/// prints every member: this one prints its operation name and nothing else.
/// </summary>
internal sealed class ProxmoxCall
{
    /// <summary>Initializes the call.</summary>
    /// <param name="method">GET and DELETE carry their arguments in the address, POST and PUT in a form body.</param>
    /// <param name="operation">The name of the call for a failure message, from <c>ProxmoxOperations</c>.</param>
    /// <param name="path">The path below the API root, with every segment escaped.</param>
    /// <param name="arguments">The arguments in clear text; a secret among them is only ever in a form body.</param>
    public ProxmoxCall(
        HttpMethod method,
        string operation,
        string path,
        IReadOnlyList<KeyValuePair<string, string>> arguments)
    {
        Method = method;
        Operation = operation;
        Path = path;
        Arguments = arguments;
    }

    /// <summary>Gets the HTTP method.</summary>
    public HttpMethod Method { get; }

    /// <summary>Gets the name of the call for a failure message.</summary>
    public string Operation { get; }

    /// <summary>Gets the path below the API root.</summary>
    public string Path { get; }

    /// <summary>Gets the arguments in clear text.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Arguments { get; }

    /// <summary>
    /// Gets a value indicating whether the arguments travel in a form body; otherwise they are in the address.
    /// </summary>
    public bool HasBody => Method == HttpMethod.Post || Method == HttpMethod.Put;

    /// <summary>Describes the call by its operation name, so no argument can reach a log line.</summary>
    /// <returns>The operation name.</returns>
    public override string ToString()
    {
        return Operation;
    }
}
