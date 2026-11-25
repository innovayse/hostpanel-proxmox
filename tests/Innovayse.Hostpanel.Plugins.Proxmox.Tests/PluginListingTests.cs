using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests;

/// <summary>
/// What the marketplace shows for the plugin: the tags in <c>plugin.json</c> and the cover image in the
/// <c>screenshots</c> folder that ships in the package. The marketplace refuses a package whose tags or images break
/// its rules, so these tests fail first, in this repository, instead of at publish time.
/// </summary>
public sealed partial class PluginListingTests
{
    /// <summary>The most tags a manifest may list.</summary>
    private const int MaxTags = 10;

    /// <summary>The largest screenshot the marketplace accepts, in bytes (2 MiB).</summary>
    private const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>The largest side of a screenshot the marketplace accepts, in pixels.</summary>
    private const int MaxSidePixels = 8000;

    /// <summary>The width every picture in the package is drawn at, in pixels.</summary>
    private const int ExpectedWidth = 1600;

    /// <summary>The height every picture in the package is drawn at, in pixels.</summary>
    private const int ExpectedHeight = 1000;

    /// <summary>
    /// The SHA-256 of the artwork of the official full lockup, as <see cref="ArtworkHash"/> reads it.
    /// </summary>
    private const string LockupArtworkHash = "4bd962a77eecae437dffb1139c1ae9b3eb852e930a705ce5c731d234c4594659";

    /// <summary>The smallest side, in pixels, the official app icon may have.</summary>
    private const int MinIconSide = 32;

    /// <summary>The eight bytes every PNG file starts with.</summary>
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The separator between two attribute values in the text that is hashed.</summary>
    private const char ArtworkSeparator = (char)10;

    /// <summary>The cover file name.</summary>
    private const string CoverFile = "proxmox-cover.webp";

    /// <summary>
    /// An attribute that draws the artwork of an SVG: the path data, the style (which holds the colours), a transform
    /// or the viewBox.
    /// </summary>
    /// <returns>The pattern; its first group is the value of the attribute.</returns>
    [GeneratedRegex("\\s(?:d|style|transform|viewBox)=\"([^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex ArtworkPattern();

    /// <summary>A tag: 2 to 30 lowercase letters, digits or hyphens.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[a-z0-9-]{2,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    /// <summary>Reads the tags of the manifest as written in the repository.</summary>
    /// <returns>The tags, or an empty list when the manifest lists none.</returns>
    private static List<string> ReadTags()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        if (!manifest.RootElement.TryGetProperty("tags", out var tags))
        {
            return [];
        }

        return tags.EnumerateArray().Select(tag => tag.GetString() ?? string.Empty).ToList();
    }

    /// <summary>Collapses every run of white space of a text to one space and trims it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The collapsed text.</returns>
    private static string Collapse(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Hashes everything that draws an SVG, in document order: the path data of every shape, the styles with their
    /// colours, the transforms and the viewBox, with the white space inside each value collapsed. The ids, the title
    /// and the role are not part of it.
    /// </summary>
    /// <param name="svg">The SVG text.</param>
    /// <returns>The SHA-256 as lower case hex.</returns>
    private static string ArtworkHash(string svg)
    {
        var values = ArtworkPattern().Matches(svg)
            .Select(match => Collapse(match.Groups[1].Value));
        var bytes = Encoding.UTF8.GetBytes(string.Join(ArtworkSeparator, values));
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    /// <summary>The manifest lists one to ten tags, each well formed, none twice.</summary>
    [Fact]
    public void Manifest_ListsWellFormedTags()
    {
        var tags = ReadTags();

        Assert.NotEmpty(tags);
        Assert.True(tags.Count <= MaxTags, "A manifest lists at most 10 tags.");
        Assert.Equal(tags.Count, tags.Distinct().Count());
        Assert.All(tags, tag => Assert.Matches(TagPattern(), tag));
    }

    /// <summary>
    /// Every image in the screenshots folder is a real WebP inside the marketplace limits, there are at most ten, and
    /// each has its editable SVG source in the design folder.
    /// </summary>
    [Fact]
    public void Screenshots_AreWithinTheMarketplaceLimitsAndHaveSources()
    {
        const int maxScreenshots = 10;
        var files = Directory.GetFiles(Path.Combine(RepositoryFiles.Root(), "screenshots"), "*.webp");

        Assert.InRange(files.Length, 2, maxScreenshots);
        Assert.Contains(CoverFile, files.Select(file => Path.GetFileName(file)));
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            var size = WebpHeader.ReadSize(bytes);

            Assert.InRange(bytes.Length, 1, MaxImageBytes);
            Assert.NotNull(size);
            Assert.InRange(size!.Value.Width, 1, MaxSidePixels);
            Assert.InRange(size.Value.Height, 1, MaxSidePixels);
            Assert.Equal(ExpectedWidth, size.Value.Width);
            Assert.Equal(ExpectedHeight, size.Value.Height);
            Assert.True(
                File.Exists(
                    Path.Combine(RepositoryFiles.Root(), "design", Path.GetFileNameWithoutExtension(file) + ".svg")),
                file + " needs its SVG source");
        }
    }

    /// <summary>
    /// The icon the manifest names is the brand's official square app icon: a PNG (by its signature) whose width
    /// equals its height and is at least <see cref="MinIconSide"/> pixels, so the marketplace and the host can show it
    /// at small sizes and on dark backgrounds.
    /// </summary>
    [Fact]
    public void Icon_IsTheOfficialSquarePng()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        Assert.Equal("assets/icon.png", manifest.RootElement.GetProperty("icon").GetString());

        var path = Path.Combine(
            RepositoryFiles.Root(),
            "src",
            "Innovayse.Hostpanel.Plugins.Proxmox",
            "assets",
            "icon.png");

        Assert.True(File.Exists(path));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(PngSignature, bytes.Take(PngSignature.Length));

        // The IHDR chunk follows the 8-byte signature and the 8-byte chunk header; width then height, big endian.
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        Assert.Equal(width, height);
        Assert.True(width >= MinIconSide);
    }

    /// <summary>
    /// The logo file kept in the design folder is the official full lockup: its path data, colours, transforms and
    /// viewBox hash to the value of the official file, so a redrawn, recoloured, moved or rescaled shape fails here.
    /// White space inside a value is not part of it.
    /// </summary>
    [Fact]
    public void Logo_HasTheOfficialArtwork()
    {
        var text = File.ReadAllText(Path.Combine(RepositoryFiles.Root(), "design", "proxmox-logo.svg"));

        Assert.Equal(LockupArtworkHash, ArtworkHash(text));
        Assert.Contains("role=\"img\"", text, StringComparison.Ordinal);
    }
}
