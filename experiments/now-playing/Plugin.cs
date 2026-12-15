using System;
using System.Collections.Generic;
using System.Globalization;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.InternetRadioNowPlaying;

/// <summary>
/// Test plugin: reads the current song of Internet Radio stations (Radio France API or the stream's
/// ICY titles) and shows it on a test page. See docs/dev-notes/song-data-sources.md.
/// </summary>
public class Plugin : BasePlugin<BasePluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    /// <param name="xmlSerializer">The XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
    }

    /// <inheritdoc />
    public override string Name => "Internet Radio Now Playing (test)";

    /// <inheritdoc />
    public override string Description => "Reads the current song of Internet Radio stations. Test build: results show on this plugin's page.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("3f0d7c52-6a7e-4b8e-9d2a-5c1e8b4f7a10");

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Web.configPage.html", GetType().Namespace),
            },
        ];
    }
}
