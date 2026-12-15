using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.NowPlaying;

/// <summary>
/// Adds one script tag to the Jellyfin web client's index.html as the server sends it, so the web
/// player (and the Android app, which shows the same page) can show the current song. The file on
/// disk is not changed; removing the plugin removes the script.
/// </summary>
public sealed class WebScriptFilter : IStartupFilter
{
    /// <summary>The tag added before &lt;/body&gt;. Relative to /web/, so it works with a base URL.</summary>
    public const string ScriptTag = "<script defer src=\"../InternetRadio/NowPlaying/ClientScript\"></script>";

    private readonly ILogger<WebScriptFilter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebScriptFilter"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public WebScriptFilter(ILogger<WebScriptFilter> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (!IsIndexRequest(context.Request) || Plugin.Instance?.Configuration.ShowNowPlaying == false)
                {
                    await nextMiddleware().ConfigureAwait(false);
                    return;
                }

                // Ask for the whole, uncompressed page so the tag can be added.
                context.Request.Headers.Remove("Accept-Encoding");
                context.Request.Headers.Remove("If-None-Match");
                context.Request.Headers.Remove("If-Modified-Since");
                context.Request.Headers.Remove("Range");

                var original = context.Response.Body;
                using var buffer = new MemoryStream();
                context.Response.Body = buffer;
                try
                {
                    await nextMiddleware().ConfigureAwait(false);
                }
                finally
                {
                    context.Response.Body = original;
                }

                var bytes = buffer.ToArray();
                var isHtml = context.Response.StatusCode == StatusCodes.Status200OK
                    && (context.Response.ContentType?.Contains("text/html", StringComparison.OrdinalIgnoreCase) ?? false)
                    && !context.Response.Headers.ContainsKey("Content-Encoding");
                if (isHtml)
                {
                    var html = Encoding.UTF8.GetString(bytes);
                    var at = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                    if (at >= 0 && !html.Contains(ScriptTag, StringComparison.Ordinal))
                    {
                        bytes = Encoding.UTF8.GetBytes(html.Insert(at, ScriptTag));
                        context.Response.Headers.Remove("ETag");
                        context.Response.Headers.Remove("Last-Modified");
                        context.Response.Headers.CacheControl = "no-cache";
                    }
                    else if (at < 0)
                    {
                        _logger.LogWarning("The web client's index.html has no </body>; the song script was not added");
                    }
                }

                context.Response.ContentLength = bytes.Length;
                await original.WriteAsync(bytes).ConfigureAwait(false);
            });
            next(app);
        };
    }

    private static bool IsIndexRequest(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method))
        {
            return false;
        }

        var path = request.Path.Value ?? string.Empty;
        return path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web", StringComparison.OrdinalIgnoreCase);
    }
}
