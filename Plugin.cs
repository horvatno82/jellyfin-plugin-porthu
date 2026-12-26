using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.PortHu;

public sealed class Plugin : BasePlugin<PluginConfiguration>
{
    public static readonly Guid PluginId =
        new("d6e3a4b7-2c91-4f80-9a5e-71b0c6d82f43");

    public Plugin(
        IApplicationPaths applicationPaths,
        IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
    }

    public override Guid Id => PluginId;

    public override string Name => "Port.hu Metadata";

    public override string Description =>
        "Hungarian movie metadata provider using Port.hu.";
}
