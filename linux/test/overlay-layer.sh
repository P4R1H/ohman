#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Under xvfb-run, keep the X11 app and a headless layer-shell compositor on
# separate displays. Only a native, independent surface can appear in grim.
set -eu
app=$1 out=$2 probe=$3
export XDG_RUNTIME_DIR=$(mktemp -d) OHMAN_HOME="$out/layer-home"
mkdir -p "$OHMAN_HOME/demo"
printf 'Overlay.On=True\nOverlay.Always=True\nOverlay.Spot=TopRight\n' > "$OHMAN_HOME/demo/ohman.state"
export WLR_BACKENDS=headless WLR_RENDERER=pixman WLR_LIBINPUT_NO_DEVICES=1
printf 'output * mode 1920x1080\nxwayland disable\n' > "$XDG_RUNTIME_DIR/config"
env -u DISPLAY -u WAYLAND_DISPLAY sway -c "$XDG_RUNTIME_DIR/config" & compositor=$!
trap 'kill "$compositor" ${wm:-} ${pid:-} ${game:-} 2>/dev/null || true' EXIT
export XDG_CURRENT_DESKTOP=niri
for _ in {1..40}; do
    WAYLAND_DISPLAY=$(find "$XDG_RUNTIME_DIR" -type s -name 'wayland-*' -print -quit)
    [ -n "$WAYLAND_DISPLAY" ] && break
    sleep .1
done
export WAYLAND_DISPLAY=${WAYLAND_DISPLAY:?no headless compositor}

check() {
    local shot="$out/overlay-layer-$1.png" w h x y min=${2:-20} max=${3:-400}
    for _ in {1..20}; do
        sleep .5
        grim "$shot"
        read -r w h x y < <(convert "$shot" -trim -format '%w %h %X %Y\n' info: 2>/dev/null)
        if (( w > 100 && h > min && h < max && x+w == 1905 && y == 15 )); then
            echo "ok    $1 ($w x $h at $x,$y)"
            return
        fi
    done
    echo "FAIL  $1 ($w x $h at $x,$y)"
    exit 1
}

"$app" --demo --page overlay & pid=$!
focus() {
    id=$(timeout 10 xdotool search --sync --onlyvisible --name '^ohman$' | head -1)
    test -n "$id"
    sleep .5
    xdotool windowfocus "$id"
}
focus
check preview 120
xdotool windowfocus "$id" windowmove "$id" 250 300
check moved 120
xdotool key Escape
sleep 1
if xdotool search --onlyvisible --name '^ohman$' >/dev/null; then echo "FAIL  still visible"; exit 1; fi
check tray 20 120
"$app" --demo
focus
check reopened 120
"$app" --demo --exit
wait "$pid"
"$app" --demo --hidden & pid=$!
check restart 20 120
"$app" --demo --exit
wait "$pid"

# In-game mode shows the preview only while the settings window has focus.
"$app" --demo --page overlay --set Overlay.Always=False & pid=$!
focus
check ingame-preview 120
xdotool key Escape
sleep 1
grim "$out/overlay-layer-idle.png"
test "$(convert "$out/overlay-layer-idle.png" -format %k info:)" = 1
echo "ok    no panel outside a game"
openbox & wm=$!
sleep 1
"$probe" frames-test 60 --game & game=$!
check game 120
