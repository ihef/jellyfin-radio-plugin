#!/bin/bash
# Usage: tools/make_hls_fixtures.sh <dir>
# Makes short HLS segment sets for tools/hlssrv.py: AAC in MPEG-TS at two bitrates, AAC in
# fMP4, FLAC in fMP4, packed AAC, MP3 in MPEG-TS and Opus in MPEG-TS. Each set is 6 segments of 4 seconds.
set -e
D=${1:?dir}
mkdir -p "$D"
cd "$D"
SRC="-f lavfi -i sine=frequency=440:sample_rate=44100:duration=24 -f lavfi -i sine=frequency=660:sample_rate=44100:duration=24 -filter_complex [0][1]amerge=inputs=2"
seg() { # name codec-args format-args
  rm -rf "$1"; mkdir -p "$1"
  ffmpeg -loglevel error -y $SRC $2 -f hls -hls_time 4 -hls_list_size 0 $3 -hls_segment_filename "$1/seg%d.$4" "$1/vod.m3u8"
}
seg aac_hi "-c:a aac -b:a 128k" "" ts
seg aac_lo "-c:a aac -b:a 48k" "" ts
seg mp3 "-c:a libmp3lame -b:a 128k" "" ts
seg opus "-c:a libopus -b:a 96k -ar 48000" "" ts
seg fmp4 "-c:a aac -b:a 96k" "-hls_segment_type fmp4 -hls_fmp4_init_filename init.mp4" m4s
seg flac "-c:a flac -strict experimental" "-hls_segment_type fmp4 -hls_fmp4_init_filename init.mp4" m4s
rm -rf packed; mkdir -p packed
ffmpeg -loglevel error -y $SRC -c:a aac -b:a 96k -f segment -segment_time 4 -segment_format adts packed/seg%d.aac
ls -R | head -60
