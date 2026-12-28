#!/usr/bin/env bash
# Runs the harness session for both input variants (Linux, headless).
# Audio goes to a private PipeWire null sink and is captured from its monitor, so nothing is audible.
# Needs: dotnet 10, ffmpeg, xvfb-run, pactl/parec, curl/unzip, write access to /dev/uinput.
set -euo pipefail
cd "$(dirname "$0")"
[ -f fixtures/background.mp4 ] || ./make-fixtures.sh
[ -f bass-addons/libbassflac.so ] || ./get-bass-addons.sh
dotnet build -c Release -v q -nologo
sink=spike_a_null
pactl list short sinks | grep -q "$sink" || pactl load-module module-null-sink sink_name=$sink >/dev/null
export SPIKE_BASS_PLUGINS="$PWD/bass-addons" PIPEWIRE_NODE=$sink SPIKE_REQUIRE_SINK=$sink SPIKE_MONITOR=$sink.monitor SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS=1
export SPIKE_COMMIT="${SPIKE_COMMIT:-$(git rev-parse HEAD 2>/dev/null || echo unknown)}"
run() {
  xvfb-run -a -s "-screen 0 1280x720x24" bash -c \
    'dotnet bin/Release/net10.0/SpikeA.dll "$@"' _ "$@"
}
run --out results-a-stock.json
run --sdl-timestamps --out results-a-sdl-timestamps.json
