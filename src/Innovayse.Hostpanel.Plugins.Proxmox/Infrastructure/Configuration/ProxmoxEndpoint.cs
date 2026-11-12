using System.Globalization;
using Hostpanel.Sdk.Plugins.Diagnostics;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

/// <summary>
/// Where one Proxmox VE cluster answers and the API token the plugin signs its requests with. The server's user name
/// holds the full token id (<c>user@realm!tokenid</c>) and its API token holds the secret; both go in one authorization
/// header. The secret is kept private, never appears in <see cref="ToString"/> and never goes into an address.
/// </summary>
internal sealed class ProxmoxEndpoint
{
    /// <summary>The scheme of every address: the token never travels over plain HTTP.</summary>
    private const string SecureScheme = "https";

    /// <summary>
    /// The path every call of the JSON API sits under; it ends in a slash so a relative path joins to it.
    /// </summary>
    private const string ApiPath = "/api2/json/";

    /// <summary>The lowest TCP port a server address may carry.</summary>
    private const int MinPort = 1;

    /// <summary>The highest TCP port a server address may carry.</summary>
    private const int MaxPort = 65535;

    /// <summary>The separator between query arguments.</summary>
    private const string QuerySeparator = "&";

    /// <summary>The separator between the name and the value of a query argument.</summary>
    private const string QueryPairSeparator = "=";

    /// <summary>The description of the endpoint for a log line; the token is never part of it.</summary>
    private const string DescriptionFormat = "ProxmoxEndpoint {{ BaseAddress = {0}, Authorization = {1} }}";

    /// <summary>The name of the header the token travels in.</summary>
    private const string AuthorizationHeader = "Authorization";

    /// <summary>
    /// The start of the header value; Proxmox VE reads <c>PVEAPIToken=id=secret</c> with no space after the scheme.
    /// </summary>
    private const string TokenPrefix = "PVEAPIToken=";

    /// <summary>The character between the token id and the secret.</summary>
    private const char SecretSeparator = '=';

    /// <summary>The character between the user and the realm in a token id.</summary>
    private const char RealmSeparator = '@';

    /// <summary>The character between the realm and the token name in a token id.</summary>
    private const char TokenNameSeparator = '!';

    /// <summary>The message of a header the request refused to carry; it names nothing of the token.</summary>
    private const string HeaderRefusedMessage = "The authorization header could not be added to the request.";

    /// <summary>
    /// The complete header value, secret included; kept private so only <see cref="Authorize"/> reads it.
    /// </summary>
    private readonly string _authorization;

    /// <summary>Initializes the endpoint.</summary>
    /// <param name="baseAddress">The address of the JSON API, ending in a slash.</param>
    /// <param name="authorization">The complete header value.</param>
    private ProxmoxEndpoint(Uri baseAddress, string authorization)
    {
        BaseAddress = baseAddress;
        _authorization = authorization;
    }

    /// <summary>Gets the address of the JSON API, ending in a slash.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Builds the endpoint of a server the host saved.</summary>
    /// <param name="server">
    /// The server: host name, optional port, the HTTPS setting, the token id in the user name and the secret in the
    /// API token.
    /// </param>
    /// <returns>
    /// The endpoint, or <see langword="null"/> when the host name, the port, the token id or the secret cannot be used.
    /// </returns>
    public static ProxmoxEndpoint? TryCreate(PanelServerConnection server)
    {
        // A token sent over plain HTTP could be read on the way, so a server saved without SSL gets no endpoint.
        if (!server.UseSsl || !IsTokenId(server.Username) || !IsSecret(server.ApiToken))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(server.Hostname) || Uri.CheckHostName(server.Hostname) == UriHostNameType.Unknown)
        {
            return null;
        }

        var port = server.Port ?? ProxmoxConnectionDefaults.Port;
        if (port is < MinPort or > MaxPort)
        {
            return null;
        }

        var baseAddress = new UriBuilder(SecureScheme, server.Hostname, port) { Path = ApiPath }.Uri;
        return new ProxmoxEndpoint(baseAddress, TokenPrefix + server.Username + SecretSeparator + server.ApiToken);
    }

    /// <summary>Builds the address of a call.</summary>
    /// <param name="relativePath">The path below the API root, with every segment already escaped.</param>
    /// <param name="query">
    /// The query arguments, holding every name and value in clear text; empty for none. Never a secret.
    /// </param>
    /// <returns>The absolute address with the arguments escaped.</returns>
    public Uri BuildUri(string relativePath, IEnumerable<KeyValuePair<string, string>> query)
    {
        var text = string.Join(
            QuerySeparator,
            query.Select(pair =>
                Uri.EscapeDataString(pair.Key) + QueryPairSeparator + Uri.EscapeDataString(pair.Value)));
        return new UriBuilder(new Uri(BaseAddress, relativePath)) { Query = text }.Uri;
    }

    /// <summary>Puts the token on a request.</summary>
    /// <param name="message">The request.</param>
    /// <exception cref="InvalidOperationException">The request refused the header.</exception>
    public void Authorize(HttpRequestMessage message)
    {
        if (!message.Headers.TryAddWithoutValidation(AuthorizationHeader, _authorization))
        {
            throw new InvalidOperationException(HeaderRefusedMessage);
        }
    }

    /// <summary>
    /// Describes the endpoint without its secret, so a log line or a failed assertion cannot leak it.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return string.Format(CultureInfo.InvariantCulture, DescriptionFormat, BaseAddress, SecretMask.Text);
    }

    /// <summary>
    /// Tells whether a text can be a token id: a user, a realm and a token name, with nothing that would break
    /// the header.
    /// </summary>
    /// <param name="tokenId">The saved user name, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> for <c>user@realm!name</c> with no white space, control character or equals sign.
    /// </returns>
    private static bool IsTokenId(string? tokenId)
    {
        if (string.IsNullOrWhiteSpace(tokenId))
        {
            return false;
        }

        var realm = tokenId.IndexOf(RealmSeparator);
        var name = tokenId.IndexOf(TokenNameSeparator);
        if (realm <= 0 || name <= realm + 1 || name == tokenId.Length - 1)
        {
            return false;
        }

        return tokenId.All(
            character => !char.IsWhiteSpace(character) && !char.IsControl(character) && character != SecretSeparator);
    }

    /// <summary>
    /// Tells whether a text can be a token secret: it is not empty and holds no white space or control character.
    /// </summary>
    /// <param name="secret">The saved API token, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the secret can travel in a header.</returns>
    private static bool IsSecret(string? secret)
    {
        return !string.IsNullOrEmpty(secret)
            && secret.All(character => !char.IsWhiteSpace(character) && !char.IsControl(character));
    }
}
