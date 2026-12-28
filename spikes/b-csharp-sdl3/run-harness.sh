#!/usr/bin/env bash
# Runs the harness session headless on Linux with all audio routed to a PipeWire null sink.
# Nothing reaches a real output device: the prototype only opens the exactly named sink (no
# default-device fallback), and this script checks the routing with a silent probe first.
#
#   ./run-harness.sh <commit> [out.json]
#
# Needs: ffmpeg, xvfb-run, pactl (pipewire-pulse or PulseAudio), .NET 10 SDK.
set -euo pipefail
cd "$(dirname "$0")"
commit="${1:?commit of the spike branch}"
out="${2:-results-b.json}"
sink=stepntime_spike_b

[ -f fixtures/background.mp4 ] || ./gen-fixtures.sh fixtures
./native/build.sh >/dev/null
dotnet build src -c Release -v q -nologo >/dev/null
dll=src/bin/Release/net10.0/SpikeB.dll

module=""
if ! pactl list short sinks | grep -q "^[0-9]*\s$sink\s"; then
  module=$(pactl load-module module-null-sink sink_name=$sink sink_properties=device.description=$sink)
fi
cleanup() { [ -n "$module" ] && pactl unload-module "$module" || true; }
trap cleanup EXIT

export PULSE_SINK=$sink SDL_AUDIODRIVER=dummy

# 1. Silent probe: the prototype's stream must land on the null sink.
dotnet "$dll" --probe-audio --sink $sink --monitor $sink.monitor --fixtures fixtures >/dev/null &
probe=$!
sleep 3
sink_id=$(pactl list short sinks | awk -v s=$sink '$2 == s { print $1 }')
routed=$(pactl list sink-inputs | awk '/^Sink Input/ { sink="" } /^\tSink:/ { sink=$2 } /media.name = "miniaudio/ { print sink }')
wait $probe
if [ -z "$routed" ] || [ "$routed" != "$sink_id" ]; then
  echo "refusing to run: miniaudio stream on sink '$routed', expected $sink ($sink_id)" >&2
  exit 1
fi
echo "probe ok: stream on $sink (#$sink_id)"

# 2. The session.
server="$(pactl info | sed -n 's/^Server Name: //p'), null sink"
SPIKE_AUDIO_SERVER="$server" xvfb-run -a -s "-screen 0 1280x720x24" \
  dotnet "$dll" --sink $sink --monitor $sink.monitor --fixtures fixtures --commit "$commit" --out "$out"
