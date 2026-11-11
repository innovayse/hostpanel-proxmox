namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A setting of the plugin is malformed. Unlike every other exception of the plugin, a retry never helps: the operation
/// fails each time until an administrator corrects the setting, so the host should surface it instead of retrying. The
/// message names the setting problem and the line number, and nothing the line held.
/// </summary>
internal sealed class ProxmoxSettingException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">What is wrong, the line number and the expected form; built from fixed text only.</param>
    public ProxmoxSettingException(string message)
        : base(message)
    {
    }
}
