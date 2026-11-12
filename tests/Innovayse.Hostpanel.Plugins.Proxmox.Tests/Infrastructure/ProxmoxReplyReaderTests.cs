using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The one place the shape of a Proxmox VE answer is known.</summary>
public sealed class ProxmoxReplyReaderTests
{
    /// <summary>
    /// An object is flattened to its scalar members; numbers keep their digits and nested members are left out.
    /// </summary>
    [Fact]
    public void Read_Object_FlattensScalars()
    {
        var reply = ProxmoxReplyReader.Read(
            "op",
            200,
            "{\"data\":{\"a\":\"x\",\"b\":2,\"c\":0.25,\"d\":true,\"e\":{\"f\":1},\"g\":null}}");

        var wire = reply.Object;
        Assert.NotNull(wire);
        Assert.Equal("x", wire.Text("a"));
        Assert.Equal(2, wire.Integer("b"));
        Assert.Equal(0.25, wire.Number("c"));
        Assert.True(wire.Flag("d"));
        Assert.Null(wire.Text("e"));
        Assert.Null(wire.Text("g"));
    }

    /// <summary>A list keeps its objects and drops entries that are not objects.</summary>
    [Fact]
    public void Read_List_KeepsObjectsOnly()
    {
        var reply = ProxmoxReplyReader.Read("op", 200, "{\"data\":[{\"vmid\":100},5,{\"vmid\":101}]}");

        Assert.Equal(2, reply.Items.Count);
        Assert.Equal(101, reply.Items[1].Integer("vmid"));
    }

    /// <summary>A string or a number data is the value, and a null or boolean data is empty.</summary>
    [Fact]
    public void Read_ScalarAndNullData_AreHandled()
    {
        foreach (var body in new[] { "{\"data\":true}", "{\"data\":false}" })
        {
            var flag = ProxmoxReplyReader.Read("op", 200, body);
            Assert.Null(flag.Value);
            Assert.Null(flag.Object);
            Assert.Empty(flag.Items);
        }

        Assert.Equal("UPID:x", ProxmoxReplyReader.Read("op", 200, "{\"data\":\"UPID:x\"}").Value);
        Assert.Equal("100", ProxmoxReplyReader.Read("op", 200, "{\"data\":100}").Value);
        var empty = ProxmoxReplyReader.Read("op", 200, "{\"data\":null}");
        Assert.Null(empty.Value);
        Assert.Null(empty.Object);
        Assert.Empty(empty.Items);
    }

    /// <summary>
    /// A figure written with a fraction is a whole number when the fraction is zero, and not otherwise.
    /// </summary>
    [Fact]
    public void Long_FractionFigures_AreReadStrictly()
    {
        var wire = ProxmoxReplyReader.Read(
            "op",
            200,
            "{\"data\":{\"a\":2.0,\"b\":2.5,\"c\":\"abc\",\"d\":99999999999}}").Object;

        Assert.Equal(2L, wire?.Long("a"));
        Assert.Null(wire?.Long("b"));
        Assert.Null(wire?.Long("c"));
        Assert.Null(wire?.Integer("d"));
    }

    /// <summary>
    /// A body that is not an object with a data member is a failure whose message holds none of the body.
    /// </summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("[]")]
    [InlineData("{\"nodata\":1}")]
    public void Read_NotTheApi_Throws(string body)
    {
        var exception = Assert.Throws<ProxmoxApiException>(() => ProxmoxReplyReader.Read("op", 200, body));

        Assert.DoesNotContain("not json at all", exception.Message, StringComparison.Ordinal);
        Assert.Contains("op", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Not a number and infinity are not figures: they read as missing, as a whole number or a decimal.
    /// </summary>
    [Fact]
    public void NumberAndLong_NanAndInfinity_AreNull()
    {
        var wire = ProxmoxReplyReader.Read(
            "op",
            200,
            "{\"data\":{\"a\":\"NaN\",\"b\":\"Infinity\",\"c\":\"-Infinity\"}}").Object;

        Assert.NotNull(wire);
        Assert.All(new[] { "a", "b", "c" }, name => Assert.Null(wire.Number(name)));
        Assert.All(new[] { "a", "b", "c" }, name => Assert.Null(wire.Long(name)));
    }
}
