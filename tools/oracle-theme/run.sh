#!/usr/bin/env bash
# Runs the oracle theme in a throwaway ITGmania user folder and copies the dumps out.
#
#   tools/oracle-theme/run.sh <itgmania checkout> <output dir> <pack dir>...
#
# <itgmania checkout> is a built ITGmania checkout (the `itgmania` binary at its
# root). Each <pack dir> is a song group folder, e.g. tests/fixtures/stepmania/SntFixtures.
# Each pack's folder in <output dir> is replaced; other files there are kept.
#
# Environment:
#   ORACLE_KEEP_HOME=1   keep the scratch user folder and print its path.
#   ORACLE_TIMEOUT=300   seconds before the run is killed.
#   ORACLE_HEADLESS=0    run on the current display instead of under xvfb-run.
set -euo pipefail

if [ $# -lt 3 ]; then
	sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'
	exit 2
fi

die() { echo "$*" >&2; exit 1; }

# Deletes <base>/<name>, and only that. <base> must be an existing directory
# other than /, and <name> a single path component, so a bad argument can never
# reach / or anything outside <base>. <base> is resolved; <name> isn't, so a
# symlink there is removed rather than followed.
remove_child() {
	local base name
	base=$(cd -P -- "$1" 2>/dev/null && pwd) || die "refusing to delete in $1: not a directory"
	name=$2
	[ "$base" != / ] || die "refusing to delete in /"
	case "$name" in
		'' | . | .. | */*) die "refusing to delete '$name' in $base: not a single path component" ;;
	esac
	rm -rf -- "${base:?}/${name:?}"
}

theme_dir=$(cd -P -- "$(dirname -- "$0")" && pwd)
itg_dir=$(cd -P -- "$1" && pwd)
[ -n "$2" ] || die "empty output dir"
mkdir -p -- "$2"
out_dir=$(cd -P -- "$2" && pwd)
[ "$out_dir" != / ] || die "refusing to use / as the output dir"
shift 2

exe="$itg_dir/itgmania"
[ -x "$exe" ] || { echo "no itgmania binary at $exe" >&2; exit 1; }
commit=$(git -C "$itg_dir" rev-parse HEAD)

tmp_base=$(cd -P -- "${TMPDIR:-/tmp}" && pwd)
home=$(mktemp -d -- "$tmp_base/oracle-home.XXXXXX")
cleanup() {
	if [ "${ORACLE_KEEP_HOME:-0}" = 1 ]; then
		echo "scratch user folder kept at $home" >&2
	else
		remove_child "$tmp_base" "$(basename -- "$home")"
	fi
}
trap cleanup EXIT

user="$home/.itgmania"
mkdir -p "$user/Save" "$user/Songs" "$user/Themes"
ln -s "$theme_dir" "$user/Themes/oracle-theme"
packs=()
for pack in "$@"; do
	pack=$(cd -P -- "$pack" && pwd)
	name=$(basename -- "$pack")
	case "$name" in
		'' | / | . | ..) die "not a pack folder: $pack" ;;
	esac
	packs+=("$name")
	ln -s -- "$pack" "$user/Songs/$name"
done
printf '%s\n' "$commit" > "$user/Save/OracleCommit.txt"

# Pin settings that change what the bindings return, and keep the run quiet.
cat > "$user/Save/Preferences.ini" <<'INI'
[Options]
AutogenSteps=0
ShowNativeLanguage=1
SoundDrivers=Null
Windowed=1
DisplayWidth=640
DisplayHeight=480
ShowThemeErrors=0
INI

cmd=("$exe" --theme=oracle-theme)
if [ "${ORACLE_HEADLESS:-1}" = 1 ]; then
	cmd=(xvfb-run -a -s "-screen 0 1024x768x24" "${cmd[@]}")
fi
HOME="$home" timeout "${ORACLE_TIMEOUT:-300}" "${cmd[@]}" > "$home/stdout.log" 2>&1 || {
	status=$?
	echo "itgmania exited with $status; last log lines:" >&2
	tail -n 30 "$home/stdout.log" >&2
	exit 1
}

status_file="$user/Save/OracleStatus.json"
if [ ! -f "$status_file" ]; then
	echo "the theme didn't finish (no $status_file); log:" >&2
	tail -n 30 "$user/Logs/log.txt" >&2 2>/dev/null || tail -n 30 "$home/stdout.log" >&2
	exit 1
fi
python3 - "$status_file" <<'PY'
import json, sys
status = json.load(open(sys.argv[1]))
print(f"oracle: {len(status['written'])} of {status['songs']} loaded songs dumped")
for e in status["errors"]:
    print(f"oracle error: {e['songDir']}: {e['error']}", file=sys.stderr)
sys.exit(1 if status["errors"] else 0)
PY

# ITGmania also loads the songs bundled in its own Songs/ folder; keep only ours.
for pack in "${packs[@]}"; do
	remove_child "$out_dir" "$pack"
	cp -R -- "$user/Save/Oracle/$pack" "$out_dir/"
done
