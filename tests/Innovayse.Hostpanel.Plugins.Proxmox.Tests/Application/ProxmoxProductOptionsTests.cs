using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The options a product carries override the plugin-wide placement settings on a create: an option replaces the
/// setting of the same name, a blank one and a key the plugin does not know change nothing, and an option that is not
/// an id is refused before anything changes.
/// </summary>
public sealed class ProxmoxProductOptionsTests
{
    /// <summary>Builds a harness with a storage and a pool saved as plugin-wide settings.</summary>
    /// <returns>The harness.</returns>
    private static ProviderHarness HarnessWithSettings()
    {
        return new ProviderHarness(
            ProviderHarness.SamplePlans,
            new Dictionary<string, string?> { ["clone_storage"] = "local-lvm", ["clone_pool"] = "customers" });
    }

    /// <summary>Builds a create for a product that carries options.</summary>
    /// <param name="options">The options of the product.</param>
    /// <returns>The create context.</returns>
    private static VirtualServerCreateContext CreateWith(IReadOnlyDictionary<string, string> options)
    {
        return ProviderHarness.Create() with { ProductOptions = options };
    }

    /// <summary>Finds the form of the clone call the plugin sent.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The form arguments of the first clone.</returns>
    private static IReadOnlyDictionary<string, string> CloneForm(ProviderHarness harness)
    {
        return harness.Cluster.Requests
            .First(request => request.Path.EndsWith("/clone", StringComparison.Ordinal))
            .Form;
    }

    /// <summary>An option replaces the setting of the same name, and the setting of another name stays.</summary>
    [Fact]
    public async Task Create_Option_OverridesTheSettingOfTheSameName()
    {
        var harness = HarnessWithSettings();

        var result = await harness.Provider.CreateServerAsync(
            CreateWith(new Dictionary<string, string> { ["clone_storage"] = "fast-ssd" }),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var form = CloneForm(harness);
        Assert.Equal("fast-ssd", form["storage"]);
        Assert.Equal("customers", form["pool"]);
    }

    /// <summary>A blank option and a key the plugin does not know leave the settings as they are.</summary>
    [Fact]
    public async Task Create_BlankOptionAndUnknownKey_ChangeNothing()
    {
        var harness = HarnessWithSettings();

        var result = await harness.Provider.CreateServerAsync(
            CreateWith(new Dictionary<string, string> { ["clone_storage"] = "  ", ["region"] = "eu" }),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("local-lvm", CloneForm(harness)["storage"]);
    }

    /// <summary>A product without options behaves as before.</summary>
    [Fact]
    public async Task Create_NoOptions_UsesTheSettings()
    {
        var harness = HarnessWithSettings();

        await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal("local-lvm", CloneForm(harness)["storage"]);
    }

    /// <summary>
    /// An option that is not an id of its kind is refused with the other reason before an id is taken or anything is
    /// cloned.
    /// </summary>
    /// <param name="key">The key of the option.</param>
    /// <param name="value">The value of the option.</param>
    [Theory]
    [InlineData("clone_storage", "bad storage")]
    [InlineData("clone_pool", "_pool")]
    [InlineData("clone_target_node", "pve.2")]
    [InlineData("clone_format", "QCOW2")]
    public async Task Create_InvalidOption_IsRefusedBeforeAnythingChanges(string key, string value)
    {
        var harness = HarnessWithSettings();

        var result = await harness.Provider.CreateServerAsync(
            CreateWith(new Dictionary<string, string> { [key] = value }),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(harness.Cluster.Changes);
        Assert.DoesNotContain(
            harness.Cluster.Requests,
            request => request.Path.EndsWith("/nextid", StringComparison.Ordinal));
    }
}
