using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// Reads song titles from a stream's ICY metadata on a connection of its own. <see cref="ReadAsync"/>
/// reads until one block holds a title and hangs up; <see cref="WatchAsync"/> stays connected and
/// reports every titled block, so a station with a pre-roll advert plays it only once.
/// </summary>
/// <remarks>
/// Uses a raw socket rather than HttpClient because Shoutcast v1 servers answer "ICY 200 OK",
/// which HttpClient refuses. Sends HTTP/1.0 so the reply is never chunked.
/// </remarks>
public sealed class IcyReader
{
    private const int MaxRedirects = 5;
    private const int MaxHeaderBytes = 16 * 1024;
    private const string DefaultUserAgent = "Jellyfin-InternetRadio-NowPlaying/0.3";

    /// <summary>
    /// Reads the first titled ICY block from a stream.
    /// </summary>
    /// <param name="streamUrl">The stream address (already resolved from any playlist).</param>
    /// <param name="userAgent">The user agent to send, or null for the plugin's own.</param>
    /// <param name="timeout">How long to read before giving up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read.</returns>
    public async Task<IcyResult> ReadAsync(string streamUrl, string? userAgent, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        var result = new IcyResult();
        try
        {
            await using var connection = await ConnectAsync(streamUrl, userAgent, result, cts.Token).ConfigureAwait(false);
            if (connection is null)
            {
                return result;
            }

            await ReadBlocksAsync(connection, result, _ => false, cts.Token).ConfigureAwait(false);
            if (result.Block is null && result.Problem is null)
            {
                result.Problem = NoTitleIn(timeout);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            result.Problem ??= result.MetaInt > 0 ? NoTitleIn(timeout) : "The stream didn't answer in time";
        }
        catch (Exception ex) when (IsNetworkError(ex))
        {
            result.Problem = "Couldn't read the stream: " + ex.Message;
        }

        return result;
    }

    /// <summary>
    /// Stays connected to a stream and reports each titled block until cancelled. Reconnects after
    /// a dropped connection, waiting a little longer each time.
    /// </summary>
    /// <param name="streamUrl">The stream address.</param>
    /// <param name="userAgent">The user agent to send, or null for the plugin's own.</param>
    /// <param name="onResult">Called with each titled block, and with each problem.</param>
    /// <param name="cancellationToken">Cancel to hang up.</param>
    /// <returns>A task that ends when cancelled, or when the stream offers no ICY titles.</returns>
    public async Task WatchAsync(string streamUrl, string? userAgent, Action<IcyResult> onResult, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onResult);
        var wait = TimeSpan.FromSeconds(5);
        while (!cancellationToken.IsCancellationRequested)
        {
            var result = new IcyResult();
            try
            {
                await using var connection = await ConnectAsync(streamUrl, userAgent, result, cancellationToken).ConfigureAwait(false);
                if (connection is null)
                {
                    onResult(result);
                    if (result.MetaInt == 0 && result.Problem == NoIcyProblem)
                    {
                        return;
                    }
                }
                else
                {
                    wait = TimeSpan.FromSeconds(5);
                    await ReadBlocksAsync(
                        connection,
                        result,
                        r =>
                        {
                            onResult(Snapshot(r));
                            r.Block = null;
                            r.AdvertsSkipped = 0;
                            return true;
                        },
                        cancellationToken).ConfigureAwait(false);
                    onResult(result);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (IsNetworkError(ex))
            {
                result.Problem = "Couldn't read the stream: " + ex.Message;
                onResult(result);
            }

            try
            {
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            wait = TimeSpan.FromSeconds(Math.Min(wait.TotalSeconds * 2, 120));
        }
    }

    private const string NoIcyProblem = "The stream offers no ICY titles";

    private static string NoTitleIn(TimeSpan timeout)
        => "No title arrived in " + timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    private static bool IsNetworkError(Exception ex)
        => ex is IOException or SocketException or UriFormatException or System.Security.Authentication.AuthenticationException;

    private static IcyResult Snapshot(IcyResult r) => new()
    {
        Status = r.Status,
        FinalUrl = r.FinalUrl,
        IcyName = r.IcyName,
        MetaInt = r.MetaInt,
        Block = r.Block,
        AdvertsSkipped = r.AdvertsSkipped,
        Problem = r.Problem,
    };

    private static async Task<Connection?> ConnectAsync(string streamUrl, string? userAgent, IcyResult result, CancellationToken ct)
    {
        var url = new Uri(streamUrl);
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            var client = new TcpClient();
            Stream? stream = null;
            var keep = false;
            try
            {
                await client.ConnectAsync(url.Host, url.Port, ct).ConfigureAwait(false);
                stream = client.GetStream();
                if (url.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                {
                    var ssl = new SslStream(stream, false);
                    stream = ssl;
                    await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = url.Host }, ct).ConfigureAwait(false);
                }

                var request = "GET " + url.PathAndQuery + " HTTP/1.0\r\n"
                    + "Host: " + url.Authority + "\r\n"
                    + "User-Agent: " + (string.IsNullOrWhiteSpace(userAgent) ? DefaultUserAgent : userAgent) + "\r\n"
                    + "Icy-MetaData: 1\r\nAccept: */*\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(request), ct).ConfigureAwait(false);

                var (status, headers, body) = await ReadHeadAsync(stream, ct).ConfigureAwait(false);
                result.Status = status;
                var code = status.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } s ? s[1] : string.Empty;
                if (code is "301" or "302" or "303" or "307" or "308" && headers.TryGetValue("location", out var location))
                {
                    url = new Uri(url, location);
                    result.FinalUrl = url.ToString();
                    continue;
                }

                if (code != "200")
                {
                    result.Problem = "The stream answered " + status;
                    return null;
                }

                headers.TryGetValue("icy-name", out var icyName);
                result.IcyName = icyName;
                if (!headers.TryGetValue("icy-metaint", out var metaintText)
                    || !int.TryParse(metaintText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var metaint)
                    || metaint <= 0)
                {
                    result.Problem = NoIcyProblem;
                    return null;
                }

                result.MetaInt = metaint;
                keep = true;
                return new Connection(client, stream, metaint, body);
            }
            finally
            {
                if (!keep)
                {
                    if (stream is not null)
                    {
                        await stream.DisposeAsync().ConfigureAwait(false);
                    }

                    client.Dispose();
                }
            }
        }

        result.Problem = "Too many redirects";
        return null;
    }

    /// <summary>Reads blocks until <paramref name="more"/> says stop after a titled block, or the stream ends.</summary>
    private static async Task ReadBlocksAsync(Connection connection, IcyResult result, Func<IcyResult, bool> more, CancellationToken ct)
    {
        var metaint = connection.MetaInt;
        var buffer = new List<byte>(connection.Start);
        var chunk = new byte[16384];
        while (true)
        {
            if (buffer.Count > metaint)
            {
                var length = buffer[metaint] * 16;
                var end = metaint + 1 + length;
                if (buffer.Count >= end)
                {
                    if (length > 0)
                    {
                        var block = IcyBlock.FromBytes(buffer.GetRange(metaint + 1, length).ToArray());
                        if (block.HasTitle)
                        {
                            result.Block = block;
                            if (!more(result))
                            {
                                return;
                            }
                        }
                        else if (block.IsAdvert)
                        {
                            result.AdvertsSkipped++;
                        }
                    }

                    buffer.RemoveRange(0, end);
                    continue;
                }
            }

            var read = await connection.Stream.ReadAsync(chunk, ct).ConfigureAwait(false);
            if (read == 0)
            {
                result.Problem = result.Block is null ? "The stream ended before a title arrived" : "The stream ended";
                return;
            }

            buffer.AddRange(chunk.AsSpan(0, read).ToArray());
        }
    }

    private static async Task<(string Status, Dictionary<string, string> Headers, byte[] Body)> ReadHeadAsync(Stream stream, CancellationToken ct)
    {
        var head = new List<byte>();
        var one = new byte[4096];
        var endAt = -1;
        while (endAt < 0)
        {
            var read = await stream.ReadAsync(one, ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            head.AddRange(one.AsSpan(0, read).ToArray());
            endAt = IndexOfHeaderEnd(head);
            if (endAt < 0 && head.Count > MaxHeaderBytes)
            {
                throw new IOException("The stream's reply headers are too long");
            }
        }

        var all = head.ToArray();
        var textEnd = endAt < 0 ? all.Length : endAt;
        var lines = Encoding.Latin1.GetString(all, 0, textEnd).Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
            }
        }

        var rest = endAt < 0 ? [] : all.AsSpan(endAt + 4).ToArray();
        return (lines.Length > 0 ? lines[0] : string.Empty, headers, rest);
    }

    private static int IndexOfHeaderEnd(List<byte> bytes)
    {
        for (var i = 3; i < bytes.Count; i++)
        {
            if (bytes[i - 3] == '\r' && bytes[i - 2] == '\n' && bytes[i - 1] == '\r' && bytes[i] == '\n')
            {
                return i - 3;
            }
        }

        return -1;
    }

    private sealed class Connection(TcpClient client, Stream stream, int metaInt, byte[] start) : IAsyncDisposable
    {
        public Stream Stream { get; } = stream;

        public int MetaInt { get; } = metaInt;

        public byte[] Start { get; } = start;

        public async ValueTask DisposeAsync()
        {
            await Stream.DisposeAsync().ConfigureAwait(false);
            client.Dispose();
        }
    }
}

/// <summary>What <see cref="IcyReader"/> found.</summary>
public sealed class IcyResult
{
    /// <summary>Gets or sets the reply's status line.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets the address after redirects, if it changed.</summary>
    public string? FinalUrl { get; set; }

    /// <summary>Gets or sets the stream's icy-name header.</summary>
    public string? IcyName { get; set; }

    /// <summary>Gets or sets the icy-metaint value, 0 when none.</summary>
    public int MetaInt { get; set; }

    /// <summary>Gets or sets the titled block that was read.</summary>
    public IcyBlock? Block { get; set; }

    /// <summary>Gets or sets how many advert blocks came before it.</summary>
    public int AdvertsSkipped { get; set; }

    /// <summary>Gets or sets what went wrong, if anything.</summary>
    public string? Problem { get; set; }
}
