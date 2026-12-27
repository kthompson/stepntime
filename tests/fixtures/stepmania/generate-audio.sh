#!/usr/bin/env sh
# Regenerates the silent audio that every fixture song points at with
# #MUSIC:silence.ogg. ITGmania needs a playable music file to load a song.
#
# Every song gets an identical copy, so git stores the blob only once.
# Usage: tests/fixtures/stepmania/generate-audio.sh [seconds]   (needs ffmpeg)
set -eu

seconds="${1:-30}"
here="$(cd "$(dirname "$0")" && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

ffmpeg -hide_banner -loglevel error -y \
  -f lavfi -i "anullsrc=channel_layout=mono:sample_rate=22050" -t "$seconds" \
  -c:a libvorbis -q:a 0 -map_metadata -1 -fflags +bitexact -flags:a +bitexact \
  "$tmp/silence.ogg"

for simfile in "$here"/*/*/*.sm "$here"/*/*/*.ssc; do
  [ -e "$simfile" ] || continue
  cp "$tmp/silence.ogg" "$(dirname "$simfile")/silence.ogg"
done
