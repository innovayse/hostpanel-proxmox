using System.Text;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>Reads the pixel size of a WebP image from its header, without decoding the picture.</summary>
internal static class WebpHeader
{
    /// <summary>The shortest file that holds a RIFF header and the size fields of every WebP form.</summary>
    private const int MinLength = 30;

    /// <summary>The mask of a 14 bit size field.</summary>
    private const int SizeMask = 0x3FFF;

    /// <summary>Reads the width and the height of a WebP image.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>
    /// The width and height, or <see langword="null"/> when the content is not a lossy, lossless or extended
    /// WebP image.
    /// </returns>
    public static (int Width, int Height)? ReadSize(byte[] bytes)
    {
        if (bytes.Length < MinLength
            || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF"
            || Encoding.ASCII.GetString(bytes, 8, 4) != "WEBP")
        {
            return null;
        }

        var chunk = Encoding.ASCII.GetString(bytes, 12, 4);
        if (chunk == "VP8 ")
        {
            return (BitConverter.ToUInt16(bytes, 26) & SizeMask, BitConverter.ToUInt16(bytes, 28) & SizeMask);
        }

        if (chunk == "VP8L")
        {
            var bits = BitConverter.ToUInt32(bytes, 21);
            return ((int)(bits & SizeMask) + 1, (int)((bits >> 14) & SizeMask) + 1);
        }

        if (chunk == "VP8X")
        {
            return (
                (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16)) + 1,
                (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16)) + 1);
        }

        return null;
    }
}
