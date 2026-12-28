#!/usr/bin/env bash
# Generates the harness fixtures (docs/experiments/0002-stack-spike-harness.md#fixtures). Nothing copyrighted.
set -euo pipefail
out="${1:-fixtures}"
mkdir -p "$out"
cd "$out"
f="ffmpeg -nostdin -loglevel error -y"
$f -f lavfi -i "aevalsrc='if(lt(mod(t,0.5),0.01),sin(2*PI*1000*t),0)':s=48000:d=90" clicks.wav
$f -i clicks.wav -c:a libvorbis clicks.ogg
$f -i clicks.wav -c:a libmp3lame clicks.mp3
$f -i clicks.wav -c:a flac clicks.flac
$f -i clicks.wav -c:a libopus clicks.opus
$f -f lavfi -i testsrc2=size=1280x720:rate=30:duration=90 -c:v libx264 -pix_fmt yuv420p background.mp4
ls -l
