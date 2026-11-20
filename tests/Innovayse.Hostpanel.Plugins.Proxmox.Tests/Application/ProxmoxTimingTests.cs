using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>How long a call waits for a task: the default, the operator's setting, and a setting that is wrong.</summary>
public sealed class ProxmoxTimingTests
{
    /// <summary>Missing and blank settings give the default wait of two minutes and a two second pause.</summary>
    /// <param name="text">The setting's text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void FromSetting_MissingOrBlank_IsTheDefault(string? text)
    {
        var timing = ProxmoxTiming.FromSetting(text);

        Assert.Equal(TimeSpan.FromSeconds(120), timing.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(2), timing.PollInterval);
    }

    /// <summary>A number in range sets the wait and leaves the pause.</summary>
    /// <param name="text">The setting's text.</param>
    /// <param name="seconds">The wait it means.</param>
    [Theory]
    [InlineData("30", 30)]
    [InlineData(" 600 ", 600)]
    [InlineData("3600", 3600)]
    public void FromSetting_NumberInRange_SetsTheTimeout(string text, int seconds)
    {
        var timing = ProxmoxTiming.FromSetting(text);

        Assert.Equal(TimeSpan.FromSeconds(seconds), timing.Timeout);
        Assert.Equal(ProxmoxTiming.Default.PollInterval, timing.PollInterval);
    }

    /// <summary>Anything else is a mistake in the settings, named without the value.</summary>
    /// <param name="text">The setting's text.</param>
    [Theory]
    [InlineData("29")]
    [InlineData("3601")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("two minutes")]
    public void FromSetting_NotAWholeNumberInRange_Throws(string text)
    {
        var thrown = Assert.Throws<ProxmoxSettingException>(() => ProxmoxTiming.FromSetting(text));

        Assert.DoesNotContain(text, thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The provider the host builds reads the setting, and a wrong one stops the call before a request is sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Provider_TimeoutSettingIsWrong_ThrowsBeforeARequest()
    {
        var cluster = new FakeProxmox();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["integration:proxmox:plans"] = ProviderHarness.SamplePlans,
                ["integration:proxmox:task_timeout_seconds"] = "soon",
            })
            .Build();
        var provider = new ProxmoxVirtualServerProvider(
            configuration,
            NullLogger<ProxmoxVirtualServerProvider>.Instance,
            new FakePanelTransport(cluster),
            new InMemoryPluginStore());

        var act = () => provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        await Assert.ThrowsAsync<ProxmoxSettingException>(act);
        Assert.Empty(cluster.Requests);
    }

    /// <summary>The provider the host builds works with no timeout setting saved.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Provider_NoTimeoutSetting_ListsPlansAsBefore()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["integration:proxmox:plans"] = ProviderHarness.SamplePlans,
            })
            .Build();
        var provider = new ProxmoxVirtualServerProvider(
            configuration,
            NullLogger<ProxmoxVirtualServerProvider>.Instance,
            new FakePanelTransport(new FakeProxmox()),
            new InMemoryPluginStore());

        var plans = await provider.ListPlansAsync(
            new VirtualServerCatalogContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, plans.Outcome);
        Assert.Equal(2, plans.Value?.Count);
    }
}
