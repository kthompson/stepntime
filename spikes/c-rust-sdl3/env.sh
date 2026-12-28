# Local dev environment for spike (c): our own LGPL FFmpeg and SDL3 builds in ~/.local/opt.
export FFMPEG_DIR="${FFMPEG_DIR:-$HOME/.local/opt/ffmpeg-n9.1-latest-linux64-lgpl-shared-9.1}"
export SDL3_LIB_DIR="${SDL3_LIB_DIR:-$HOME/.local/opt/sdl3/lib}"
export PKG_CONFIG_PATH="$SDL3_LIB_DIR/pkgconfig${PKG_CONFIG_PATH:+:$PKG_CONFIG_PATH}"
export LIBCLANG_PATH="${LIBCLANG_PATH:-$(dirname "$(find "$HOME/.local/share/swiftly" /usr/lib -name 'libclang.so' 2>/dev/null | head -1)")}"
