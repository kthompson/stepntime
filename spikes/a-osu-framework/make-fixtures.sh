#!/usr/bin/env sh
# Generates the harness fixtures (docs/experiments/0002-stack-spike-harness.md#fixtures).
set -eu
out="${1:-fixtures}"
mkdir -p "$out" && cd "$out"
q="-hide_banner -loglevel error -y"
ffmpeg $q -f lavfi -i "aevalsrc='if(lt(mod(t,0.5),0.01),sin(2*PI*1000*t),0)':s=48000:d=90" clicks.wav
ffmpeg $q -i clicks.wav -c:a libvorbis clicks.ogg
ffmpeg $q -i clicks.wav -c:a libmp3lame clicks.mp3
ffmpeg $q -i clicks.wav -c:a flac clicks.flac
ffmpeg $q -i clicks.wav -c:a libopus clicks.opus
ffmpeg $q -f lavfi -i testsrc2=size=1280x720:rate=30:duration=90 -c:v libx264 -pix_fmt yuv420p background.mp4
# a single 10 ms click for the loopback latency phase
ffmpeg $q -f lavfi -i "aevalsrc='if(lt(t,0.01),sin(2*PI*1000*t),0)':s=48000:d=0.2" click.wav
