#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
# The overlay on a real X server, with a window standing in for a game: run under xvfb-run, with openbox, picom,
# xdotool and ImageMagick installed.
#   overlay.sh PROBE APP OUTDIR
# Leaves overlay-*.png in OUTDIR. Fails when frames are not counted, when the overlay does not come up over the
# full-screen window, and when the shortcut does not take it away again.
set -eu
probe=$1 app=$2 out=$3
export OHMAN_HOME=$out/overlay-home
unset WAYLAND_DISPLAY; export XDG_SESSION_TYPE=x11
mkdir -p "$OHMAN_HOME"
pids=()
trap 'kill "${pids[@]}" 2>/dev/null || true' EXIT

"$probe" frames-test

openbox & pids+=($!)
picom --backend xrender --no-fading-openclose >/dev/null 2>&1 & pids+=($!)
sleep 2
overlays() { xdotool search --onlyvisible --name ' overlay$' 2>/dev/null | wc -l; }
wait_for() {  # wait_for COUNT WHAT
    for _ in $(seq 1 24); do [ "$(overlays)" = "$1" ] && { echo "ok    $2"; return 0; }; sleep 0.5; done
    echo "FAIL  $2"; cat "$OHMAN_HOME"/*.log 2>/dev/null || find "$OHMAN_HOME" -name '*.log' -exec tail -n 60 {} +; import -window root "$out/overlay-failed.png"; exit 1
}

"$app" --demo --hidden --set Overlay.On=True & pids+=($!)
sleep 5
wait_for 0 "nothing on the desktop while no game is in front"
"$probe" frames-test 45 --game & game=$!; pids+=($game)
wait_for 1 "it comes up over a full-screen window that draws"
sleep 3
import -window root "$out/overlay-game.png"
"$probe" overlay-watch 5
xdotool key ctrl+alt+o
wait_for 0 "the shortcut takes it away"
import -window root "$out/overlay-off.png"
xdotool key ctrl+alt+o
wait_for 1 "and brings it back"
kill "$game"
wait_for 0 "it goes when the game does"
"$app" --exit --demo || true
sleep 3

"$app" --demo --page overlay --set Overlay.On=True --set Overlay.Layout=Line & pids+=($!)
sleep 9
import -window root "$out/overlay-page-live.png"
