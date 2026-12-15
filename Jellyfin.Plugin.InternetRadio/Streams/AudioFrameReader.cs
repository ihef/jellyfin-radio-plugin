using System;
using System.Buffers.Binary;
using Jellyfin.Plugin.InternetRadio.Configuration;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// Reads the codec, sample rate, bitrate and channels from the first bytes of a radio stream:
/// MP3 frames, AAC in ADTS frames, or the first page of an Ogg stream (Vorbis or Opus).
/// </summary>
public static class AudioFrameReader
{
    /// <summary>
    /// How many frames in a row must agree before the reader trusts what it found.
    /// </summary>
    public const int FramesNeeded = 8;

    private static readonly int[] Mpeg1Layer3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] Mpeg1Layer2 = [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384];
    private static readonly int[] Mpeg2Layer23 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
    private static readonly int[] Mpeg1Rates = [44100, 48000, 32000];
    private static readonly int[] AdtsRates = [96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350];

    /// <summary>
    /// Reads the stream's first bytes.
    /// </summary>
    /// <param name="data">The bytes read so far.</param>
    /// <returns>What was found, or null when the bytes don't (yet) show a known stream.</returns>
    public static AudioFound? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 4 && data[0] == (byte)'O' && data[1] == (byte)'g' && data[2] == (byte)'g' && data[3] == (byte)'S')
        {
            return ReadOgg(data);
        }

        // Skip anything before the first run of good frames, such as a partial frame.
        var limit = data.Length - 7;
        for (var i = 0; i < limit; i++)
        {
            if (data[i] != 0xFF)
            {
                continue;
            }

            var found = (data[i + 1] & 0xF6) == 0xF0 ? ReadAdtsRun(data[i..]) : ReadMpegRun(data[i..]);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static AudioFound? ReadMpegRun(ReadOnlySpan<byte> data)
    {
        int pos = 0, frames = 0, sampleRate = 0, channels = 0, version = -1, layer = -1;
        long bitrateSum = 0;
        while (frames < FramesNeeded)
        {
            if (pos + 4 > data.Length)
            {
                return null;
            }

            var b1 = data[pos + 1];
            var b2 = data[pos + 2];
            var b3 = data[pos + 3];
            if (data[pos] != 0xFF || (b1 & 0xE0) != 0xE0)
            {
                return null;
            }

            var v = (b1 >> 3) & 3; // 3 = MPEG 1, 2 = MPEG 2, 0 = MPEG 2.5
            var l = (b1 >> 1) & 3; // 1 = Layer III, 2 = Layer II
            var bitrateIndex = b2 >> 4;
            var rateIndex = (b2 >> 2) & 3;
            if (v == 1 || (l != 1 && l != 2) || bitrateIndex is 0 or 15 || rateIndex == 3)
            {
                return null;
            }

            if (frames > 0 && (v != version || l != layer))
            {
                return null;
            }

            version = v;
            layer = l;
            var rate = Mpeg1Rates[rateIndex] >> (v == 3 ? 0 : v == 2 ? 1 : 2);
            if (frames > 0 && rate != sampleRate)
            {
                return null;
            }

            var kbps = v == 3 ? (l == 1 ? Mpeg1Layer3 : Mpeg1Layer2)[bitrateIndex] : Mpeg2Layer23[bitrateIndex];
            var padding = (b2 >> 1) & 1;
            var factor = l == 1 && v != 3 ? 72 : 144;
            var length = (factor * kbps * 1000 / rate) + padding;
            if (length < 4)
            {
                return null;
            }

            sampleRate = rate;
            channels = (b3 >> 6) == 3 ? 1 : 2;

            // The first frame can be an encoder's info frame with its own bitrate; leave it out.
            if (frames > 0)
            {
                bitrateSum += kbps;
            }

            frames++;
            pos += length;
        }

        return new AudioFound(StationFormats.Mp3, sampleRate, RoundKbps((int)(bitrateSum * 1000 / (frames - 1))), channels);
    }

    private static AudioFound? ReadAdtsRun(ReadOnlySpan<byte> data)
    {
        int pos = 0, frames = 0, sampleRate = 0, channels = 0;
        long bytes = 0;
        while (frames < FramesNeeded)
        {
            if (pos + 7 > data.Length)
            {
                return null;
            }

            if (data[pos] != 0xFF || (data[pos + 1] & 0xF6) != 0xF0)
            {
                return null;
            }

            var b2 = data[pos + 2];
            var b3 = data[pos + 3];
            var rateIndex = (b2 >> 2) & 0xF;
            if (rateIndex >= AdtsRates.Length)
            {
                return null;
            }

            var rate = AdtsRates[rateIndex];
            var config = ((b2 & 1) << 2) | (b3 >> 6);
            var length = ((b3 & 3) << 11) | (data[pos + 4] << 3) | (data[pos + 5] >> 5);
            if (length < 7 || (frames > 0 && rate != sampleRate))
            {
                return null;
            }

            sampleRate = rate;
            channels = config switch { 0 => 2, 7 => 8, _ => config };
            bytes += length;
            frames++;
            pos += length;
        }

        // Each ADTS frame holds 1024 samples per channel at the frame's sample rate.
        var bitrate = (int)(bytes * 8 * sampleRate / (frames * 1024L));
        return new AudioFound(StationFormats.Aac, sampleRate, RoundKbps(bitrate), channels);
    }

    private static AudioFound? ReadOgg(ReadOnlySpan<byte> data)
    {
        // First page: 27-byte header, segment table, then the codec's identification packet.
        if (data.Length < 27)
        {
            return null;
        }

        var segments = data[26];
        var start = 27 + segments;
        if (data.Length < start + 19)
        {
            return null;
        }

        var packet = data[start..];
        if (packet[..8].SequenceEqual("OpusHead"u8))
        {
            // Opus always plays at 48 kHz; the header's own rate is only the source's.
            return new AudioFound(StationFormats.Opus, 48000, 0, packet[9]);
        }

        if (packet.Length >= 28 && packet[0] == 1 && packet[1..7].SequenceEqual("vorbis"u8))
        {
            var channels = packet[11];
            var rate = BinaryPrimitives.ReadInt32LittleEndian(packet[12..]);
            var nominal = BinaryPrimitives.ReadInt32LittleEndian(packet[20..]);
            return new AudioFound(StationFormats.Vorbis, rate, nominal > 0 ? nominal : 0, channels);
        }

        return null;
    }

    private static int RoundKbps(int bitrate) => (int)Math.Round(bitrate / 1000.0, MidpointRounding.AwayFromZero) * 1000;
}
