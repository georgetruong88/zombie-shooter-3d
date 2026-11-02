#!/usr/bin/env bash
# Headless gameplay smoke test for the Linux build.
# Runs the player in a private Xvfb display with the -smoketest bot, grabs screenshots
# from the X server (in-game ScreenCapture deadlocks on llvmpipe), and prints the bot's log.
#   tools/smoke.sh [seconds] [WxH]
set -u
cd "$(dirname "$0")/.."
SECS=${1:-120}
RES=${2:-640x360}
DISP=:77
OUT=Builds/smoke
LOG=$PWD/$OUT/smoke.log
mkdir -p "$OUT"

Xvfb $DISP -screen 0 "${RES}x24" -nolisten tcp >/dev/null 2>&1 &
XPID=$!
sleep 1

PULSE_SERVER=unix:/nonexistent vblank_mode=0 DISPLAY=$DISP ./Builds/Linux/DeadZone.x86_64 -screen-fullscreen 0 \
  -screen-width "${RES%x*}" -screen-height "${RES#*x}" \
  -smoketest -god -lowgfx ${SMOKE_ARGS:-} -smoketime "$SECS" -logFile "$LOG" &
GPID=$!

# Screenshot every ~SECS/6 seconds while the game is alive.
step=$(( SECS / 6 )); [ "$step" -lt 3 ] && step=3
i=0
while kill -0 $GPID 2>/dev/null && [ $i -lt 8 ]; do
  sleep "$step"
  kill -0 $GPID 2>/dev/null || break
  import -display $DISP -window root "$OUT/shot_$i.png" 2>/dev/null && echo "screenshot $OUT/shot_$i.png"
  i=$((i + 1))
done

# Give the bot a grace period past its own deadline, then make sure everything is down.
for _ in $(seq 1 60); do kill -0 $GPID 2>/dev/null || break; sleep 2; done
kill $GPID 2>/dev/null
kill $XPID 2>/dev/null
wait 2>/dev/null
grep -E "\[Smoke\]|Exception" "$LOG"
