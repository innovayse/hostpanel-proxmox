using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The plans setting.</summary>
public sealed class ProxmoxPlanCatalogueTests
{
    /// <summary>
    /// Plans are read in order, blank lines and carriage returns are ignored, and sizes are converted.
    /// </summary>
    [Fact]
    public void Parse_ReadsPlansInOrder()
    {
        var catalogue = ProxmoxPlanCatalogue.Parse("starter, 1, 1024, 20\r\n\r\n business ,2,4096,80\n");

        Assert.Equal(new[] { "starter", "business" }, catalogue.Plans.Select(plan => plan.Name).ToArray());
        Assert.Equal(new ProxmoxSizing(2, 4096, 80L * ProxmoxSizes.BytesPerGiB), catalogue.Find("business")?.Sizing);
        Assert.Null(catalogue.Find("Business"));
    }

    /// <summary>No text is an empty catalogue.</summary>
    [Fact]
    public void Parse_Nothing_IsEmpty()
    {
        Assert.Empty(ProxmoxPlanCatalogue.Parse(null).Plans);
        Assert.Empty(ProxmoxPlanCatalogue.Parse(" \n ").Plans);
    }

    /// <summary>A bad line throws, naming only its number and none of its text.</summary>
    /// <param name="text">The setting text.</param>
    /// <param name="line">The line number the message names.</param>
    [Theory]
    [InlineData("starter, 1, 1024", 1)]
    [InlineData("ok, 1, 1, 1\nstarter, 1, 1024, 20, 5", 2)]
    [InlineData(", 1, 1, 1", 1)]
    [InlineData("a, 0, 1, 1", 1)]
    [InlineData("a, 1, -1, 1", 1)]
    [InlineData("a, 1, 1, x", 1)]
    [InlineData("a, 1, 1, 1\na, 2, 2, 2", 2)]
    public void Parse_BadLine_ThrowsWithTheLineNumber(string text, int line)
    {
        var exception = Assert.Throws<FormatException>(() => ProxmoxPlanCatalogue.Parse(text));

        Assert.Equal($"The plans setting is malformed at line {line}.", exception.Message);
    }

    /// <summary>
    /// A machine fits a plan on equal processors and memory and at least its disk; the largest disk wins, and a tie
    /// names nothing.
    /// </summary>
    [Fact]
    public void Match_PicksTheBestFittingPlan()
    {
        var catalogue = ProxmoxPlanCatalogue.Parse("s, 1, 1024, 20\nl, 1, 1024, 40\nt1, 2, 1024, 10\nt2, 2, 1024, 10");
        const long Memory = 1024L * ProxmoxSizes.BytesPerMiB;

        Assert.Equal("s", catalogue.Match(1, Memory, 30L * ProxmoxSizes.BytesPerGiB));
        Assert.Equal("l", catalogue.Match(1, Memory, 40L * ProxmoxSizes.BytesPerGiB));
        Assert.Null(catalogue.Match(1, Memory, 10L * ProxmoxSizes.BytesPerGiB));
        Assert.Null(catalogue.Match(2, Memory, 10L * ProxmoxSizes.BytesPerGiB));
        Assert.Null(catalogue.Match(null, Memory, 40L * ProxmoxSizes.BytesPerGiB));
    }
}
