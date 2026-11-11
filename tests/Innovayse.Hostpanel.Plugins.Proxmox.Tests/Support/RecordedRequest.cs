namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>One request the plugin sent to the fake Proxmox VE, captured for assertions.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path below the API root, decoded.</param>
/// <param name="Address">The complete address as it was sent, escapes kept; a test proves no secret is in it.</param>
/// <param name="Query">The query arguments, names and values decoded.</param>
/// <param name="Form">The form body arguments, names and values decoded; empty when there was no form.</param>
/// <param name="Authorization">The authorization header value as sent; empty when the request carried none.</param>
internal sealed record RecordedRequest(
    HttpMethod Method,
    string Path,
    string Address,
    IReadOnlyDictionary<string, string> Query,
    IReadOnlyDictionary<string, string> Form,
    string Authorization);
