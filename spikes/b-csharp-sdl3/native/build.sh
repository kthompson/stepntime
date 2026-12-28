#!/usr/bin/env bash
# Builds the miniaudio glue library next to the managed output (bin/native).
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p bin
case "$(uname -s)" in
  Linux*)  ${CC:-cc} -O2 -shared -fPIC -fvisibility=hidden -o bin/libsnt_audio.so snt_audio.c -lpthread -lm -ldl ;;
  Darwin*) ${CC:-clang} -O2 -shared -fvisibility=hidden -o bin/libsnt_audio.dylib snt_audio.c \
             -framework CoreFoundation -framework CoreAudio -framework AudioToolbox ;;
  MINGW*|MSYS*|CYGWIN*) ${CC:-clang} -O2 -shared -o bin/snt_audio.dll snt_audio.c -lole32 ;;
  *) echo "unsupported OS" >&2; exit 1 ;;
esac
ls -l bin
