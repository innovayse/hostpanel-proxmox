namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The rule for a root password before it is sent to Proxmox VE, which does not judge it itself.</summary>
internal static class ProxmoxRootPasswords
{
    /// <summary>
    /// Tells whether a password can be set: it is not empty and holds no control character, such as a line break.
    /// </summary>
    /// <param name="password">The password, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the password is acceptable.</returns>
    public static bool IsAcceptable(string? password)
    {
        return !string.IsNullOrWhiteSpace(password) && !password.Any(char.IsControl);
    }
}
