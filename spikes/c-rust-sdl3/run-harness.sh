#!/usr/bin/env bash
# Runs the harness session headless on Linux with all audio routed to a PipeWire null sink.
# Nothing reaches a real output device, in three layers:
#   1. the prototype only opens the exactly named sink (no default-device fallback), and refuses
#      any sink whose factory isn't support.null-audio-sink;
#   2. PULSE_SINK points at the null sink too, so even a fallback stream would land there;
#   3. a silent probe runs first, and the script checks with pactl that every stream from the
#      probe's process is on the null sink before anything audible plays.
#
#   ./run-harness.sh <commit> [out.json]
#
# Needs: ffmpeg, xvfb-run, pactl (pipewire-pulse or PulseAudio), Mesa lavapipe, and the
# FFmpeg/SDL3 builds from env.sh.
set -euo pipefail
cd "$(dirname "$0")"
commit="${1:?commit of the spike branch}"
out="${2:-results-c.json}"
sink=stepntime_spike_c

. ./env.sh
[ -f fixtures/background.mp4 ] || ./gen-fixtures.sh fixtures
cargo build --release --features sdl-pkg-config -q
bin=target/release/spike-c

module=""
if ! pactl list short sinks | awk '{print $2}' | grep -qx "$sink"; then
  module=$(pactl load-module module-null-sink sink_name=$sink sink_properties=device.description=$sink)
fi
cleanup() { [ -n "$module" ] && pactl unload-module "$module" || true; }
trap cleanup EXIT

factory=$(pactl -f json list sinks | python3 -c "import json,sys; print(next(s['properties'].get('factory.name','') for s in json.load(sys.stdin) if s['name']=='$sink'))")
if [ "$factory" != "support.null-audio-sink" ]; then
  echo "refusing to run: $sink is not a null sink (factory '$factory')" >&2
  exit 1
fi

export PULSE_SINK=$sink SDL_AUDIODRIVER=dummy
# Mesa lavapipe, like the llvmpipe renderers (a) and (b) ran on, rather than the desktop GPU.
export VK_DRIVER_FILES=/usr/share/vulkan/icd.d/lvp_icd.json

# 1. Silent probe: every stream from the prototype's process must be on the null sink.
"$bin" --probe-audio --sink $sink --monitor $sink.monitor --fixtures fixtures >/dev/null &
probe=$!
sleep 3
sink_id=$(pactl list short sinks | awk -v s=$sink '$2 == s { print $1 }')
routed=$(pactl -f json list sink-inputs | python3 -c "
import json, sys
print(' '.join(str(i['sink']) for i in json.load(sys.stdin) if i['properties'].get('application.process.id') == '$probe'))")
wait $probe
if [ -z "$routed" ] || [ "$(echo "$routed" | tr ' ' '\n' | sort -u)" != "$sink_id" ]; then
  echo "refusing to run: probe streams on sink(s) '$routed', expected only $sink (#$sink_id)" >&2
  exit 1
fi
echo "probe ok: stream on $sink (#$sink_id)"

# 2. The session.
server="$(pactl info | sed -n 's/^Server Name: //p'), null sink"
SPIKE_AUDIO_SERVER="$server" xvfb-run -a -s "-screen 0 1280x720x24" \
  "$bin" --sink $sink --monitor $sink.monitor --fixtures fixtures --commit "$commit" --out "$out"
