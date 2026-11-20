using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// Where a clone goes: the storage, pool, format and node the operator saved are sent on the clone and used for what
/// follows, a mistake in them stops the create or the rebuild before anything changes, and no setting means the
/// platform's own choice.
/// </summary>
public sealed class ProxmoxPlacementTests
{
    /// <summary>Builds a harness with placement settings saved.</summary>
    /// <param name="storage">The storage setting, or <see langword="null"/>.</param>
    /// <param name="pool">The pool setting, or <see langword="null"/>.</param>
    /// <param name="node">The target node setting, or <see langword="null"/>.</param>
    /// <param name="format">The format setting, or <see langword="null"/>.</param>
    /// <returns>The harness.</returns>
    private static ProviderHarness HarnessWith(
        string? storage = null,
        string? pool = null,
        string? node = null,
        string? format = null)
    {
        return new ProviderHarness(
            ProviderHarness.SamplePlans,
            new Dictionary<string, string?>
            {
                ["clone_storage"] = storage,
                ["clone_pool"] = pool,
                ["clone_target_node"] = node,
                ["clone_format"] = format,
            });
    }

    /// <summary>Finds the form of the clone call the plugin sent.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The form arguments of the first clone.</returns>
    private static IReadOnlyDictionary<string, string> CloneForm(ProviderHarness harness)
    {
        var clone = harness.Cluster.Requests.First(
            request => request.Path.EndsWith("/clone", StringComparison.Ordinal));
        return clone.Form;
    }

    /// <summary>With nothing saved the clone names no storage, pool, format or target.</summary>
    [Fact]
    public async Task Create_NoPlacementSaved_LeavesEveryChoiceToThePlatform()
    {
        var harness = HarnessWith();

        await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        var form = CloneForm(harness);
        Assert.DoesNotContain("storage", form.Keys);
        Assert.DoesNotContain("pool", form.Keys);
        Assert.DoesNotContain("format", form.Keys);
        Assert.DoesNotContain("target", form.Keys);
    }

    /// <summary>Blank settings are the same as none: nothing is sent.</summary>
    [Fact]
    public async Task Create_BlankPlacementSaved_SendsNothing()
    {
        var harness = HarnessWith("  ", "", " ", "  ");

        await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        var form = CloneForm(harness);
        Assert.DoesNotContain("storage", form.Keys);
        Assert.DoesNotContain("pool", form.Keys);
        Assert.DoesNotContain("format", form.Keys);
        Assert.DoesNotContain("target", form.Keys);
    }

    /// <summary>The storage, the pool and the format are sent on the clone.</summary>
    [Fact]
    public async Task Create_PlacementSaved_SendsStoragePoolAndFormatOnTheClone()
    {
        var harness = HarnessWith(" local-lvm ", "customers", format: "qcow2");

        var result = await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var form = CloneForm(harness);
        Assert.Equal("local-lvm", form["storage"]);
        Assert.Equal("customers", form["pool"]);
        Assert.Equal("qcow2", form["format"]);
        Assert.DoesNotContain("target", form.Keys);
    }

    /// <summary>
    /// A target node other than the template's is sent, and everything after the clone is done on that node.
    /// </summary>
    [Fact]
    public async Task Create_TargetNode_ClonesThereAndFinishesOnThatNode()
    {
        var harness = HarnessWith(node: "pve2");

        var result = await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("pve2", CloneForm(harness)["target"]);
        Assert.Equal("pve2", harness.Cluster.Find(100)?.Node);
        Assert.Contains("PUT nodes/pve2/qemu/100/config", harness.Cluster.ChangeLines);
        Assert.Contains("POST nodes/pve2/qemu/100/status/start", harness.Cluster.ChangeLines);
        Assert.True(harness.Cluster.Find(100)?.Running);
    }

    /// <summary>The template's own node is never named as a target, because the platform refuses that.</summary>
    [Fact]
    public async Task Create_TargetNodeIsTheTemplatesNode_SendsNoTarget()
    {
        var harness = HarnessWith(node: FakeProxmox.DefaultNode);

        var result = await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.DoesNotContain("target", CloneForm(harness).Keys);
    }

    /// <summary>
    /// A setting that is not an id the platform accepts stops the create before any call changes anything.
    /// </summary>
    /// <param name="storage">The storage setting.</param>
    /// <param name="pool">The pool setting.</param>
    /// <param name="node">The node setting.</param>
    /// <param name="format">The format setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("1storage", null, null, null)]
    [InlineData("local lvm", null, null, null)]
    [InlineData(null, "pool/one", null, null)]
    [InlineData(null, null, "pve_2", null)]
    [InlineData(null, null, "-pve", null)]
    [InlineData(null, null, null, "ext4")]
    public async Task Create_PlacementIsMalformed_ThrowsBeforeAnythingChanges(
        string? storage,
        string? pool,
        string? node,
        string? format)
    {
        var harness = HarnessWith(storage, pool, node, format);

        var act = () => harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        var thrown = await Assert.ThrowsAsync<ProxmoxSettingException>(act);
        Assert.Empty(harness.Cluster.Changes);
        Assert.Equal(0, harness.Cluster.Count(HttpMethod.Get, "nextid"));
        var value = storage ?? pool ?? node ?? format ?? string.Empty;
        Assert.DoesNotContain(value, thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A rebuild reads the placement before it deletes the machine, so a mistake in the settings never stops it half
    /// way.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Rebuild_PlacementIsMalformed_ThrowsBeforeTheDelete()
    {
        var harness = HarnessWith(format: "ext4");
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var act = () => harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);

        await Assert.ThrowsAsync<ProxmoxSettingException>(act);
        Assert.DoesNotContain(harness.Cluster.Changes, request => request.Method == HttpMethod.Delete);
        Assert.NotNull(harness.Cluster.Find(100));
    }

    /// <summary>
    /// A rebuild clones with the saved placement and finishes the new machine on the node it went to.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Rebuild_PlacementSaved_ClonesWithItAndFinishesOnTheTargetNode()
    {
        var harness = HarnessWith("local-lvm", node: "pve2");
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var form = CloneForm(harness);
        Assert.Equal("local-lvm", form["storage"]);
        Assert.Equal("pve2", form["target"]);
        Assert.Equal("pve2", harness.Cluster.Find(100)?.Node);
    }
}
