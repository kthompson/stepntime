#!/usr/bin/env sh
# Fetches the BASSFLAC and BASSOPUS add-ons (Linux x64) that osu-framework doesn't ship.
# They are under BASS's licence: free for non-commercial use, paid otherwise.
set -eu
out="${1:-bass-addons}"
tmp=$(mktemp -d)
mkdir -p "$out"
for z in bassflac24-linux bassopus24-linux; do
  curl -sfL -o "$tmp/$z.zip" "https://www.un4seen.com/files/$z.zip"
  unzip -q -o "$tmp/$z.zip" 'libs/x86_64/*.so' -d "$tmp/$z"
  cp "$tmp/$z"/libs/x86_64/*.so "$out/"
done
rm -rf "$tmp"
