using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

/// <summary>Reads the JSON a Proxmox VE call answers, in the one place the shape of those answers is known.</summary>
internal static class ProxmoxReplyReader
{
    /// <summary>The message for a JSON value of a kind the reader has no rule for.</summary>
    private const string UnknownKindMessage = "The JSON value is of a kind the reader does not know.";

    /// <summary>Reads one answer.</summary>
    /// <param name="operation">The call, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer, for the failure message.</param>
    /// <param name="body">The answer body.</param>
    /// <returns>The <c>data</c> member, in the form it has; all empty for a <c>null</c> or boolean data.</returns>
    /// <exception cref="ProxmoxApiException">
    /// The body is not JSON, or it is not an object with a <c>data</c> member.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The <c>data</c> member is of a kind the reader does not know.
    /// </exception>
    public static ProxmoxReplyWire Read(string operation, int httpStatus, string body)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new ProxmoxApiException(operation, httpStatus, ProxmoxProblems.NotJson);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(ProxmoxFields.Data, out var data))
            {
                throw new ProxmoxApiException(operation, httpStatus, ProxmoxProblems.NotTheApi);
            }

            var empty = new ProxmoxReplyWire(httpStatus, null, null, []);
            return data.ValueKind switch
            {
                JsonValueKind.Object => new ProxmoxReplyWire(httpStatus, null, ReadObject(data), []),
                JsonValueKind.Array => new ProxmoxReplyWire(httpStatus, null, null, ReadItems(data)),
                JsonValueKind.String => new ProxmoxReplyWire(httpStatus, data.GetString(), null, []),
                JsonValueKind.Number => new ProxmoxReplyWire(httpStatus, data.GetRawText(), null, []),
                JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False => empty,
                _ => throw new InvalidOperationException(UnknownKindMessage),
            };
        }
    }

    /// <summary>Flattens a JSON object to its scalar members.</summary>
    /// <param name="element">The object.</param>
    /// <returns>The flattened object.</returns>
    /// <exception cref="InvalidOperationException">A member is of a kind the reader does not know.</exception>
    private static ProxmoxObjectWire ReadObject(JsonElement element)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var member in element.EnumerateObject())
        {
            var scalar = ScalarText(member.Value);
            if (scalar is not null)
            {
                fields[member.Name] = scalar;
            }
        }

        return new ProxmoxObjectWire(fields);
    }

    /// <summary>Reads the objects of an array.</summary>
    /// <param name="array">The array.</param>
    /// <returns>The objects in order; entries that are not objects are left out.</returns>
    /// <exception cref="InvalidOperationException">A member is of a kind the reader does not know.</exception>
    private static List<ProxmoxObjectWire> ReadItems(JsonElement array)
    {
        var items = new List<ProxmoxObjectWire>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
            {
                items.Add(ReadObject(item));
            }
        }

        return items;
    }

    /// <summary>Reads a JSON scalar as text.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// The text of a string, number or boolean, or <see langword="null"/> for an object, an array or a null.
    /// </returns>
    /// <exception cref="InvalidOperationException">The value is of a kind the reader does not know.</exception>
    private static string? ScalarText(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => ProxmoxFields.True,
            JsonValueKind.False => ProxmoxFields.False,
            JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Null => null,
            _ => throw new InvalidOperationException(UnknownKindMessage),
        };
    }
}
