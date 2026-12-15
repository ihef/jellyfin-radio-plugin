using System;
using System.Collections.Generic;
using System.Text;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// Finds the audio in the start of an HLS segment, for a playlist whose CODECS don't say:
/// MPEG-TS, fragmented MP4 or packed audio (RS-2).
/// </summary>
public static class SegmentAudio
{
    private const int TsPacket = 188;

    /// <summary>
    /// Reads a segment's audio.
    /// </summary>
    /// <param name="data">The start of a segment, or an fMP4 initialisation section.</param>
    /// <param name="other">Set when the segment holds audio the plugin doesn't play.</param>
    /// <returns>AAC or MP3 with what the frames show, FLAC in fragmented MP4, or null.</returns>
    public static AudioFound? Read(ReadOnlySpan<byte> data, out bool other)
    {
        other = false;
        if (IsTransportStream(data))
        {
            return Pick(AudioFrameReader.Read(TsAudioPayload(data)), ref other);
        }

        if (IsMp4(data))
        {
            var text = Encoding.ASCII.GetString(data);
            if (text.Contains("mp4a", StringComparison.Ordinal))
            {
                return new AudioFound("aac", 0, 0, 0);
            }

            if (text.Contains(".mp3", StringComparison.Ordinal))
            {
                return new AudioFound("mp3", 0, 0, 0);
            }

            if (text.Contains("fLaC", StringComparison.Ordinal))
            {
                return new AudioFound("flac", 0, 0, 0);
            }

            other = text.Contains("Opus", StringComparison.Ordinal)
                || text.Contains("ec-3", StringComparison.Ordinal) || text.Contains("ac-3", StringComparison.Ordinal)
                || text.Contains("alac", StringComparison.Ordinal);
            return null;
        }

        // Packed audio: ADTS or MP3 frames, usually after an ID3 timestamp tag.
        return Pick(AudioFrameReader.Read(data), ref other);
    }

    private static AudioFound? Pick(AudioFound? found, ref bool other)
    {
        if (found is { Format: "aac" or "mp3" })
        {
            return found;
        }

        other = found is not null;
        return null;
    }

    private static bool IsTransportStream(ReadOnlySpan<byte> data) =>
        data.Length >= TsPacket * 2 && data[0] == 0x47 && data[TsPacket] == 0x47;

    private static bool IsMp4(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12)
        {
            return false;
        }

        // Some servers start a segment or an initialisation section with an event message
        // (now-playing tags), a producer time or a free-space box before the usual ones.
        var box = Encoding.ASCII.GetString(data.Slice(4, 4));
        return box is "ftyp" or "styp" or "moov" or "moof" or "sidx" or "emsg" or "prft" or "free" or "skip" or "mdat";
    }

    // Joins the payloads of the first audio stream's PES packets, without their headers,
    // so the frame reader sees the audio frames as one run.
    private static byte[] TsAudioPayload(ReadOnlySpan<byte> data)
    {
        var output = new List<byte>(data.Length);
        var audioPid = -1;
        for (var at = 0; at + TsPacket <= data.Length; at += TsPacket)
        {
            var packet = data.Slice(at, TsPacket);
            if (packet[0] != 0x47)
            {
                break;
            }

            var unitStart = (packet[1] & 0x40) != 0;
            var pid = ((packet[1] & 0x1F) << 8) | packet[2];
            var adaptation = (packet[3] >> 4) & 0x3;
            var offset = 4;
            if (adaptation is 2 or 3)
            {
                offset += 1 + packet[4];
            }

            if (adaptation is 0 or 2 || offset >= TsPacket)
            {
                continue;
            }

            var payload = packet[offset..];
            if (unitStart && payload.Length >= 9 && payload[0] == 0 && payload[1] == 0 && payload[2] == 1)
            {
                var streamId = payload[3];
                if (audioPid < 0 && streamId is >= 0xC0 and <= 0xDF)
                {
                    audioPid = pid;
                }

                if (pid == audioPid)
                {
                    var headerLength = 9 + payload[8];
                    if (headerLength < payload.Length)
                    {
                        output.AddRange(payload[headerLength..].ToArray());
                    }
                }

                continue;
            }

            if (pid == audioPid)
            {
                output.AddRange(payload.ToArray());
            }
        }

        return output.ToArray();
    }
}
