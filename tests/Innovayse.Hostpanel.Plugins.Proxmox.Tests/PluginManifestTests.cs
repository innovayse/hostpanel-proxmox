using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(text, Options)
            ?? throw new InvalidOperationException("The manifest did not read.");
    }

    /// <summary>
    /// The manifest declares version 2, a provisioning plugin owned by Innovayse, and the id the provider names.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAV2ProvisioningPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Provisioning, manifest.Type);
        Assert.Equal(ProxmoxVirtualServerProvider.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("Innovayse", manifest.Author);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest promises the virtual server capabilities and lists a well formed server module, as the
    /// host requires.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheVirtualServerCapabilitiesAndAServerModule()
    {
        var manifest = Load();

        Assert.Equal(
            new[]
            {
                PluginCapabilities.VirtualServer,
                PluginCapabilities.VirtualServerList,
                PluginCapabilities.VirtualServerSnapshots,
                PluginCapabilities.VirtualServerBackups,
                PluginCapabilities.VirtualServerFirewall,
            },
            manifest.Capabilities.ToArray());
        Assert.Equal(new[] { "proxmox" }, manifest.ServerModules.ToArray());
        Assert.Empty(PluginServerModules.Validate(manifest.ServerModules));
    }

    /// <summary>
    /// The entry point names the provider class, and that class implements every contract the capabilities promise.
    /// </summary>
    [Fact]
    public void Manifest_EntryPointImplementsWhatTheCapabilitiesPromise()
    {
        var type = typeof(ProxmoxVirtualServerProvider).Assembly.GetType(Load().EntryPoint);

        Assert.Equal(typeof(ProxmoxVirtualServerProvider), type);
        Assert.True(typeof(IVirtualServerPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IVirtualServerListPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IVirtualServerSnapshotPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IVirtualServerBackupPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IVirtualServerFirewallPlugin).IsAssignableFrom(type));
    }

    /// <summary>
    /// The console is not declared: the contract carries one address that opens it, and Proxmox VE needs a ticket and a
    /// relay, so the capability is not promised and the operation answers that it is not supported.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Manifest_DoesNotDeclareTheConsole_AndTheOperationIsNotSupported()
    {
        var harness = new ProviderHarness();

        var result = await harness.Provider.CreateConsoleSessionAsync(
            ProviderHarness.Account(100),
            CancellationToken.None);

        Assert.DoesNotContain(PluginCapabilities.VirtualServerConsole, Load().Capabilities);
        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Empty(harness.Cluster.Requests);
    }

    /// <summary>
    /// The provider has the one public constructor the host activates, and it takes the configuration and
    /// the transport.
    /// </summary>
    [Fact]
    public void Provider_HasOnePublicConstructorThatTakesTheConfigurationAndTheTransport()
    {
        var constructor = Assert.Single(typeof(ProxmoxVirtualServerProvider).GetConstructors());

        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType.Name == "IConfiguration");
        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IPanelTransport));
    }

    /// <summary>The plans text is the one required setting, under the key the code reads.</summary>
    [Fact]
    public void Manifest_DeclaresTheRequiredPlansSetting()
    {
        var setting = Assert.Single(Load().GetSettings(), candidate => candidate.Key == ProxmoxConfigKeys.Plans);

        Assert.Equal(PluginSettingType.Textarea, setting.Type);
        Assert.True(setting.Required);
        Assert.Single(Load().GetSettings(), candidate => candidate.Required);
    }

    /// <summary>
    /// Every other setting is optional and declared under the key the code reads, with a range for the timeout, so the
    /// host shows what the plugin reads and a plugin with none saved works as before.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheOptionalSettingsTheCodeReads()
    {
        var settings = Load().GetSettings().ToDictionary(setting => setting.Key);

        Assert.Equal(PluginSettingType.Number, settings[ProxmoxConfigKeys.TaskTimeoutSeconds].Type);
        Assert.Equal(ProxmoxTiming.MinTimeoutSeconds, settings[ProxmoxConfigKeys.TaskTimeoutSeconds].Min);
        Assert.Equal(ProxmoxTiming.MaxTimeoutSeconds, settings[ProxmoxConfigKeys.TaskTimeoutSeconds].Max);
        foreach (var key in new[]
        {
            ProxmoxConfigKeys.CloneStorage,
            ProxmoxConfigKeys.ClonePool,
            ProxmoxConfigKeys.CloneTargetNode,
            ProxmoxConfigKeys.CloneFormat,
            ProxmoxConfigKeys.BackupStorage,
        })
        {
            Assert.Equal(PluginSettingType.Text, settings[key].Type);
        }

        Assert.Equal(7, settings.Count);
        Assert.DoesNotContain(settings.Values, setting => setting.Key != ProxmoxConfigKeys.Plans && setting.Required);
    }

    /// <summary>
    /// The plugin builds the address of a server with the SDK's address helper and implements the snapshot, backup and
    /// firewall interfaces, which need SDK 3.19.0 and so a host of 0.12.0 or later. On an older host the call fails with
    /// a missing method error.
    /// </summary>
    [Fact]
    public void Manifest_MinHostVersion_IsTheFirstHostThatShipsTheSdkMembersTheCodeCalls()
    {
        Assert.Equal("0.12.0", Load().MinHostVersion);
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(ProxmoxVirtualServerProvider).Assembly.GetName().Version;

        Assert.NotNull(assemblyVersion);
        Assert.Equal(
            Version.Parse(Load().Version),
            new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build));
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var sdk = typeof(ProxmoxVirtualServerProvider).Assembly
            .GetReferencedAssemblies()
            .Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version?.Major);
    }
}
