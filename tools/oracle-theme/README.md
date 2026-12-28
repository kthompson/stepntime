# Oracle theme

A minimal pure-Lua ITGmania theme. On startup it dumps every loaded song and chart to JSON in the [oracle output format](../../docs/design/oracle-output.md), then quits. Decision: [ADR-0007](../../docs/adr/0007-itgmania-reference-and-lua-oracle.md). Findings from the first run: [Experiment 0001](../../docs/experiments/0001-oracle-theme.md).

```
tools/oracle-theme/
  ThemeInfo.ini, metrics.ini        a theme whose first screen is ScreenOracle
  BGAnimations/ScreenOracle overlay.lua   runs the dump, then goes to ScreenExit
  Scripts/01 OracleJson.lua         ordered JSON writer
  Scripts/02 OracleDump.lua         the dump (one function per format section)
  run.sh                            headless runner
```

No ITGmania code is changed ([ADR-0003](../../docs/adr/0003-no-cpp.md)). Never commit ITGmania, its build output or any songs other than the self-authored fixtures ([ADR-0011](../../docs/adr/0011-monorepo-and-licence.md)).

## Build ITGmania

Build the `release` branch once, in a scratch folder outside this repo. The dumps in `tests/fixtures/oracle/` come from commit `8a3bf8884acdcb69363f7f0ea592138e398c71e4`.

```sh
git clone https://github.com/itgmania/itgmania.git /tmp/itgmania
cd /tmp/itgmania
git checkout 8a3bf8884acdcb69363f7f0ea592138e398c71e4   # or: git checkout release
git submodule update --init --recursive --depth 1
cmake -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DWITH_PULSEAUDIO=OFF
cmake --build build -j"$(nproc)"
# produces /tmp/itgmania/itgmania; no `make install` needed
```

The oracle only needs one sound backend (it runs with the Null driver), so `-DWITH_PULSEAUDIO=OFF` drops a dependency; ALSA stays on. On Ubuntu 24.04 the other build dependencies are `nasm` (or `yasm`), `libglu1-mesa-dev`, `libudev-dev`, `libasound2-dev`, `libgtk-3-dev` and the X11 development packages (`libx11-dev`, `libxrandr-dev`, `libxtst-dev`, `libxinerama-dev`).

### Without root

If you can't install packages, unpack the missing ones into a scratch prefix and point the build at it:

```sh
P=/tmp/itg-deps
mkdir -p $P/debs && cd $P/debs
apt-get download nasm libglu1-mesa libglu1-mesa-dev libudev-dev
for f in *.deb; do dpkg-deb -x "$f" $P/root; done
ln -sf /usr/lib/x86_64-linux-gnu/libudev.so.1 $P/root/usr/lib/x86_64-linux-gnu/libudev.so

cd /tmp/itgmania
export PATH=$P/root/usr/bin:$PATH
export CFLAGS="-I$P/root/usr/include" CXXFLAGS="-I$P/root/usr/include"
export LDFLAGS="-L$P/root/usr/lib/x86_64-linux-gnu"
cmake -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DWITH_PULSEAUDIO=OFF \
  -DCMAKE_PREFIX_PATH=$P/root/usr \
  -DCMAKE_LIBRARY_PATH=$P/root/usr/lib/x86_64-linux-gnu \
  -DCMAKE_INCLUDE_PATH=$P/root/usr/include
cmake --build build -j"$(nproc)"
```

`CFLAGS`/`CXXFLAGS` are needed because the bundled hidapi target doesn't use the udev include directory CMake finds. At run time, add `LD_LIBRARY_PATH=$P/root/usr/lib/x86_64-linux-gnu` so `libGLU.so.1` is found.

## Run

```sh
tools/oracle-theme/run.sh <itgmania checkout> <output dir> <pack dir>...

# the fixture dumps committed in tests/fixtures/oracle/
tools/oracle-theme/run.sh /tmp/itgmania tests/fixtures/oracle tests/fixtures/stepmania/SntFixtures
```

`run.sh`:

1. makes a throwaway `HOME`, so ITGmania's user folder (`$HOME/.itgmania`) is fresh and your own install isn't touched;
2. links this theme into its `Themes/` and each pack into its `Songs/`;
3. writes the build's commit SHA to `Save/OracleCommit.txt` (ITGmania doesn't expose it to Lua) and a `Save/Preferences.ini` that pins `AutogenSteps=0`, `ShowNativeLanguage=1`, `SoundDrivers=Null` and a small window;
4. starts `itgmania --theme=oracle-theme` under `xvfb-run` (Mesa llvmpipe renders offscreen; no display or GPU needed);
5. checks `Save/OracleStatus.json`, which the theme writes last, and fails if any song errored or the theme didn't finish;
6. replaces `<output dir>/<pack>/` with the dumps for each requested pack, leaving anything else in `<output dir>` alone.

A run over the fixture pack takes about a second. Set `ORACLE_HEADLESS=0` to use your own display, `ORACLE_KEEP_HOME=1` to keep the scratch user folder (logs in `.itgmania/Logs/log.txt`, the song cache in `.itgmania/Cache/Songs/`), and `ORACLE_TIMEOUT` to change the 300 s limit.

ITGmania also loads the songs bundled in its own `Songs/` folder. The theme dumps them too, but `run.sh` copies only the packs you pass.

## Output

One file per song at `<output dir>/<group>/<song folder>.json`; inside the game that is `/Save/Oracle/<group>/<song folder>.json`. Every value comes from a Lua binding named in the [format](../../docs/design/oracle-output.md). Strings that aren't valid UTF-8 are written as `{ "bytes": "<hex>" }` ([Strings](../../docs/design/oracle-output.md#strings)).

The output is deterministic: two runs of the same build over the same songs are byte-identical.

## Installing by hand

To use the theme with an existing ITGmania install instead of `run.sh`, copy or link this folder to `~/.itgmania/Themes/oracle-theme`, start `itgmania --theme=oracle-theme`, and read the dumps from `~/.itgmania/Save/Oracle/`. `itgmania.commit` is `null` unless you write the SHA to `~/.itgmania/Save/OracleCommit.txt` first. Switch back with `--theme="Simply Love"`.
